"""A stub repository named vsex in a temp folder with the lane scripts copied in, and stubs for exmod.sh, uv, pnpm,
dotnet and vsshape, each logging its call."""
import json
import os
import pathlib
import shutil
import subprocess
import tempfile
import time
import unittest

SCRIPTS = pathlib.Path(__file__).resolve().parents[1]

EXMOD = '''#!/usr/bin/env bash
printf '%s\\t%s\\tlock=%s\\thold=%s\\theavy=%s\\tgame=%s\\n' "${PWD##*/}" "$*" "${EXMOD_BUILD_LOCK##*/}" "${EXMOD_HOLD_PID:+yes}" \\
  "$EXMOD_HEAVY" "$(readlink .game)" >> "$CALLS"
[ -z "$EXMOD_BUILD_LOCK" ] || [ -n "$NO_LOCK_LINE" ] || echo "build lock: taken"
eval "$HOOK"
[ ! -e red.txt ] || [ "$1" != test ] || { echo "  Failed Stub.RedClass.Bad"; exit 1; }
[ "$*" != "$RED_STEP" ] || exit 1
exit 0
'''
DOTNET = '''#!/usr/bin/env bash
printf 'dotnet|%s|heap=%s|parked=%s|write=%s|recordings=%s\\n' "$3" "$DOTNET_GCHeapHardLimit" "$EXMOD_PARKED" \\
  "$EX_WRITE_SETUPS" "$EX_GATE_RECORDINGS" >> "$CALLS"
case "$3" in
  *absent*) echo "No test matches the given testcase filter" ;;
  *broken*) printf '  Failed Stub.Row (row: broken) [1 s]\\n  Error Message:\\n   it broke\\n  Stack Trace:\\n'; exit 1 ;;
esac
'''
TOOL = '''#!/bin/sh
echo "$(basename "$0")|$*|exmod=$(env | grep -c '^EXMOD_')" >> "$CALLS"
'''
VSSHAPE = '''#!/usr/bin/env bash
echo "vsshape|$*" >> "$CALLS"
exit "${GATE_EXIT:-0}"
'''
TINY_TEST = 'import unittest\nclass T(unittest.TestCase):\n    def test_a(self): pass\n'
MANIFEST = {'affectedAlways': ['GuardA'], 'partitions': {'IronIndustryExpanded.Tests': {'parts': [
    {'filter': 'DisplayName~row: big', 'heapGb': 20}]}}}


def put(path, text, mode=None):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text)
    if mode:
        path.chmod(mode)
    return path


