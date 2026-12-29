"""Cached, quiet gate runner: vsshape gate [--expect-fail] [--in FILE]... [--key TEXT]... [--dir DIR] NAME -- CMD [ARG...].

Runs CMD (argv, no shell; pass `bash -c '...'` for one) as the gate NAME and prints one line. A gate or mutant whose
inputs are byte-identical to its last passing run is not run again. The key is the sha256 of NAME, the CMD argv, each
--key text, the bytes of each --in file and the bytes of every CMD argument naming an existing regular file (relative
to the current directory; a word too long to be a file name is not one). A passing run also records the vsshape modules
its command loaded (every process under CMD that imports vsshape reports its own, nested ones included) plus
vsshape/__init__.py and gate.py, each with its sha256; a cached result is used only while every recorded module is
unchanged and present, so a change to a check invalidates just the gates that load it. An entry without a module list
(an older format) is a miss.
"""
from __future__ import annotations

import argparse
import fcntl
import hashlib
import json
import os
import subprocess
import sys
import tempfile
import time
from pathlib import Path

SUMMARY_WIDTH = 160
TAIL_LINES = 15
CRASH_MARK = "Traceback (most recent call last)"
PKG_DIR = Path(__file__).resolve().parent
DEPS_ENV = "VSSHAPE_GATE_DEPS"
ALWAYS_DEPS = ("__init__.py", "gate.py")
DEFAULT_DIR = Path("raw") / ".gatecache"
SLOT_DIR = Path.home() / ".cache" / "vsshape" / "gate-slots"
SLOT_WAITS_ENV = "VSSHAPE_SLOT_WAITS"
SLOT_WAITS = Path.home() / ".cache" / "vsshape" / "slot-waits.tsv"


def file_sha(path: Path) -> str | None:
    """sha256 of the file's bytes, None when it cannot be read."""
    try:
        return hashlib.sha256(path.read_bytes()).hexdigest()
    except OSError:
        return None


def modules_current(stored: object) -> bool:
    """True when `stored` is a {path relative to PKG_DIR: sha256} map and every file still has that sha256;
    anything else (an older entry, a deleted module) is False."""
    if not isinstance(stored, dict):
        return False
    return all(file_sha(PKG_DIR / rel) == sha for rel, sha in stored.items())


def collect_modules(deps_dir: Path) -> dict[str, str]:
    """{path relative to PKG_DIR: sha256} for the union of the module paths every process wrote into `deps_dir`,
    plus ALWAYS_DEPS. A recorded file outside PKG_DIR or unreadable is left out."""
    rels = set(ALWAYS_DEPS)
    for f in deps_dir.iterdir():
        for line in f.read_text().splitlines():
            try:
                rels.add(Path(line).relative_to(PKG_DIR).as_posix())
            except ValueError:
                continue
    out = {}
    for rel in sorted(rels):
        sha = file_sha(PKG_DIR / rel)
        if sha is not None:
            out[rel] = sha
    return out


def is_file_word(word: str) -> bool:
    """True when `word` names an existing regular file; a word the OS cannot take as a path is not one."""
    try:
        return Path(word).is_file()
    except (OSError, ValueError):
        return False


def gate_key(name: str, cmd: list[str], keys: list[str], infiles: list[str]) -> str:
    """The cache key of a gate; every input listed in the module docstring, each part NUL-separated."""
    h = hashlib.sha256()
    parts = [name.encode(), "\0".join(cmd).encode(), *(k.encode() for k in keys)]
    parts += [Path(f).read_bytes() for f in infiles]
    parts += [Path(c).read_bytes() for c in cmd if is_file_word(c)]
    for part in parts:
        h.update(part)
        h.update(b"\0")
    return h.hexdigest()


def record_slot_wait(waited: float, count: int, index: int, name: str) -> None:
    """Append `epoch, wait seconds, slot count, slot index, NAME, cwd` as one tab-separated line to the file named by
    the environment variable VSSHAPE_SLOT_WAITS (default ~/.cache/vsshape/slot-waits.tsv), in one write on an O_APPEND
    descriptor. A file that cannot be written is ignored."""
    path = Path(os.environ.get(SLOT_WAITS_ENV) or SLOT_WAITS)
    line = f"{time.time():.0f}\t{waited:.3f}\t{count}\t{index}\t{name}\t{os.getcwd()}\n"
    try:
        path.parent.mkdir(parents=True, exist_ok=True)
        fd = os.open(path, os.O_WRONLY | os.O_APPEND | os.O_CREAT, 0o644)
        try:
            os.write(fd, line.encode())
        finally:
            os.close(fd)
    except OSError:
        pass


def take_slot(name: str = "") -> int:
    """Take one of GATE_SLOTS (default os.cpu_count()) machine-wide run slots; returns the open file descriptor
    holding its exclusive flock. Tries every slot without waiting, then waits on one. The lock lives as long as the
    descriptor (closing it, or the process ending, frees the slot). Once the slot is held, the seconds waited are
    recorded for gate `name` (see record_slot_wait)."""
    start = time.monotonic()
    count = max(1, int(os.environ.get("GATE_SLOTS") or os.cpu_count() or 1))
    SLOT_DIR.mkdir(parents=True, exist_ok=True)
    fds = [os.open(SLOT_DIR / str(i), os.O_RDWR | os.O_CREAT, 0o644) for i in range(count)]
    held = None
    for i, fd in enumerate(fds):
        try:
            fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError:
            continue
        held = i
        break
    if held is None:
        held = os.getpid() % count
        fcntl.flock(fds[held], fcntl.LOCK_EX)
    for i, other in enumerate(fds):
        if i != held:
            os.close(other)
    record_slot_wait(time.monotonic() - start, count, held, name)
    return fds[held]


