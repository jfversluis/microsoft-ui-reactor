#!/usr/bin/env python3
"""Performs device-test drags as real XCUITest touches on an iOS simulator (spec 904 §5.1).

An app can't inject real touches into itself on iOS, so fixtures that need one log
`REACTOR-GESTURE <id> <x> <y> <dx> <moveMs> <holdMs>` (window points) and wait for UIKit to report
the touch. This script follows the run's log and performs each drag through an Appium XCUITest
session (`mobile: dragFromToWithVelocity`, which presses, drags at a velocity and holds before lifting).

    appium --address 127.0.0.1 --port 4723 &   # with the xcuitest driver installed; loopback only:
                                               # an Appium server drives the simulator for whoever reaches it
    python3 tests/Reactor.Maui.DeviceTests/host-gestures.py <udid> <ios-version> &
    REACTOR_HOST_GESTURES=1 REACTOR_DEVICE_TEST_FILTER=Characterize_Carousel \
      tests/Reactor.Maui.DeviceTests/run.sh ios <udid>

Android needs none of this: run.sh answers REACTOR-GESTURE itself with `adb shell input motionevent`.
"""
import json
import os
import re
import sys
import time
import urllib.error
import urllib.request

BASE = os.environ.get('APPIUM_URL', 'http://127.0.0.1:4723')
HERE = os.path.dirname(os.path.abspath(__file__))
LOG = os.path.join(HERE, '..', '..', 'artifacts', 'device-tests', 'ios.log')
# The whole request, integers only, at the end of its log line.
# REACTOR-A11Y-DUMP <id>: the accessibility tree as XCUITest reads it (the session's page source), saved beside the log.
DUMP = re.compile(r'REACTOR-A11Y-DUMP (\d{1,6})$', re.MULTILINE)
PATTERN = re.compile(r'REACTOR-GESTURE (\d{1,6}) (-?\d{1,5}) (-?\d{1,5}) (-?\d{1,5}) (\d{1,5}) (\d{1,5})$', re.MULTILINE)
# Spec 906 (4e) requests, integers only except the key name (a letter, a digit or one of KEY_NAMES):
# REACTOR-TAP <id> <x> <y>; REACTOR-HOLD <id> <x> <y> <ms>; REACTOR-LDRAG <id> <x> <y> <x2> <y2> <pressMs> <moveMs>;
# REACTOR-PINCH <id> <scale%> <velocity%> (the element whose accessibility id is reactor-pinch-target);
# REACTOR-KEYS <id> <XCUIKeyModifierFlags> <key> (iPad: `mobile: keys`); REACTOR-HOVER <id> <x> <y> (a W3C mouse move, tried);
# REACTOR-BACKGROUND <id> <seconds> (the home button, then the device-test app activated again: a real deactivation).
DESK = re.compile(r'REACTOR-(TAP|HOLD|LDRAG|PINCH|KEYS|HOVER|BACKGROUND) (\d{1,6})((?: -?\d{1,5}){1,6})(?: ([A-Za-z0-9]{1,6}))?$', re.MULTILINE)
KEY_NAMES = {'TAB': '\t', 'RETURN': '\r', 'ESC': '\u001b', 'SPACE': ' '}


def call(method, path, body=None, timeout=1200):
    data = None if body is None else json.dumps(body).encode()
    request = urllib.request.Request(BASE + path, method=method, data=data, headers={'Content-Type': 'application/json'})
    try:
        with urllib.request.urlopen(request, timeout=timeout) as response:
            return json.loads(response.read())
    except urllib.error.HTTPError as error:
        raise RuntimeError(error.read().decode()[:2000]) from error


def session(udid, version):
    # Headless: the simulators run without Simulator.app. The first session builds WebDriverAgent.
    caps = {
        'platformName': 'iOS', 'appium:automationName': 'XCUITest', 'appium:udid': udid,
        'appium:platformVersion': version, 'appium:noReset': True, 'appium:isHeadless': True,
        'appium:wdaLaunchTimeout': 600000, 'appium:wdaConnectionTimeout': 600000, 'appium:newCommandTimeout': 7200,
    }
    # A shared machine may keep another device's WebDriverAgent on the default port, which would answer this session's
    # requests ("Session does not exist"): REACTOR_WDA_PORT gives this run its own.
    if os.environ.get('REACTOR_WDA_PORT'):
        caps['appium:wdaLocalPort'] = int(os.environ['REACTOR_WDA_PORT'])
    sid = call('POST', '/session', {'capabilities': {'alwaysMatch': caps}})['value']['sessionId']
    # XCUITest waits for the app to be idle before each action; an app that's always animating (a
    # fixture waiting in a loop) would delay the first drag past the fixture's patience.
    call('POST', f'/session/{sid}/appium/settings', {'settings': {'waitForIdleTimeout': 0, 'animationCoolOffTimeout': 0}})
    return sid


