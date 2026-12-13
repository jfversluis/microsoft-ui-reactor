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

The follower takes the log's state when the script starts, before its session: start it before run.sh launches the
app (it may also start while run.sh builds, which removes the previous log first). A log that exists when it starts is a
previous run's and is never replayed; the requests of the run whose REACTOR-RUN line it reads are served, each once.
Its tests: `python3 -m unittest test_host_gestures` in this folder.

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


# REACTOR-RUN <id>, the runner's first line: requests are served per run (their ids start again each run).
RUN = re.compile(r'REACTOR-RUN ([0-9a-f]{8,32})$')
# The bytes that identify a log's run (its first lines carry their timestamps and the run's id).
HEAD_BYTES = 256


class Follower:
    """The requests in the run's log, each once per run, in order.

    A log that exists when the follower starts is a previous run's (run.sh removes it before its build): it is followed
    from its end, never replayed as real input into the new app. A new file (another inode), a shorter one or one whose
    first bytes changed is a new run's, read from its start. A request is served only after its run's REACTOR-RUN line, and is keyed by that run, so a
    new run's ids are never taken for ones already served, and nothing before a run line is performed.
    """

    def __init__(self, path):
        self.path = path
        self.inode = None
        self.head = b''
        self.position = 0
        self.pending = b''
        self.run = None
        self.done = set()
        try:
            st = os.stat(path)
            self.inode, self.position, self.head = st.st_ino, st.st_size, self._head()
            print(f'host-gestures: {os.path.normpath(path)} is a previous run\'s ({st.st_size} bytes): following from its end', flush=True)
        except FileNotFoundError:
            pass

    def _head(self):
        try:
            with open(self.path, 'rb') as log:
                return log.read(HEAD_BYTES)
        except FileNotFoundError:
            return b''

    def poll(self):
        """[(kind, id, nums, name)] for the complete lines written since the last poll."""
        try:
            st = os.stat(self.path)
        except FileNotFoundError:
            return []
        # A new run's log: another file, a shorter one, or one rewritten in place (its first bytes differ), however long.
        if st.st_ino != self.inode or st.st_size < self.position or (self.head and self._head()[:len(self.head)] != self.head):
            self.inode, self.position, self.pending, self.run = st.st_ino, 0, b'', None
            self.head = b''
        if len(self.head) < HEAD_BYTES:
            self.head = self._head()
        with open(self.path, 'rb') as log:
            log.seek(self.position)
            chunk = log.read()
            self.position = log.tell()
        data = self.pending + chunk
        # Only whole lines: a request read while its line is still being written would be cut short.
        cut = data.rfind(b'\n') + 1
        self.pending = data[cut:]
        requests = []
        for line in data[:cut].decode('utf-8', 'replace').splitlines():
            line = line.rstrip('\r')
            if match := RUN.search(line):
                self.run = match.group(1)
                continue
            if self.run is None:
                continue
            if match := DUMP.search(line):
                request = ('DUMP', int(match.group(1)), [], None)
            elif match := DESK.search(line):
                request = (match.group(1), int(match.group(2)), [int(v) for v in match.group(3).split()], match.group(4))
            elif match := PATTERN.search(line):
                request = ('GESTURE', int(match.group(1)), [int(v) for v in match.groups()[1:]], None)
            else:
                continue
            key = (self.run, request[0], request[1])
            if key in self.done:
                continue
            self.done.add(key)
            requests.append(request)
        return requests


def perform(sid, kind, rid, nums, name):
    started = time.time()
    try:
        if kind == 'DUMP':
            source = call('GET', f'/session/{sid}/source', timeout=120)['value']
            with open(os.path.join(os.path.dirname(LOG), f'a11y-{rid}.xml'), 'w') as out:
                out.write(source)
            print(f'dump {rid}: {len(source)} characters', flush=True)
            return
        if kind == 'GESTURE':
            x, y, dx, move, hold = nums
            args = {'pressDuration': 0.05, 'holdDuration': hold / 1000.0, 'velocity': abs(dx) / max(move / 1000.0, 0.01),
                    'fromX': x, 'fromY': y, 'toX': x + dx, 'toY': y}
            call('POST', f'/session/{sid}/execute/sync', {'script': 'mobile: dragFromToWithVelocity', 'args': [args]}, timeout=120)
            print(f'gesture {rid}: {x},{y} dx {dx} over {move} ms, hold {hold} ms ({time.time() - started:.2f} s)', flush=True)
            return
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


def main(udid, version, path=LOG, start=None, polls=None):
    """Follows the log from now, then opens the session (which can take minutes: WebDriverAgent's build and launch).

    The follower takes the log's state before the session: a log the run writes while the session starts is the run's,
    read from its start, not a previous run's. `start` and `polls` are for tests (the session factory, a bounded loop).
    """
    follower = Follower(path)
    sid = (start or session)(udid, version)
    print('host-gestures: following', os.path.normpath(path), flush=True)
    while polls is None or polls > 0:
        for request in follower.poll():
            perform(sid, *request)
        if polls is not None:
            polls -= 1
        time.sleep(0.05)


if __name__ == '__main__':
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(sys.argv[1], sys.argv[2])
