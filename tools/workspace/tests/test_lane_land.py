"""lane land-code, hold-status and hold-clear."""
import fcntl
import json
import os
import signal
import subprocess
import unittest

from fixture import LaneCase, put

ENV_TEST = '''import os, unittest
class T(unittest.TestCase):
    def test_env(self): self.assertEqual([k for k in os.environ if k.startswith('EXMOD_')], [])
'''
STEPS = ['format -Check', 'build -Tests', 'verify', 'smoke', 'test -NoBuild']


class Landing(LaneCase):
    def setUp(self):
        super().setUp()
        self.int = self.new_lane('int', b__txt='int\n')
        self.first = self.head()

    def land(self, *args, **env):
        return self.lane('land-code', *args, **env)

    def start(self, *args, **env):
        out = (self.tmp / 'out').open('w')
        self.addCleanup(out.close)
        p = subprocess.Popen([str(self.main / 'tools' / 'workspace' / 'lane'), 'land-code', *args], cwd=self.main,
                             stdout=out, stderr=subprocess.STDOUT, env={**self.env, **env})
        self.addCleanup(p.wait)
        self.addCleanup(p.kill)
        return p

    def report(self, name='report.txt'):
        folder, = self.logs.glob('*-frozen')
        return (folder / name).read_text()

    def latest(self):
        return (self.logs / 'frozen-latest.txt').read_text().split()[0]


class Green(Landing):
    def test_green_lands_the_commit_and_pushes_it(self):
        self.ok(self.land())
        self.assertEqual(self.head(), self.head('int'))
        self.assertEqual(self.git(self.tmp / 'origin.git', 'rev-parse', 'dev'), self.head('int'))
        self.assertFalse((self.trees / 'vsex-frozen').exists())
        self.assertEqual(sorted(self.calls('vsex-frozen')), sorted(STEPS))
        for line in (l for l in self.calls() if l.startswith('vsex-frozen\t')):
            locked = '' if '\ttest ' in line else '.vsex-build.lock'
            self.assertIn(f'\tlock={locked}\thold=yes\theavy=\tgame={self.tmp / "installs" / ".game"}', line)
        self.assertEqual(sorted({l.split('|')[0] for l in self.calls() if l.startswith(('uv|', 'pnpm|'))}), ['pnpm', 'uv'])
        self.assertIn('coverage: not run', self.report('summary.txt'))
        self.assertFalse((self.root / 'work' / 'master' / 'hold-tests').exists())
        self.assertEqual(self.latest(), 'GREEN')

    def test_the_steps_that_are_not_exmod_get_none_of_its_variables(self):
        for folder in ('exmod/tools', 'workspace/tests'):
            put(self.int / 'tools' / folder / 'test_env.py', ENV_TEST)
        self.commit(self.int)
        self.ok(self.land('--no-push', EXMOD_STOP_ON_RED='0'))
        self.assertEqual({l.split('|')[-1] for l in self.calls() if l.startswith(('uv|', 'pnpm|'))}, {'exmod=0'})

    def test_coverage_runs_last_when_asked(self):
        self.ok(self.land('--coverage', '--no-push'))
        self.assertEqual(self.calls('vsex-frozen')[-1], 'test -Coverage')
        self.assertIn('\ttest -Coverage\tlock=.vsex-build.lock\t', self.calls()[-1])
        self.assertNotIn('coverage: not run', self.report('summary.txt'))

    def test_no_ff_moves_nothing(self):
        out = self.ok(self.land('--no-ff'))
        self.assertIn('would land', out)
        self.assertEqual(self.head(), self.first)


