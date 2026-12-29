"""Regenerates counters_horizontal.json from the horizontal engine's lane (propose.py and proposed/horizontal.json).

Run with vsshape's python: .venv/bin/python tests/data/counters_fixture.py LANE_DIR. tests/test_counters.py reads
only the json it writes.
"""
import json
import sys
from pathlib import Path

LANE = Path(sys.argv[1]).expanduser()
sys.path.insert(0, str(LANE))
import propose as p  # noqa: E402

doc = json.loads((LANE / "proposed" / "horizontal.json").read_text())
cycle = next(a for a in doc["animations"] if a["code"] == "cycle")
out = {
    "counter": next(e for e in doc["elements"] if e["name"] == "Counter"),
    "lid_clip": next(a for a in doc["animations"] if a["code"] == "counterlidopen"),
    "lever_keys": [next(k["elements"]["CounterLever"]["rotationX"] for k in cycle["keyframes"] if k["frame"] == f)
                   for f in range(cycle["quantityframes"])],
    "crosshead_z": [p.CROSS0 + p.motion(k)[1] for k in range(p.FRAMES)],
    "tappet": {"apex": p.TAPPET_APEX, "knee": p.TAPPET_KNEE, "end": p.TAPPET_END, "pivot": p.COUNTER_PIVOT,
               "arm": p.COUNTER_ARM, "thick": p.COUNTER_THICK},
    "step": p.COUNTER_STEP,
    "back": p.COUNTER_RETURN,
}
Path(__file__).with_name("counters_horizontal.json").write_text(json.dumps(out, indent=1) + "\n")