class LaneCase(unittest.TestCase):
    def setUp(self):
        self.tmp = pathlib.Path(os.path.realpath(tempfile.mkdtemp()))
        self.addCleanup(shutil.rmtree, self.tmp, True)
        self.main, self.root = self.tmp / 'vsex', self.tmp / 'vsex-work'
        self.trees = self.root / 'sessions' / '.worktrees'
        self.logs = self.root / 'work' / 'landings'
        self.calls_file = put(self.tmp / 'calls', '')
        bin = self.tmp / 'bin'
        for name, text in (('uv', TOOL), ('pnpm', TOOL), ('dotnet', DOTNET), ('vsshape', VSSHAPE)):
            put(bin / name, text, 0o755)
        self.env = {k: v for k, v in os.environ.items()
                    if not k.startswith(('EXMOD_', 'LANE_', 'GIT_', 'EX_', 'START_CHECK_'))}
        self.env.update(GIT_AUTHOR_NAME='t', GIT_AUTHOR_EMAIL='t@t', GIT_COMMITTER_NAME='t', GIT_COMMITTER_EMAIL='t@t',
                        GIT_CONFIG_GLOBAL='/dev/null', HOME=str(self.tmp / 'home'), PATH=f'{bin}:{os.environ["PATH"]}',
                        CALLS=str(self.calls_file), LANE_HOLD_WAIT='0', LANE_CLOSING=str(self.tmp / 'closing'),
                        LANE_DOTNET=str(bin / 'dotnet'), VSSHAPE=str(bin / 'vsshape'),
                        EXMOD_RUN_LOG=str(self.tmp / 'runs.jsonl'), EXMOD_TIMES_DIR=str(self.tmp / 'times'))
        for script in ('lane', 'lane-land', 'lane-gate', 'lane-tree', 'lanes.py', 'start-check', 'gated'):
            (self.main / 'tools' / 'workspace').mkdir(parents=True, exist_ok=True)
            shutil.copy2(SCRIPTS / script, self.main / 'tools' / 'workspace' / script)
        put(self.main / 'scripts' / 'exmod.sh', EXMOD, 0o755)
        put(self.main / 'exmod.json', json.dumps(MANIFEST))
        put(self.main / '.gitignore', '__pycache__/\n/.game\n.exmod/\n')
        put(self.main / 'a.txt', 'one\n')
        put(self.main / 'tools' / 'exmod' / 'tools' / 'test_a.py', TINY_TEST)
        put(self.main / 'tools' / 'workspace' / 'tests' / 'test_b.py', TINY_TEST)
        for folder in ('tools/vsshape', 'tools/family', 'wiki/site'):
            put(self.main / folder / 'keep', '')
        (self.tmp / 'installs' / '.game').mkdir(parents=True)
        (self.main / '.game').symlink_to(self.tmp / 'installs' / '.game')
        self.git(self.main, 'init', '-q', '-b', 'dev')
        self.commit(self.main, 'first')
        self.git(self.tmp, 'init', '-q', '--bare', 'origin.git')
        self.git(self.main, 'remote', 'add', 'origin', str(self.tmp / 'origin.git'))
        self.git(self.main, 'push', '-q', 'origin', 'dev')

    def git(self, cwd, *args):
        p = subprocess.run(['git', *args], cwd=cwd, capture_output=True, text=True, env=self.env)
        self.assertEqual(p.returncode, 0, p.stderr)
        return p.stdout.strip()

    def commit(self, tree, message='work', **files):
        """Writes each file (`name__ext` stands for name.ext) and commits all of `tree`."""
        for name, text in files.items():
            put(tree / name.replace('__', '.'), text)
        self.git(tree, 'add', '.')
        self.git(tree, 'commit', '-qm', message)

    def head(self, ref='dev'):
        return self.git(self.main, 'rev-parse', ref)

    def run_script(self, script, *args, cwd=None, **env):
        return subprocess.run([str(self.main / 'tools' / 'workspace' / script), *args], cwd=cwd or self.main,
                              capture_output=True, text=True, env={**self.env, **env}, timeout=60)

    def lane(self, *args, **env):
        return self.run_script('lane', *args, **env)

    def ok(self, p, code=0):
        self.assertEqual(p.returncode, code, p.stdout + p.stderr)
        return p.stdout

    def new_lane(self, branch, **files):
        """A lane off dev with `files` committed on it."""
        tree = pathlib.Path(self.ok(self.lane('new', branch)).strip())
        if files:
            self.commit(tree, branch, **files)
        return tree

    def closed(self, branch, **files):
        """A lane with a green closing record on its head."""
        tree = self.new_lane(branch, **files)
        put(self.tmp / 'closing' / f'vsex-{branch}.json', json.dumps({'head': self.head(branch), 'exit': 0}))
        return tree

    def calls(self, tree=None):
        """The logged calls; with `tree`, the exmod arguments of those made in the worktree of that name."""
        lines = self.calls_file.read_text().splitlines()
        if tree is None:
            return lines
        return [l.split('\t')[1] for l in lines if l.startswith(f'{tree}\t')]

    def until(self, what, ready, seconds=30):
        end = time.time() + seconds
        while not ready():
            self.assertLess(time.time(), end, f'{what} did not happen')
            time.sleep(0.05)