class Red(Landing):
    def test_a_red_step_moves_nothing_and_resume_runs_only_what_was_not_green(self):
        self.ok(self.land(RED_STEP='smoke'), 1)
        self.assertEqual(self.head(), self.first)
        self.assertEqual(self.git(self.tmp / 'origin.git', 'rev-parse', 'dev'), self.first)
        self.assertIn('Step: smoke', self.report())
        self.assertIn('coverage: not run', self.report())
        self.assertEqual(self.latest(), 'RED')
        self.calls_file.write_text('')
        self.ok(self.land('--resume'))
        self.assertEqual(self.calls('vsex-frozen'), ['smoke'])
        self.assertEqual([l for l in self.calls() if l.startswith(('uv|', 'pnpm|'))], [])
        self.assertEqual(self.head(), self.head('int'))

    def test_resume_refuses_a_worktree_with_changes(self):
        self.ok(self.land(RED_STEP='smoke'), 1)
        put(self.trees / 'vsex-frozen' / 'a.txt', 'edited\n')
        self.ok(self.land('--resume'), 3)
        self.assertEqual(self.head(), self.first)

    def test_a_build_without_the_lock_line_is_red(self):
        self.ok(self.land(NO_LOCK_LINE='1'), 1)
        self.assertIn('Step: build', self.report())
        self.assertEqual(self.head(), self.first)

    def suite(self, part='p', fallen='', named='1.22/A.Tests', **env):
        """Lands with a suite red on one run-log row of `part`; the rerun of the red parts is green."""
        hook = ('case "$*" in "test -NoBuild") '
                f'printf \'{{"run":"%s","label":"1.22/A.Tests/p","part":"{part}","exit":1,"failures":["T.Bad"]}}\\n\' '
                '"$EXMOD_RUN_ID" >> "$EXMOD_RUN_LOG"; '
                f'echo "{fallen}"; echo "1 test run(s) failed: {named}"; exit 1 ;; esac')
        return self.land('--no-push', HOOK=hook, **env)

    def test_a_suite_red_by_parts_alone_runs_them_once_more(self):
        self.ok(self.suite())
        self.assertIn('test -NoBuild -Parts red', self.calls('vsex-frozen'))
        self.assertEqual(self.head(), self.head('int'))

    def test_a_suite_a_rerun_of_parts_cannot_clear_stays_red(self):
        for what, red in (('a host without parts', {'part': ''}), ('a fallen count', {'fallen': 'count fell below 9'}),
                          ('an assembly with no tests', {'named': '1.22/A.Tests, 1.22/B.Tests'})):
            with self.subTest(what):
                self.calls_file.write_text('')
                self.ok(self.suite(**red), 1)
                self.assertNotIn('test -NoBuild -Parts red', self.calls('vsex-frozen'))
                self.assertEqual(self.head(), self.first)


class Refused(Landing):
    def test_changes_dev_would_overwrite_are_refused(self):
        put(self.main / 'b.txt', 'mine\n')
        p = self.land()
        self.ok(p, 3)
        self.assertIn('b.txt', p.stderr)
        self.assertEqual(self.calls(), [])
        self.assertEqual(self.latest(), 'REFUSED')

    def test_dev_is_checked_again_after_the_wait_for_the_lock(self):
        self.root.mkdir(exist_ok=True)
        with (self.root / '.land.lock').open('w') as lock:
            fcntl.flock(lock, fcntl.LOCK_EX)
            p = self.start()
            self.until('the wait', lambda: 'waiting for .land.lock' in (self.tmp / 'out').read_text())
            self.commit(self.main, c__txt='dev\n')
        self.assertEqual(p.wait(30), 3)
        self.assertEqual(self.calls(), [])


class Time(Landing):
    def test_a_step_past_its_limit_is_killed_and_time_queued_for_memory_does_not_count(self):
        self.ok(self.land(LANE_STEP_TIMEOUT='1', HOOK='[ "$1" != verify ] || sleep 20'), 1)
        self.assertIn('Step: verify', self.report())
        queued = ('[ "$1" != verify ] || { echo "memory: s waits for 1 GiB"; sleep 2.5; echo "memory: s took 1 GiB"; }')
        self.ok(self.land('--no-push', LANE_STEP_TIMEOUT='1', HOOK=queued))


class Hold(Landing):
    def hold(self):
        return self.root / 'work' / 'master' / 'hold-tests'

    def test_a_killed_landing_releases_the_hold(self):
        mark = self.tmp / 'mark'
        p = self.start(HOOK=f'[ "$1" != format ] || {{ touch {mark}; sleep 3; }}')
        self.until('the step', mark.exists)
        self.assertEqual(self.hold().read_text().split()[0], str(p.pid))
        p.send_signal(signal.SIGTERM)
        self.assertEqual(p.wait(30), 128 + signal.SIGTERM)
        self.assertFalse(self.hold().exists())
        self.assertEqual(self.head(), self.first)
        self.assertEqual(self.latest(), 'RED')

    def test_only_a_stale_hold_is_cleared(self):
        put(self.hold(), f'{os.getpid()}\nnow\n')
        self.assertEqual(self.ok(self.lane('hold-status')).split()[:2], ['live', str(os.getpid())])
        self.ok(self.lane('hold-clear'), 3)
        self.assertTrue(self.hold().exists())
        dead = subprocess.Popen(['true'])
        dead.wait()
        put(self.hold(), f'{dead.pid}\nthen\n')
        self.ok(self.lane('hold-clear'))
        self.assertFalse(self.hold().exists())


if __name__ == '__main__':
    unittest.main()
