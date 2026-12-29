import fcntl
import json
import os
import shutil
import signal
import subprocess
import sys
import time
from pathlib import Path

import pytest

import vsshape
from vsshape import gate
from vsshape.gate import cli

PY = sys.executable


def run(capsys, *args, expect=None):
    code = cli(list(args))
    out = capsys.readouterr().out
    if expect is not None:
        assert code == expect
    return code, out


def append_cmd(target):
    return [PY, "-c", f"open({str(target)!r}, 'a').write('x')"]


@pytest.fixture
def work(tmp_path, monkeypatch):
    monkeypatch.chdir(tmp_path)
    monkeypatch.delenv("GATE_FRESH", raising=False)
    monkeypatch.setattr(gate, "SLOT_DIR", tmp_path / "slots")
    monkeypatch.setenv(gate.SLOT_WAITS_ENV, str(tmp_path / "slot-waits.tsv"))
    return tmp_path


def test_miss_runs_and_records(work, capsys):
    """Fails if the cache file is not written after a pass."""
    code, out = run(capsys, "g1", "--", PY, "-c", "print('a'); print('reading 7')")
    assert (code, out) == (0, "ok g1 reading 7\n")
    stored = json.loads((work / "raw" / ".gatecache" / "g1.json").read_text())
    assert stored["summary"] == "reading 7" and len(stored["key"]) == 64
    assert (work / "raw" / ".gatecache" / "g1.log").read_text() == "a\nreading 7\n"


def test_hit_skips_the_command(work, capsys):
    """Fails if the stored key is not compared (the command runs again on a hit)."""
    marker = work / "marker"
    cmd = append_cmd(marker)
    run(capsys, "g", "--", *cmd, expect=0)
    code, out = run(capsys, "g", "--", *cmd)
    assert code == 0 and out == "ok g (cached) \n"
    assert marker.read_text() == "x"


def test_summary_is_cut_and_cached_reading_is_printed(work, capsys):
    """Fails if the summary is not cut to 160 characters or not echoed from the cache."""
    cmd = [PY, "-c", "print('y' * 300)"]
    _, out = run(capsys, "g", "--", *cmd)
    assert out == "ok g " + "y" * 160 + "\n"
    _, out = run(capsys, "g", "--", *cmd)
    assert out == "ok g (cached) " + "y" * 160 + "\n"


def test_changed_in_file_runs_again(work, capsys):
    """Fails if --in file bytes are left out of the key."""
    marker, f = work / "marker", work / "in.txt"
    f.write_text("one")
    args = ("g", "--in", str(f), "--", *append_cmd(marker))
    run(capsys, *args, expect=0)
    f.write_text("two")
    run(capsys, *args, expect=0)
    assert marker.read_text() == "xx"


def test_changed_file_named_in_cmd_runs_again(work, capsys):
    """Fails if the bytes of CMD arguments naming existing files are left out of the key."""
    marker, script = work / "marker", work / "s.py"
    script.write_text(f"open({str(marker)!r}, 'a').write('x')")
    args = ("g", "--", PY, "s.py")
    run(capsys, *args, expect=0)
    script.write_text(script.read_text() + "\n# edit")
    run(capsys, *args, expect=0)
    assert marker.read_text() == "xx"


def test_changed_key_runs_again(work, capsys):
    """Fails if --key texts are left out of the key."""
    marker = work / "marker"
    cmd = append_cmd(marker)
    run(capsys, "g", "--key", "a", "--", *cmd, expect=0)
    run(capsys, "g", "--key", "b", "--", *cmd, expect=0)
    assert marker.read_text() == "xx"


def test_changed_command_runs_again(work, capsys):
    """Fails if the CMD argv is left out of the key."""
    marker = work / "marker"
    run(capsys, "g", "--", *append_cmd(marker), "one", expect=0)
    run(capsys, "g", "--", *append_cmd(marker), "two", expect=0)
    assert marker.read_text() == "xx"


@pytest.fixture
def pkg(work, monkeypatch):
    """A copy of the vsshape package under work/copy that the gate and its commands both use."""
    dest = work / "copy" / "vsshape"
    shutil.copytree(gate.PKG_DIR, dest, ignore=shutil.ignore_patterns("__pycache__"))
    monkeypatch.setattr(gate, "PKG_DIR", dest.resolve())
    monkeypatch.setenv("PYTHONPATH", str(dest.parent))
    return dest


def import_cmd(marker, *modules, nested=False):
    """A gate command that appends to `marker` and imports the vsshape modules, in a subprocess when `nested` (the
    top process then imports only the bare package)."""
    body = f"open({str(marker)!r}, 'a').write('x'); " + "; ".join(f"import vsshape.{m}" for m in modules)
    if nested:
        body = f"import vsshape, subprocess, sys; subprocess.run([sys.executable, '-c', {body!r}], check=True)"
    return [PY, "-c", body]


