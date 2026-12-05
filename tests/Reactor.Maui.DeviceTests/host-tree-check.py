#!/usr/bin/env python3
"""Checks the Host_Tree fixture's dumps (spec 905 §4.8 premise 8) after a run on Android or an iOS simulator.

    python3 tests/Reactor.Maui.DeviceTests/host-tree-check.py android|ios

The fixture logs `HOST-TREE <registry> <set|cleared> <id>` after each dump; the host saved the tree it read as
artifacts/device-tests/a11y-<id>.xml (uiautomator on Android, XCUITest on iOS). Each dump must list the plain label
(the positive control) and must not list the hidden label or the excluded layout's child; the name must be listed
before the clear and gone after it, with the label's own text back. Listed means a node that carries the text and that
the host doesn't mark accessible="false": XCUITest's source keeps every element and marks the ones VoiceOver skips;
uiautomator's compressed dump drops them. Exits non-zero on any failure or missing dump.
"""
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '..', '..', 'artifacts', 'device-tests')
LINE = re.compile(r'HOST-TREE (controls|direct) (set|cleared) (\d{1,6})\s*$')
TAG = re.compile(r'<[A-Za-z][^>]*>')


def listed(tree, text):
    return any(text in tag and 'accessible="false"' not in tag for tag in TAG.findall(tree))


def main(platform):
    with open(os.path.join(OUT, f'{platform}.log'), errors='replace') as log:
        dumps = [m.groups() for m in (LINE.search(line) for line in log) if m]
    if not dumps:
        print('no HOST-TREE lines in the log (was Host_Tree skipped?)')
        return 1
    failures = 0
    seen = set()
    for registry, state, did in dumps:
        if (registry, state) in seen:
            continue
        seen.add((registry, state))
        path = os.path.join(OUT, f'a11y-{did}.xml')
        if not os.path.exists(path):
            print(f'not ok - {registry} {state}: dump {did} missing')
            failures += 1
            continue
        tree = open(path, errors='replace').read()
        checks = [
            ('the plain label is listed (positive control)', listed(tree, 'ht plain text')),
            ('the hidden label is not listed', not listed(tree, 'ht hidden text')),
            ("the excluded layout's child is not listed", not listed(tree, 'ht excluded child')),
        ]
        # AX3: the image's AutomationId identifies it (the positive control: it is in the tree) and is never its name:
        # not XCUITest's label nor uiautomator's text or content-desc.
        if platform == 'ios':
            # uiautomator's compressed dump drops an unimportant image, so the positive control is XCUITest's.
            checks.append(('the image is in the tree by its AutomationId (positive control)', 'name="ht-image"' in tree))
        checks.append(('the AutomationId is never announced as a name',
                       not re.search(r'(label|text|content-desc)="ht-image"', tree)))
        if state == 'set':
            checks.append(('the name is listed', listed(tree, 'ht described name')))
        else:
            checks.append(('the cleared name is gone', 'ht described name' not in tree))
            checks.append(("the label's own text is back", listed(tree, 'ht cleared text')))
        for what, ok in checks:
            print(f"{'ok' if ok else 'not ok'} - {registry} {state} (dump {did}): {what}")
            failures += 0 if ok else 1
    if len(seen) != 4:
        print(f'not ok - expected 4 dumps (2 registries x set, cleared), found {len(seen)}')
        failures += 1
    print(f'# {failures} failure(s)')
    return 1 if failures else 0


if __name__ == '__main__':
    if len(sys.argv) != 2 or sys.argv[1] not in ('android', 'ios'):
        print(__doc__)
        sys.exit(2)
    sys.exit(main(sys.argv[1]))
