"""What the lane scripts share: the repository, its work folder and the steps run in a worktree.

MAIN is the main checkout of the repository this file is in, whichever of its worktrees runs it. ROOT is the work folder,
LANE_ROOT or the folder `<name of MAIN>-work` beside MAIN: it holds sessions/.worktrees, the locks and work/, whose
master/ has the test hold and the lists of parked setups and of test-tree lanes. Logs go to LANE_LOGS, default
ROOT/work/landings."""
import datetime
import os
import pathlib
import shutil
import signal
import subprocess
import time


def git(cwd, *args):
    return subprocess.run(['git', '-C', str(cwd), *args], capture_output=True, text=True)


MAIN = pathlib.Path(git(pathlib.Path(__file__).resolve().parent, 'rev-parse', '--path-format=absolute',
                        '--git-common-dir').stdout.strip()).parent
ROOT = pathlib.Path(os.environ.get('LANE_ROOT') or MAIN.with_name(f'{MAIN.name}-work'))
WT_DIR = ROOT / 'sessions' / '.worktrees'
INT = WT_DIR / f'{MAIN.name}-int'
LOGS = pathlib.Path(os.environ.get('LANE_LOGS') or ROOT / 'work' / 'landings')
BUILD_LOCK = ROOT / f'.{MAIN.name}-build.lock'
BUILD_LOCK_WAIT = '3000'
STEP_TIMEOUT = int(os.environ.get('LANE_STEP_TIMEOUT', '5400'))
INSTALLS = ('.game', '.dotnet', '.compat')
MTIME_SLACK = 0.1  # seconds; mtimes come from a coarser clock than time.time()


def head_of(cwd, ref='HEAD'):
    p = git(cwd, 'rev-parse', '--verify', '-q', ref)
    return p.stdout.strip() if p.returncode == 0 else None


def slug(branch):
    return branch.replace('/', '-')


def lane_path(branch):
    return WT_DIR / f'{MAIN.name}-{slug(branch)}'


def game_dir(tree):
    """The server install the test hosts of `tree` load: LANE_GAME, default 1.22-server, in its .game."""
    return pathlib.Path(tree) / '.game' / (os.environ.get('LANE_GAME') or '1.22-server')


def link_installs(tree):
    """Links .game, .dotnet and .compat into the worktree `tree`, from ROOT when it has them, else from where MAIN's
    lead; one that `tree` has or that neither has is left out."""
    for name in INSTALLS:
        source = ROOT / name if (ROOT / name).exists() else (MAIN / name).resolve()
        if source.exists() and not (tree / name).exists():
            (tree / name).symlink_to(source)


def drop_worktree(path):
    if path.exists():
        git(MAIN, 'worktree', 'remove', '--force', str(path))
        shutil.rmtree(path, ignore_errors=True)
    git(MAIN, 'worktree', 'prune')


def add_worktree(path, *args):
    """Makes the worktree `path` with its installs linked, one already there removed first; `args` follow the path of
    `git worktree add`'s options. Returns git's error, '' when made."""
    drop_worktree(path)
    p = git(MAIN, 'worktree', 'add', '-q', *args[:-1], str(path), args[-1])
    if p.returncode != 0:
        return p.stderr.strip() or 'git worktree add failed'
    link_installs(path)
    return ''


def step_env(build_lock=False, **extra):
    """The environment of an exmod step: the caller's without its build lock, run id, trigger and heavy switch, then the
    build lock when asked for, then `extra`."""
    env = {k: v for k, v in os.environ.items() if k not in (
        'EXMOD_BUILD_LOCK', 'EXMOD_BUILD_LOCK_WAIT', 'EXMOD_BUILD_LOCK_HELD', 'EXMOD_HEAVY', 'EXMOD_RUN_ID', 'EXMOD_RUN_TRIGGER')}
    if build_lock:
        env.update(EXMOD_BUILD_LOCK=str(BUILD_LOCK), EXMOD_BUILD_LOCK_WAIT=BUILD_LOCK_WAIT)
    return {**env, **extra}


def moved_recordings(tree, since):
    """The moved recordings under `tree` written at or after `since` (epoch seconds): a list of (path, line), sorted by
    path, one per `**/Recordings/*/*.moved.txt`, line being the file's text without its LF. A file that cannot be read
    gives an OSError in place of the line."""
    out = []
    for path in sorted(pathlib.Path(tree).glob('**/Recordings/*/*.moved.txt')):
        try:
            if path.stat().st_mtime < since - MTIME_SLACK:
                continue
            out.append((path, path.read_text().rstrip('\n')))
        except OSError as e:
            out.append((path, e))
    return out


def moved_lines(moved):
    """`Moved recordings: N` and a `  <line>  <path>` per (path, line) of `moved`, sorted by path; empty when there are
    none. A recording that cannot be read is named instead of counted."""
    lines, count = [], 0
    for path, line in sorted(moved, key=lambda v: str(v[0])):
        if isinstance(line, OSError):
            lines.append(f'Moved recordings: unreadable {path}: {line}')
        else:
            lines.append(f'  {line}  {path}')
            count += 1
    return ([f'Moved recordings: {count}'] if count else []) + lines


class Runner:
    """Runs scripts/exmod.sh steps in worktrees, logging each to a file under logdir."""

    def __init__(self, tag):
        stamp = datetime.datetime.now().strftime('%Y%m%d-%H%M%S')
        self.logdir = LOGS / f'{stamp}-{tag}'
        self.logdir.mkdir(parents=True, exist_ok=True)
        self.count = 0
        self.last = None
        self.moved = {}

    def step(self, name, cwd, args, build_lock=False, **extra):
        """Runs scripts/exmod.sh <args> in cwd. Returns (exit, output); a step past STEP_TIMEOUT has its process group killed and exits 124.

        A test step runs with EXMOD_RUN_ID <logdir name>-<NN>-<name>; self.last holds the record (id, cwd, UTC start and end, log)
        of the latest step."""
        self.count += 1
        log = self.logdir / f'{self.count:02d}-{name}.log'
        env = step_env(build_lock, **extra)
        run_id = f'{self.logdir.name}-{self.count:02d}-{name}'
        if args[0] == 'test':
            env['EXMOD_RUN_ID'] = run_id
        since = time.time()
        print(f'step {name}: scripts/exmod.sh {" ".join(args)}', flush=True)
        start = datetime.datetime.now(datetime.timezone.utc)
        proc = subprocess.Popen([str(pathlib.Path(cwd) / 'scripts' / 'exmod.sh'), *args], cwd=cwd, stdout=subprocess.PIPE,
                                stderr=subprocess.STDOUT, text=True, env=env, start_new_session=True)
        try:
            out, _ = proc.communicate(timeout=STEP_TIMEOUT)
            code = proc.returncode
        except subprocess.TimeoutExpired:
            os.killpg(proc.pid, signal.SIGKILL)
            out, _ = proc.communicate()
            code, out = 124, f'{out or ""}\nstep timeout\n'
        log.write_text(out)
        self.last = {'id': run_id, 'cwd': str(cwd), 'start': start, 'end': datetime.datetime.now(datetime.timezone.utc), 'log': log}
        print(f'step {name}: exit {code}, log {log}', flush=True)
        if args[0] in ('test', 'check'):
            for path, line in moved_recordings(cwd, since):
                self.moved.setdefault(path, line)
        return code, out