def test_unrelated_module_change_still_hits(work, pkg, capsys):
    """Fails if the whole package is folded into the key (package_fingerprint back in gate_key)."""
    marker = work / "marker"
    cmd = import_cmd(marker, "json5")
    run(capsys, "g", "--", *cmd, expect=0)
    (pkg / "geom.py").write_text((pkg / "geom.py").read_text() + "\n# edit\n")
    code, out = run(capsys, "g", "--", *cmd)
    assert code == 0 and out.startswith("ok g (cached)")
    assert marker.read_text() == "x"


def test_imported_module_change_runs_again(work, pkg, capsys):
    """Fails if the stored module hashes are not compared on a hit."""
    marker = work / "marker"
    cmd = import_cmd(marker, "json5")
    run(capsys, "g", "--", *cmd, expect=0)
    (pkg / "json5.py").write_text((pkg / "json5.py").read_text() + "\n# edit\n")
    run(capsys, "g", "--", *cmd, expect=0)
    assert marker.read_text() == "xx"


def test_module_loaded_by_a_nested_process_counts(work, pkg, capsys):
    """Fails if the deps variable is not inherited by nested processes (or only the top process's file is read)."""
    marker = work / "marker"
    cmd = import_cmd(marker, "json5", nested=True)
    run(capsys, "g", "--", *cmd, expect=0)
    stored = json.loads((work / "raw" / ".gatecache" / "g.json").read_text())
    assert "json5.py" in stored["modules"]
    (pkg / "json5.py").write_text((pkg / "json5.py").read_text() + "\n# edit\n")
    run(capsys, "g", "--", *cmd, expect=0)
    assert marker.read_text() == "xx"


def test_old_format_entry_is_a_miss(work, pkg, capsys):
    """Fails if an entry without a module list is accepted or crashes the hit check."""
    marker = work / "marker"
    cmd = append_cmd(marker)
    run(capsys, "g", "--", *cmd, expect=0)
    cache = work / "raw" / ".gatecache" / "g.json"
    stored = json.loads(cache.read_text())
    del stored["modules"]
    cache.write_text(json.dumps(stored))
    code, out = run(capsys, "g", "--", *cmd)
    assert code == 0 and out == "ok g \n"
    assert marker.read_text() == "xx"
    assert "modules" in json.loads(cache.read_text())


def test_deleted_module_is_a_miss(work, pkg, capsys):
    """Fails if a stored module that no longer exists is skipped instead of counting as a change."""
    marker = work / "marker"
    cmd = import_cmd(marker, "json5")
    run(capsys, "g", "--", *cmd, expect=0)
    (pkg / "json5.py").unlink()
    run(capsys, "g", "--", *cmd)
    assert marker.read_text() == "xx"


def test_command_without_vsshape_hits_until_core_files_change(work, pkg, capsys):
    """Fails if a command that never imports vsshape stores no module list or ignores __init__.py and gate.py."""
    marker = work / "marker"
    cmd = append_cmd(marker)
    run(capsys, "g", "--", *cmd, expect=0)
    stored = json.loads((work / "raw" / ".gatecache" / "g.json").read_text())
    assert sorted(stored["modules"]) == ["__init__.py", "gate.py"]
    (pkg / "geom.py").write_text((pkg / "geom.py").read_text() + "\n# edit\n")
    assert run(capsys, "g", "--", *cmd)[1].startswith("ok g (cached)")
    (pkg / "gate.py").write_text((pkg / "gate.py").read_text() + "\n# edit\n")
    run(capsys, "g", "--", *cmd, expect=0)
    assert marker.read_text() == "xx"


def test_expect_fail_records_a_failing_run(work, capsys):
    """Fails if --expect-fail does not invert the verdict."""
    code, out = run(capsys, "m", "--expect-fail", "--", PY, "-c", "print('red'); raise SystemExit(3)")
    assert (code, out) == (0, "ok m red\n")
    assert (work / "raw" / ".gatecache" / "m.json").is_file()


def test_expect_fail_reports_a_passing_mutant(work, capsys):
    """Fails if a mutant that exits 0 is not reported FAIL with exit 1 and its cache removed."""
    run(capsys, "m", "--expect-fail", "--", PY, "-c", "raise SystemExit(1)", expect=0)
    code, out = run(capsys, "m", "--expect-fail", "--", PY, "-c", "print('green')")
    assert code == 1
    assert out == "FAIL m (mutant passed)\n  green\n"
    assert not (work / "raw" / ".gatecache" / "m.json").exists()


