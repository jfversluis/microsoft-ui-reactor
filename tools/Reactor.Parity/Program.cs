using Microsoft.UI.Reactor.Parity;

// The parity harness (spec 909 PH1). 5-1 builds it mode by mode; a mode not built yet says so and exits 2.
if (args.Length == 0)
{
    Console.Error.WriteLine("usage: Reactor.Parity <run|calibrate|thresholds|controls|premises|premises-analyze|report|patch-check|doctor> [--name value]...");
    return 2;
}
var mode = args[0];
var rest = new Args(args.Skip(1));
switch (mode)
{
    case "premises":
        return Premises.Run(rest);
    case "premises-analyze":
        return PremisesAnalyze.Run(rest);
    case "run":
        return RunMode.Run(rest);
    case "diff":
    {
        // Investigation helper: two PNGs → the comparator's numbers, and the diff image when --out is given.
        var a = RgbaImage.Load(rest.Get("a"));
        var b = RgbaImage.Load(rest.Get("b"));
        var tol = int.Parse(rest.Get("tol", "0"));
        var r = PixelDiff.Diff(a, b, tol);
        Console.WriteLine($"{a.Width}x{a.Height} vs {b.Width}x{b.Height}: size mismatch {r.SizeMismatch}, {r.DiffPixels} px ({r.Pct:0.####}%), cluster {r.MaxCluster}, mean {r.MeanDelta:0.####}, max delta {r.MaxDelta}");
        if (rest.Optional("out") is { } o) DiffImage.Render(a, b, tol).SavePng(o);
        return 0;
    }
    case "calibrate":
        return CalibrateMode.Run(rest);
    case "controls":
        return ControlsMode.Run(rest);
    case "patch-check":
        return PatchCheckMode.Run(rest);
    case "thresholds":
        return ThresholdsMode.Run(rest);
    case "report":
        return ReportMode.Run(rest);
    case "doctor":
        Console.Error.WriteLine($"'{mode}' is not built yet (spec 909 5-1).");
        return 2;
    default:
        Console.Error.WriteLine($"Unknown mode '{mode}'.");
        return 2;
}