def follow(sid):
    done, position = set(), 0
    print('host-gestures: following', os.path.normpath(LOG), flush=True)
    while True:
        try:
            size = os.path.getsize(LOG)
        except FileNotFoundError:
            time.sleep(0.2)
            continue
        if size < position:
            # run.sh started a new run: gesture ids start again.
            position = 0
            done.clear()
        with open(LOG, 'r', errors='replace') as log:
            log.seek(position)
            data = log.read()
            position = log.tell()
        for match in DUMP.finditer(data):
            did = int(match.group(1))
            if ('dump', did) in done:
                continue
            done.add(('dump', did))
            try:
                source = call('GET', f'/session/{sid}/source', timeout=120)['value']
                with open(os.path.join(os.path.dirname(LOG), f'a11y-{did}.xml'), 'w') as out:
                    out.write(source)
                print(f'dump {did}: {len(source)} characters', flush=True)
            except Exception as error:  # noqa: BLE001 - a failed dump is reported; the fixture doesn't wait on it
                print(f'dump {did} failed: {error}', flush=True)
        for match in DESK.finditer(data):
            kind, rid = match.group(1), int(match.group(2))
            if (kind, rid) in done:
                continue
            done.add((kind, rid))
            nums = [int(v) for v in match.group(3).split()]
            name = match.group(4)
            started = time.time()
            try:
                if kind == 'TAP':
                    call('POST', f'/session/{sid}/execute/sync', {'script': 'mobile: tap', 'args': [{'x': nums[0], 'y': nums[1]}]}, timeout=120)
                elif kind == 'HOLD':
                    call('POST', f'/session/{sid}/execute/sync', {'script': 'mobile: touchAndHold', 'args': [{'x': nums[0], 'y': nums[1], 'duration': nums[2] / 1000.0}]}, timeout=120)
                elif kind == 'LDRAG':
                    x, y, x2, y2, press, move = nums
                    distance = max(1.0, ((x2 - x) ** 2 + (y2 - y) ** 2) ** 0.5)
                    args = {'pressDuration': max(0.05, press / 1000.0), 'holdDuration': 0.3, 'velocity': distance / max(move / 1000.0, 0.05),
                            'fromX': x, 'fromY': y, 'toX': x2, 'toY': y2}
                    call('POST', f'/session/{sid}/execute/sync', {'script': 'mobile: dragFromToWithVelocity', 'args': [args]}, timeout=120)
                elif kind == 'PINCH':
                    found = call('POST', f'/session/{sid}/element', {'using': 'accessibility id', 'value': 'reactor-pinch-target'}, timeout=60)['value']
                    element = found.get('ELEMENT') or found.get('element-6066-11e4-a52e-4f735466cecf')
                    call('POST', f'/session/{sid}/execute/sync', {'script': 'mobile: pinch', 'args': [{'elementId': element, 'scale': nums[0] / 100.0, 'velocity': nums[1] / 100.0}]}, timeout=120)
                elif kind == 'KEYS':
                    key = KEY_NAMES.get(name, (name or '').lower())
                    call('POST', f'/session/{sid}/execute/sync', {'script': 'mobile: keys', 'args': [{'keys': [{'key': key, 'modifierFlags': nums[0]}]}]}, timeout=120)
                elif kind == 'BACKGROUND':
                    call('POST', f'/session/{sid}/execute/sync', {'script': 'mobile: pressButton', 'args': [{'name': 'home'}]}, timeout=120)
                    time.sleep(nums[0])
                    call('POST', f'/session/{sid}/execute/sync', {'script': 'mobile: activateApp', 'args': [{'bundleId': 'com.microsoft.reactor.maui.devicetests'}]}, timeout=120)
                elif kind == 'HOVER':
                    actions = [{'type': 'pointer', 'id': 'mouse', 'parameters': {'pointerType': 'mouse'},
                                'actions': [{'type': 'pointerMove', 'duration': 250, 'x': nums[0], 'y': nums[1]}]}]
                    call('POST', f'/session/{sid}/actions', {'actions': actions}, timeout=120)
                print(f'{kind.lower()} {rid}: {nums} {name or ""} ({time.time() - started:.2f} s)', flush=True)
            except Exception as error:  # noqa: BLE001 - a failed request is reported; the fixture logs what it saw
                print(f'{kind.lower()} {rid} failed: {error}', flush=True)
        for match in PATTERN.finditer(data):
            gid, x, y, dx, move, hold = (int(v) for v in match.groups())
            if gid in done:
                continue
            done.add(gid)
            args = {'pressDuration': 0.05, 'holdDuration': hold / 1000.0, 'velocity': abs(dx) / max(move / 1000.0, 0.01),
                    'fromX': x, 'fromY': y, 'toX': x + dx, 'toY': y}
            started = time.time()
            try:
                call('POST', f'/session/{sid}/execute/sync', {'script': 'mobile: dragFromToWithVelocity', 'args': [args]}, timeout=120)
                print(f'gesture {gid}: {x},{y} dx {dx} over {move} ms, hold {hold} ms ({time.time() - started:.2f} s)', flush=True)
            except Exception as error:  # noqa: BLE001 - a failed gesture is reported, the fixture times out
                print(f'gesture {gid} failed: {error}', flush=True)
        time.sleep(0.05)


if __name__ == '__main__':
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    follow(session(sys.argv[1], sys.argv[2]))