def test_gate_fresh_ignores_the_cache(work, capsys, monkeypatch):
    """Fails if GATE_FRESH=1 is not honoured."""
    marker = work / "marker"
    cmd = append_cmd(marker)
    run(capsys, "g", "--", *cmd, expect=0)
    monkeypatch.setenv("GATE_FRESH", "1")
    run(capsys, "g", "--", *cmd, expect=0)
    assert marker.read_text() == "xx"


def test_failing_gate_prints_tail_and_exit_code(work, capsys):
    """Fails if the exit code is not returned, the tail is not the last 15 lines, or the cache survives."""
    ok = [PY, "-c", "print('fine')"]
    run(capsys, "g", "--dir", "c", "--", *ok, expect=0)
    code = [PY, "-c", "[print(i) for i in range(20)]; raise SystemExit(4)"]
    rc, out = run(capsys, "g", "--dir", "c", "--", *code)
    assert rc == 4
    assert out == "FAIL g exit 4\n" + "".join(f"  {i}\n" for i in range(5, 20))
    assert not (work / "c" / "g.json").exists()


def test_name_is_made_file_safe(work, capsys):
    """Fails if `/` and spaces in NAME are not turned to `_` in the cache file name."""
    run(capsys, "a/b c", "--", PY, "-c", "print(1)", expect=0)
    assert (work / "raw" / ".gatecache" / "a_b_c.json").is_file()


def test_missing_in_file_exits_2(work, capsys):
    """Fails if a missing --in file does not exit 2 naming the file."""
    code = cli(["g", "--in", "nope.txt", "--", PY, "-c", "pass"])
    assert code == 2
    assert "nope.txt" in capsys.readouterr().err


def test_traceback_under_expect_fail_is_vacuous(work, capsys):
    """Fails if a traceback in the output of an --expect-fail command still counts as a caught mutant."""
    cmd = [PY, "-c", "print('before'); raise NameError('boom')"]
    code, out = run(capsys, "--expect-fail", "m", "--", *cmd)
    assert code == 1
    assert out.startswith("FAIL m vacuous\n") and "  NameError: boom\n" in out
    assert not (work / "raw" / ".gatecache" / "m.json").exists()


def test_exit_127_under_expect_fail_is_vacuous(work, capsys):
    """Fails if exit 127 (or 126) under --expect-fail still counts as a caught mutant."""
    code, out = run(capsys, "--expect-fail", "m", "--", "bash", "-c", "exit 127")
    assert code == 1 and out == "FAIL m vacuous\n"
    code, out = run(capsys, "--expect-fail", "m2", "--", "bash", "-c", "exit 126")
    assert code == 1 and out == "FAIL m2 vacuous\n"
    code, out = run(capsys, "--expect-fail", "m3", "--", "no-such-command-anywhere")
    assert code == 1 and out.startswith("FAIL m3 vacuous\n")


def test_plain_exit_1_under_expect_fail_stays_red(work, capsys):
    """Fails if a plain nonzero exit without a traceback stops counting as a caught mutant."""
    code, out = run(capsys, "--expect-fail", "m", "--", PY, "-c", "print('red'); raise SystemExit(1)")
    assert (code, out) == (0, "ok m red\n")
    assert (work / "raw" / ".gatecache" / "m.json").is_file()


def test_long_cmd_word_is_not_a_file(work, capsys):
    """Fails if a CMD word longer than the OS name limit crashes gate_key with OSError."""
    code, out = run(capsys, "g", "--", PY, "-c", "print('x' * 5000)", "y" * 5000)
    assert code == 0 and out.startswith("ok g ")


def test_gate_path_does_not_import_numpy(tmp_path):
    """Fails if `vsshape gate` imports the whole package (numpy) before dispatching."""
    import os
    import subprocess

    import vsshape

    root = str(Path(vsshape.__file__).resolve().parent.parent)
    code = ("import sys; from vsshape.cli import main; "
            f"rc = main(['gate', 't', '--dir', {str(tmp_path)!r}, '--', 'true']); "
            "print(rc, 'numpy' in sys.modules, 'vsshape.shape' in sys.modules)")
    out = subprocess.run([PY, "-c", code], capture_output=True, text=True, cwd=tmp_path, check=True,
                         env={**os.environ, "PYTHONPATH": root, gate.SLOT_WAITS_ENV: str(tmp_path / "waits.tsv")}).stdout
    assert out.splitlines()[-1] == "0 False False"