def cli(argv: list[str]) -> int:
    """Run or skip one gate.

    Arguments: `[--expect-fail] [--in FILE]... [--key TEXT]... [--dir DIR] NAME -- CMD [ARG...]`. `--expect-fail`
    marks a mutant: it passes when CMD exits nonzero. `--in` adds a file's bytes to the key, `--key` adds a text,
    `--dir` is the cache directory (default raw/.gatecache under the current directory, created if missing). The
    environment variable GATE_FRESH=1 ignores the cache.

    A run (a cache miss) holds one of GATE_SLOTS slots (environment variable, default os.cpu_count()), an exclusive
    flock on one of the files ~/.cache/vsshape/gate-slots/0..N-1, from before CMD starts until it ends, so every
    gate on the machine shares N concurrent runs; a cached gate takes none. A killed gate frees its slot.

    Returns 0 when the gate passes (run, or cached), CMD's exit code when a gate fails, 1 when an --expect-fail
    command exits 0 or is vacuous, 2 for a usage error or a missing --in file. Under --expect-fail a CMD whose
    output holds "Traceback (most recent call last)", or which exits 126 or 127, crashed rather than caught the
    mutation: it prints `FAIL NAME vacuous` with the last 15 output lines, returns 1 and caches nothing.

    Writes DIR/NAME.log (CMD's stdout and stderr together, overwritten; NAME with `/` and spaces turned to `_`) and,
    on a pass, DIR/NAME.json holding {"key", "summary", "modules"} ("modules" maps each loaded vsshape module path,
    relative to the package directory, to its sha256; CMD's environment carries VSSHAPE_GATE_DEPS, a directory
    where each process importing vsshape writes the modules it loaded); a failure deletes that json. Prints `ok NAME SUMMARY`,
    `ok NAME (cached) SUMMARY`, or `FAIL NAME ...` followed by the last 15 output lines indented two spaces.
    SUMMARY is the last non-empty output line cut to 160 characters.
    """
    ap = argparse.ArgumentParser(
        prog="vsshape gate",
        usage="vsshape gate [--expect-fail] [--in FILE]... [--key TEXT]... [--dir DIR] NAME -- CMD [ARG...]",
    )
    ap.add_argument("--expect-fail", action="store_true", help="a mutant: passes when CMD exits nonzero")
    ap.add_argument("--in", dest="infiles", action="append", default=[], metavar="FILE",
                    help="file whose bytes join the key (repeatable; must exist)")
    ap.add_argument("--key", dest="keys", action="append", default=[], metavar="TEXT",
                    help="text that joins the key (repeatable)")
    ap.add_argument("--dir", default=str(DEFAULT_DIR), help="cache directory (default raw/.gatecache)")
    ap.add_argument("name", metavar="NAME", help="gate name; names its cache and log files")
    head, sep, cmd = (argv[:argv.index("--")], True, argv[argv.index("--") + 1:]) if "--" in argv else (argv, False, [])
    a = ap.parse_args(head)
    if not sep or not cmd:
        ap.error("CMD is required after --")
    for f in a.infiles:
        if not Path(f).is_file():
            print(f"vsshape gate: --in file not found: {f}", file=sys.stderr)
            return 2

    name = a.name
    stem = name.replace("/", "_").replace(" ", "_")
    cache_dir = Path(a.dir)
    cache_dir.mkdir(parents=True, exist_ok=True)
    cache_file = cache_dir / f"{stem}.json"
    log_file = cache_dir / f"{stem}.log"
    key = gate_key(name, cmd, a.keys, a.infiles)

    if os.environ.get("GATE_FRESH") != "1" and cache_file.is_file():
        try:
            stored = json.loads(cache_file.read_text())
        except ValueError:
            stored = {}
        if stored.get("key") == key and modules_current(stored.get("modules")):
            print(f"ok {name} (cached) {stored.get('summary', '')}")
            return 0

    slot = take_slot(name)
    with tempfile.TemporaryDirectory(prefix="vsshape-deps-") as deps:
        try:
            try:
                proc = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                      env={**os.environ, DEPS_ENV: deps})
                code, output = proc.returncode, proc.stdout
            except OSError as e:
                code, output = 127, f"{e}\n".encode()
        finally:
            os.close(slot)
        modules = collect_modules(Path(deps))
    log_file.write_bytes(output)
    lines = output.decode(errors="replace").splitlines()
    summary = next((ln for ln in reversed(lines) if ln.strip()), "")[:SUMMARY_WIDTH]

    vacuous = a.expect_fail and (code in (126, 127) or CRASH_MARK in output.decode(errors="replace"))
    passed = not vacuous and (code != 0 if a.expect_fail else code == 0)
    if passed:
        cache_file.write_text(json.dumps({"key": key, "summary": summary, "modules": modules}))
        print(f"ok {name} {summary}")
        return 0
    cache_file.unlink(missing_ok=True)
    if vacuous:
        print(f"FAIL {name} vacuous")
        code = 1
    elif a.expect_fail:
        print(f"FAIL {name} (mutant passed)")
        code = 1
    else:
        print(f"FAIL {name} exit {code}")
    for ln in lines[-TAIL_LINES:]:
        print(f"  {ln}")
    return code
