"""Checks host-gestures.py's log follower: python3 -m unittest test_host_gestures (from this folder).

A previous run's log must never be replayed as real input into a new app, and a new run's requests must all be served,
whatever their ids and however long the new log is when the follower first sees it.
"""
import importlib.util
import os
import tempfile
import unittest
from pathlib import Path

_spec = importlib.util.spec_from_file_location('host_gestures', Path(__file__).with_name('host-gestures.py'))
host_gestures = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(host_gestures)

PREFIX = '2026-12-13 13:36:04.123 Reactor.Maui.DeviceTests[4242:77] '


def lines(run, *requests, filler=0):
    text = [f'{PREFIX}REACTOR-RUN {run}', f'{PREFIX}# Reactor MAUI device tests on iOS 26.0 (Phone, Virtual)']
    text += [f'{PREFIX}#   filler {i:06d} ' + 'x' * 60 for i in range(filler)]
    text += [PREFIX + r for r in requests]
    return ''.join(t + '\n' for t in text)


OLD = lines('a' * 32, 'REACTOR-TAP 1 10 20', 'REACTOR-LDRAG 2 1 2 3 4 5 6', 'REACTOR-PINCH 7003 200 150',
            'REACTOR-GESTURE 9 100 200 150 300 0', filler=200)


class Follower(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.log = os.path.join(self.dir.name, 'ios.log')

    def tearDown(self):
        self.dir.cleanup()

    def write(self, text, mode='w'):
        with open(self.log, mode) as log:
            log.write(text)

    def test_a_previous_runs_log_is_never_replayed(self):
        self.write(OLD)
        follower = host_gestures.Follower(self.log)
        self.assertEqual([], follower.poll())
        # Even when it grows: nothing of it is this follower's run.
        self.write(PREFIX + 'REACTOR-TAP 3 1 1\n', 'a')
        self.assertEqual([], follower.poll())

    def test_the_planted_log_would_be_replayed_from_its_start(self):
        # Positive control: the same lines in a log that appears after the follower started are served.
        follower = host_gestures.Follower(self.log)
        self.write(OLD)
        self.assertEqual(['TAP', 'LDRAG', 'PINCH', 'GESTURE'], [r[0] for r in follower.poll()])

    def test_a_new_run_with_the_same_ids_is_served_even_when_its_log_outgrew_the_old_one(self):
        self.write(OLD)
        follower = host_gestures.Follower(self.log)
        self.assertEqual([], follower.poll())
        os.remove(self.log)
        self.write(lines('b' * 32, 'REACTOR-TAP 1 11 21', 'REACTOR-PINCH 7003 50 -150', filler=400))
        self.assertGreater(os.path.getsize(self.log), len(OLD))
        self.assertEqual([('TAP', 1, [11, 21], None), ('PINCH', 7003, [50, -150], None)], follower.poll())

    def test_ids_a_run_served_are_served_again_in_the_next_run(self):
        follower = host_gestures.Follower(self.log)
        self.write(lines('f' * 32, 'REACTOR-TAP 1 10 20', 'REACTOR-PINCH 7003 200 150'))
        self.assertEqual(['TAP', 'PINCH'], [r[0] for r in follower.poll()])
        os.remove(self.log)
        self.write(lines('9' * 32, 'REACTOR-TAP 1 10 20', 'REACTOR-PINCH 7003 200 150', filler=400))
        self.assertEqual(['TAP', 'PINCH'], [r[0] for r in follower.poll()])

    def test_a_log_rewritten_in_place_is_a_new_run(self):
        self.write(OLD)
        follower = host_gestures.Follower(self.log)
        self.write(lines('c' * 32, 'REACTOR-GESTURE 9 1 2 3 4 5', filler=400))
        self.assertEqual([('GESTURE', 9, [1, 2, 3, 4, 5], None)], follower.poll())

    def test_each_request_once_per_run_and_only_after_its_run_line(self):
        follower = host_gestures.Follower(self.log)
        self.write(PREFIX + 'REACTOR-TAP 1 5 5\n')
        self.assertEqual([], follower.poll())
        self.write(lines('d' * 32, 'REACTOR-TAP 1 5 5', 'REACTOR-TAP 1 5 5', 'REACTOR-A11Y-DUMP 4'), 'a')
        self.assertEqual([('TAP', 1, [5, 5], None), ('DUMP', 4, [], None)], follower.poll())

    def test_a_line_still_being_written_waits_for_its_end(self):
        follower = host_gestures.Follower(self.log)
        self.write(lines('e' * 32) + PREFIX + 'REACTOR-TAP 5 10')
        self.assertEqual([], follower.poll())
        self.write('0 20\n', 'a')
        self.assertEqual([('TAP', 5, [100, 20], None)], follower.poll())


class Main(unittest.TestCase):
    """The script's entry: the follower takes the log's state before the session, which can take minutes to open."""

    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.log = os.path.join(self.dir.name, 'ios.log')
        self.performed = []
        self.saved = host_gestures.perform, host_gestures.time.sleep
        host_gestures.perform = lambda sid, kind, rid, nums, name: self.performed.append((sid, kind, rid))
        host_gestures.time.sleep = lambda seconds: None

    def tearDown(self):
        host_gestures.perform, host_gestures.time.sleep = self.saved
        self.dir.cleanup()

    def test_a_log_the_run_writes_while_the_session_starts_is_served(self):
        def start(udid, version):
            # run.sh launched the app while the session was opening.
            with open(self.log, 'w') as log:
                log.write(lines('a' * 32, 'REACTOR-TAP 7001 10 20', 'REACTOR-PINCH 7003 200 150'))
            return 'sid'
        host_gestures.main('udid', '27.0', path=self.log, start=start, polls=2)
        self.assertEqual([('sid', 'TAP', 7001), ('sid', 'PINCH', 7003)], self.performed)

    def test_a_previous_runs_log_is_still_not_replayed(self):
        with open(self.log, 'w') as log:
            log.write(OLD)
        host_gestures.main('udid', '27.0', path=self.log, start=lambda udid, version: 'sid', polls=2)
        self.assertEqual([], self.performed)


if __name__ == '__main__':
    unittest.main()