def gate_proc(work, name, *cmd, slots=2, **kw):
    """`vsshape gate` as a child process whose slot files live under work/home."""
    root = str(Path(vsshape.__file__).resolve().parent.parent)
    env = {**os.environ, "PYTHONPATH": root, "HOME": str(work / "home"), "GATE_SLOTS": str(slots)}
    env.pop("GATE_FRESH", None)
    return subprocess.Popen([PY, "-c", "import sys; from vsshape.cli import main; sys.exit(main(sys.argv[1:]))", "gate", "--dir", str(work / "cache"), name, "--", *cmd],
                            cwd=work, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, **kw)


def test_slots_cap_concurrent_runs(work):
    """Fails if a run takes no slot: with GATE_SLOTS=2, five gates started at once overlap more than two at a time."""
    body = ("import time; open({log!r}, 'a').write('s %f\\n' % time.time()); time.sleep(0.6); "
            "open({log!r}, 'a').write('e %f\\n' % time.time())")
    log = work / "times"
    procs = [gate_proc(work, f"g{i}", PY, "-c", body.format(log=str(log))) for i in range(5)]
    for p in procs:
        out, _ = p.communicate(timeout=60)
        assert p.returncode == 0, out
    events = sorted((float(t), 1 if k == "s" else -1) for k, t in (ln.split() for ln in log.read_text().splitlines()))
    live = peak = 0
    for _, step in events:
        live += step
        peak = max(peak, live)
    assert peak == 2


def test_cached_gate_takes_no_slot(work):
    """Fails if a cache hit takes a slot: it must answer while every slot is held."""
    p = gate_proc(work, "g", PY, "-c", "print('seven')", slots=1)
    assert p.communicate(timeout=60)[0] == "ok g seven\n"
    slots = work / "home" / ".cache" / "vsshape" / "gate-slots"
    fd = os.open(slots / "0", os.O_RDWR)
    fcntl.flock(fd, fcntl.LOCK_EX)
    try:
        p = gate_proc(work, "g", PY, "-c", "print('seven')", slots=1)
        assert p.communicate(timeout=20)[0] == "ok g (cached) seven\n"
    finally:
        os.close(fd)


def test_slot_is_released_when_the_command_ends(work, capsys):
    """Fails if the slot is never released: with one slot, a second gate of the same process waits forever."""
    os.environ["GATE_SLOTS"] = "1"
    signal.signal(signal.SIGALRM, lambda *_: (_ for _ in ()).throw(TimeoutError("second gate waited on a slot")))
    signal.alarm(20)
    try:
        run(capsys, "a", "--", PY, "-c", "pass", expect=0)
        run(capsys, "b", "--", PY, "-c", "pass", expect=0)
    finally:
        signal.alarm(0)
        del os.environ["GATE_SLOTS"]


def test_slot_wait_is_recorded(work, capsys):
    """Fails if the recorded wait is not the time spent waiting for the slot (for example recording 0)."""
    held = 1.0
    holder = subprocess.Popen(
        [PY, "-c", "import fcntl, os, sys, time; os.makedirs(sys.argv[1], exist_ok=True); "
         "fd = os.open(sys.argv[1] + '/0', os.O_RDWR | os.O_CREAT); fcntl.flock(fd, fcntl.LOCK_EX); "
         "print('held', flush=True); time.sleep(float(sys.argv[2]))", str(work / "slots"), str(held)],
        stdout=subprocess.PIPE, text=True)
    assert holder.stdout.readline() == "held\n"
    os.environ["GATE_SLOTS"] = "1"
    try:
        run(capsys, "waiter", "--", PY, "-c", "pass", expect=0)
    finally:
        del os.environ["GATE_SLOTS"]
        holder.wait(timeout=20)
    rows = [ln.split("\t") for ln in (work / "slot-waits.tsv").read_text().splitlines()]
    assert len(rows) == 1
    epoch, waited, count, index, name, cwd = rows[0]
    assert float(waited) >= held * 0.9
    assert (count, index, name, cwd) == ("1", "0", "waiter", str(work))


def test_killed_gate_frees_its_slot(work):
    """Fails if a killed gate's slot stays held (the lock handed on to its command, which outlives it)."""
    a = gate_proc(work, "a", PY, "-c", "import time; time.sleep(30)", slots=1)
    slots = work / "home" / ".cache" / "vsshape" / "gate-slots"
    deadline = time.time() + 20
    while time.time() < deadline:
        try:
            fd = os.open(slots / "0", os.O_RDWR)
        except FileNotFoundError:
            time.sleep(0.05)
            continue
        try:
            fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError:
            break
        finally:
            os.close(fd)
        time.sleep(0.05)
    else:
        a.kill()
        raise AssertionError("gate a never took the slot")
    a.kill()
    a.wait()
    b = gate_proc(work, "b", PY, "-c", "print('after')", slots=1)
    assert b.communicate(timeout=20)[0] == "ok b after\n"
