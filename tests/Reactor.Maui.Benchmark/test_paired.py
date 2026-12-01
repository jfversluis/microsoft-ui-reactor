"""Checks paired.py's analysis on synthetic samples: python3 -m unittest test_paired (from this folder)."""
import json
import tempfile
import unittest
from pathlib import Path

import paired

KEYS = ["Mount/direct/render", "Mount/direct/alloc", "Mount/direct/layout", "UpdateAll/direct/render",
        "UpdateOne/direct/render"]


def quads(x_over, n=9):
    """B, C and B2 equal (with a little noise); X above B2 by x_over[key] on each key."""
    out = []
    for i in range(n):
        noise = 1 + (0.004 if i % 2 else -0.004)
        base = {k: 100.0 for k in KEYS}
        out.append(dict(B=base, C=dict(base), B2={k: v * noise for k, v in base.items()},
                        X={k: v * noise * (1 + x_over.get(k, 0.0)) for k, v in base.items()}))
    return out


class PositiveControl(unittest.TestCase):
    def test_every_reachable_metric_must_fail_adequately(self):
        # One metric far over T used to satisfy the control; the others show no power.
        summary = paired.analyze(quads({"Mount/direct/render": 1.0}))
        self.assertFalse(summary["injectedFails"])
        self.assertIn("Mount/direct/alloc", summary["positiveMisses"])
        self.assertIn("UpdateAll/direct/render", summary["positiveMisses"])
        self.assertFalse(summary["gatePasses"])

    def test_adequate_everywhere_reachable_passes_and_lists_the_unreachable(self):
        summary = paired.analyze(quads({"Mount/direct/render": 1.0, "Mount/direct/alloc": 1.0, "UpdateAll/direct/render": 1.0}))
        self.assertTrue(summary["injectedFails"])
        self.assertEqual(summary["positiveMisses"], [])
        self.assertEqual(sorted(summary["unprovenPower"]), ["Mount/direct/layout", "UpdateOne/direct/render"])

    def test_exceeding_t_without_adequacy_is_not_power(self):
        # 5% over a 3% tolerance fails the gate but is short of 3T + s.
        summary = paired.analyze(quads({"Mount/direct/render": 1.0, "Mount/direct/alloc": 0.05, "UpdateAll/direct/render": 1.0}))
        self.assertEqual(summary["positiveMisses"], ["Mount/direct/alloc"])


class Combine(unittest.TestCase):
    def write(self, folder, name, data):
        path = Path(folder) / name
        path.write_text(json.dumps(data))
        return str(path)

    def test_a_missing_positive_control_is_not_a_pass(self):
        rows = [dict(metric="controls/Mount/render", effect=0.0, passes=True, baselineVsBaseline=True)]
        with tempfile.TemporaryDirectory(dir=Path(__file__).parent) as folder:
            a = self.write(folder, "a.gate.json", dict(rows=rows, gatePasses=True))
            b = self.write(folder, "b.gate.json", dict(rows=rows, gatePasses=True))
            text, ok = paired.combine(a, b)
        self.assertIn("n/a", text)
        self.assertNotIn("in both runs: True", text)
        self.assertTrue(ok)

    def test_a_failed_positive_control_fails_the_verdict(self):
        rows = [dict(metric="Mount/direct/render", effect=0.0, passes=True, baselineVsBaseline=True)]
        with tempfile.TemporaryDirectory(dir=Path(__file__).parent) as folder:
            a = self.write(folder, "a.json", dict(rows=rows, injectedFails=True))
            b = self.write(folder, "b.json", dict(rows=rows, injectedFails=False))
            _, ok = paired.combine(a, b)
        self.assertFalse(ok)


class LookLayout(unittest.TestCase):
    def test_the_styled_layout_is_gated(self):
        def summary(render, layout):
            return dict(renderMs=render, layoutMs=layout, samples=[f"{render}+{layout}/1000KB"])
        records = [dict(kind="RESULT", leg="shape", styledHosts=3000)]
        for arm, layout in (("literal", 40.0), ("literal2", 40.0), ("styled", 60.0)):
            records.append(dict(kind="RESULT", leg="styled", key=f"direct/UpdateAll/{arm}", summary=summary(20.0, layout)))
        for arm in ("maui", "controls", "direct"):
            records.append(dict(kind="RESULT", leg="switch", key=arm, medianMs=10.0))
        with tempfile.TemporaryDirectory(dir=Path(__file__).parent) as folder:
            path = Path(folder) / "x-look.jsonl"
            path.write_text("\n".join(json.dumps(r) for r in records))
            text, ok = paired.summarize_look(str(path))
            gate = json.loads(path.with_suffix(".gate.json").read_text())
        self.assertFalse(ok)
        self.assertIn("direct/UpdateAll/layout", [r["metric"] for r in gate["rows"] if not r["passes"]])


if __name__ == "__main__":
    unittest.main()
