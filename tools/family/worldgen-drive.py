#!/usr/bin/env python3
"""Boots a dedicated server on a fresh standard world of one seed, runs exlib's worldgen probe over
a square from spawn or a given column, optionally the pick readings at the bodies found, and writes the analysis.

  worldgen-drive.py --repo DIR --mods DIR[,DIR...] --seed N --out DIR [--label NAME]
      [--columns 125] [--tile 8] [--port 42500] [--readings] [--keep DIR] [--at CX CZ]
      [--codes PATTERN...]

--repo is the tree, the folder holding scripts/exmod.sh; --mods lists the mod folders
the server loads (exlib, ExpandedLib.DevTools and, for the run under test, iiex). The probe files, the
server log and the analysis land in OUT/LABEL. --keep copies the world's data path to DIR after an
autosave. --at starts the square at chunk column CX, CZ instead of spawn; --codes replaces the
probe's pattern list, each pattern as the probe command takes it. CPU seconds are the server process's user and system time between the command and its
done line.
"""

import argparse
import importlib.util
import json
import os
import shutil
import signal
import subprocess
import sys
import threading
import time

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("worldgen_probe", os.path.join(HERE, "worldgen-probe.py"))
wp = importlib.util.module_from_spec(spec)
spec.loader.exec_module(wp)

CODES = [
    "+iiex:seamore-ironstone",
    "+iiex:seamore-massivehematite",
    "+" + wp.LOOSE,
    "+" + wp.LIMONITE,
    "+" + wp.VANILLA_ORE,
    "game:rock-*",
    "@terrain",
]


BATCH = 8


def server_pids(data_path):
    pids = []
    for entry in os.listdir("/proc"):
        if not entry.isdigit():
            continue
        try:
            with open(f"/proc/{entry}/cmdline", "rb") as f:
                cmd = f.read()
        except OSError:
            continue
        if b"VintagestoryServer.dll" in cmd and data_path.encode() in cmd:
            pids.append(int(entry))
    return pids


def cpu_seconds(pid):
    with open(f"/proc/{pid}/stat") as f:
        fields = f.read().rsplit(")", 1)[1].split()
    return (int(fields[11]) + int(fields[12])) / os.sysconf("SC_CLK_TCK")


class Server:
    def __init__(self, repo, mods, data, seed, port, log):
        env = dict(os.environ)
        self.data = data
        self.lines = []
        self.log = open(log, "w")
        self.proc = subprocess.Popen(
            [
                os.path.join(repo, "scripts", "exmod.sh"),
                "server",
                "-NoBuild",
                "-DataPath", data,
                "-Seed", str(seed),
                "-WorldType", "standard",
                "-Port", str(port),
                "-Mods", mods,
            ],
            cwd=repo,
            env=env,
            stdin=subprocess.PIPE,
            stdout=subprocess.PIPE,
            stderr=subprocess.STDOUT,
            text=True,
            start_new_session=True,
        )
        threading.Thread(target=self._read, daemon=True).start()

    def _read(self):
        for line in self.proc.stdout:
            self.lines.append(line)
            self.log.write(line)
            self.log.flush()

    def wait_for(self, text, timeout):
        end = time.time() + timeout
        seen = 0
        while time.time() < end:
            while seen < len(self.lines):
                line = self.lines[seen]
                seen += 1
                if text in line:
                    return line
            if self.proc.poll() is not None:
                break
            time.sleep(0.5)
        raise RuntimeError(f"no '{text}' in the server log")

    def wait_progress(self, text, progress, stall, start=0):
        """Waits for a line holding text while lines holding progress keep arriving: gives up
        once stall seconds pass with no new progress line. Reads from line index start on."""
        last = time.time()
        seen = start
        while time.time() - last < stall:
            while seen < len(self.lines):
                line = self.lines[seen]
                seen += 1
                if text in line:
                    return line
                if progress in line:
                    last = time.time()
            if self.proc.poll() is not None:
                break
            time.sleep(0.5)
        raise RuntimeError(f"no '{text}' or '{progress}' in the server log for {stall} s")

    def send(self, command):
        self.proc.stdin.write(command + "\n")
        self.proc.stdin.flush()

    def pid(self):
        pids = server_pids(self.data)
        if not pids:
            raise RuntimeError("the server process is not running")
        return pids[0]

    def shutdown(self, timeout):
        """Stops the server through its console and returns the seconds the seam pass logged on the way
        down, or None when the server never logs them (no seam pass loaded)."""
        self.send("/stop")
        try:
            line = self.wait_for("[seams] pass time", timeout)
        except RuntimeError:
            return None
        return float(line.split("[seams] pass time")[1].split("s over")[0])

    def stop(self):
        for pid in server_pids(self.data):
            os.kill(pid, signal.SIGTERM)
        try:
            self.proc.wait(timeout=60)
        except subprocess.TimeoutExpired:
            pass
        self.log.close()


