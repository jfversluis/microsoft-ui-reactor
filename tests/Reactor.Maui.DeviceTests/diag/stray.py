#!/usr/bin/env python3
"""Stray input into the running device-test app: a recorded run's host requests performed back to back (as the stale
replay did), from when the new app's log shows its plan. usage: stray.py <udid> <ios-version> <requests-log> <app-log> [loops]"""
import importlib.util, os, re, sys, time
spec = importlib.util.spec_from_file_location('hg', os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'host-gestures.py'))
hg = importlib.util.module_from_spec(spec); spec.loader.exec_module(hg)
udid, ver, src, applog = sys.argv[1:5]
loops = int(sys.argv[5]) if len(sys.argv) > 5 else 1
reqs = []
for line in open(src, errors='replace'):
    line = line.rstrip('\n')
    if m := hg.DESK.search(line):
        reqs.append((m.group(1), int(m.group(2)), [int(v) for v in m.group(3).split()], m.group(4)))
    elif m := hg.PATTERN.search(line):
        reqs.append(('GESTURE', int(m.group(1)), [int(v) for v in m.groups()[1:]], None))
kinds = os.environ.get('STRAY_KINDS')
if kinds: reqs = [r for r in reqs if r[0] in kinds.split(',')]
only = os.environ.get('STRAY_ONLY')  # kind:id, e.g. TAP:7002
if only: reqs = [r for r in reqs if f'{r[0]}:{r[1]}' in only.split(',')]
print(f'stray: {len(reqs)} requests', flush=True)
sid = hg.session(udid, ver)
print('stray: session ready', flush=True)
while not (os.path.exists(applog) and re.search(r'\] 1\.\.\d+', open(applog, errors='replace').read())):
    time.sleep(0.2)
print(time.strftime('%H:%M:%S'), 'stray: app started', flush=True)
pause = float(os.environ.get('STRAY_PAUSE', '0'))
for loop in range(loops):
    for r in reqs:
        time.sleep(pause)
        if 'REACTOR-DEVICE-TESTS-DONE' in open(applog, errors='replace').read():
            print('stray: app done', flush=True); sys.exit(0)
        print(time.strftime('%H:%M:%S'), end=' ', flush=True)
        hg.perform(sid, *r)