def drive(args):
    label = args.label or f"seed-{args.seed}"
    out = os.path.join(args.out, label)
    os.makedirs(out, exist_ok=True)
    data = os.path.join(out, "data")
    for name in os.listdir(out):
        if name.startswith("probe-"):
            os.remove(os.path.join(out, name))
    if os.path.exists(data):
        shutil.rmtree(data)
    server = Server(args.repo, args.mods, data, args.seed, args.port, os.path.join(out, "server.log"))
    try:
        server.wait_for("Dedicated Server now running", 600)
        pid = server.pid()
        cpu0 = cpu_seconds(pid)
        server.send(
            f"/exmod probe run {args.at[0]} {args.at[1]} {args.columns} {args.columns} {args.tile} "
            + " ".join(args.codes or CODES)
        )
        done = server.wait_for("[probe] done:", 7200)
        cpu = cpu_seconds(pid) - cpu0
        probe = done.split("[probe] done:")[1].strip()
        stem = os.path.join(out, os.path.basename(probe)[: -len(".json")])
        for ext in (".json", ".blocks", ".terrain"):
            if os.path.exists(probe[: -len(".json")] + ext):
                shutil.copy(probe[: -len(".json")] + ext, stem + ext)
        with open(stem + ".json") as f:
            report = json.load(f)
        report["cpuSeconds"] = cpu
        with open(stem + ".json", "w") as f:
            json.dump(report, f, indent=1)
        readings = None
        if args.readings:
            blocks = wp.read_blocks(stem + ".blocks")
            terrain = wp.Terrain.read(stem + ".terrain")
            first = wp.analyze(report, blocks, terrain, wp.load_deposits(wp.DEPOSITS_DEFAULT))
            spots = [(b["x"], b["z"]) for b in first["bodies"]]
            if spots:
                merged = []
                for i in range(0, len(spots), BATCH):
                    mark = len(server.lines)
                    server.send(
                        "/exmod probe reading " + " ".join(f"{x} {z}" for x, z in spots[i : i + BATCH])
                    )
                    line = server.wait_progress("[probe] readings done:", "[probe] reading ", 900, mark)
                    with open(line.split("done:")[1].strip()) as f:
                        part = json.load(f)
                    merged += part["readings"]
                readings = os.path.join(out, "readings.json")
                with open(readings, "w") as f:
                    json.dump({"seed": part["seed"], "readings": merged}, f, indent=1)
        if args.keep:
            server.send("/autosavenow")
            time.sleep(20)
        seam = server.shutdown(120)
        if seam is not None:
            report["seamSeconds"] = seam
            with open(stem + ".json", "w") as f:
                json.dump(report, f, indent=1)
    finally:
        server.stop()
    if args.keep:
        if os.path.exists(args.keep):
            shutil.rmtree(args.keep)
        shutil.copytree(data, args.keep)
    print(json.dumps({"label": label, "probe": stem + ".json", "readings": readings, "cpuSeconds": cpu}))


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--repo", required=True)
    ap.add_argument("--mods", required=True)
    ap.add_argument("--seed", type=int, required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--label")
    ap.add_argument("--columns", type=int, default=125)
    ap.add_argument("--tile", type=int, default=8)
    ap.add_argument("--port", type=int, default=42500)
    ap.add_argument("--readings", action="store_true")
    ap.add_argument("--keep")
    ap.add_argument("--at", nargs=2, default=["spawn", "spawn"], metavar=("X", "Z"))
    ap.add_argument("--codes", nargs="+")
    drive(ap.parse_args(argv))


if __name__ == "__main__":
    sys.exit(main())
