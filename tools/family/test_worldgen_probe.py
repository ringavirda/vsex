import importlib.util
import json
import math
import os
import struct
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("worldgen_probe", os.path.join(HERE, "worldgen-probe.py"))
wp = importlib.util.module_from_spec(spec)
spec.loader.exec_module(wp)

CODES = ["iiex:seamore-ironstone", "iiex:seamore-massivehematite", wp.LOOSE, "game:rock-*", wp.VANILLA_ORE]
GOOD_RUN, GOOD_STRIKE, GOOD_THICK = 120, 10, 3
PROVINCES = ["shield", "platform", "orogen", "basin", "largeIgneousprovince", "extendedcrust"]
DEPOSITS = {
    "ironstone": {
        "attributes": {
            "footprint": {"run": {"avg": 160}, "strike": {"avg": 240}},
            "layers": [{"thickness": {"avg": 3}}],
        }
    },
    "massivehematite": {
        "attributes": {
            "footprint": {"run": {"avg": 64}, "strike": {"avg": 48}},
            "layers": [{"thickness": {"avg": 3}}],
        }
    },
}


def sheet(code, x0, z0, run, strike, dip, heading_deg, y0, thick=3):
    """Blocks of a dipping sheet: its base plane drops `dip` per block along the heading."""
    hx, hz = math.cos(math.radians(heading_deg)), math.sin(math.radians(heading_deg))
    out = []
    for i in range(run):
        for j in range(strike):
            x, z = x0 + i, z0 + j
            d = (x - x0) * hx + (z - z0) * hz
            base = round(y0 - dip * d)
            out += [(code, x, base + k, z) for k in range(thick)]
    return out


def terrain_file(path, columns, height=130, province=1):
    with open(path, "wb") as f:
        for cx in range(columns):
            for cz in range(columns):
                f.write(struct.pack("<3i", cx, cz, province))
                f.write(struct.pack("<64H", *([height] * 64)))


def report(spawn=(500, 130, 500), seconds=10.0, columns=40):
    return {
        "seed": 1,
        "columns": columns * columns,
        "seconds": seconds,
        "columnsPerSecond": columns * columns / seconds,
        "spawn": list(spawn),
        "codes": CODES,
        "provinces": PROVINCES,
        "totals": {},
    }


def world(blocks, columns=40, run=None, **kw):
    """analyze() over blocks given as (code name, x, y, z), on flat terrain at y 130."""
    with tempfile.TemporaryDirectory() as d:
        path = os.path.join(d, "t.terrain")
        terrain_file(path, columns, **kw)
        terrain = wp.Terrain.read(path)
    packed = [(CODES.index(c), x, y, z) for c, x, y, z in blocks]
    return wp.analyze(run or report(columns=columns), packed, terrain, DEPOSITS)


def good_world(dip=0.3, hosts=True, loose=True, belt_x=560):
    blocks = []
    if hosts:
        blocks += sheet("iiex:seamore-ironstone", 300, 300, GOOD_RUN, GOOD_STRIKE, dip, 0, 125)
    if loose:
        blocks += [(wp.LOOSE, belt_x + i, 129, 540 + (i * 7) % 20) for i in range(40)]
    return blocks


def failed(results):
    return {name for name, ok, _ in results if not ok}


class Files(unittest.TestCase):
    def test_blocks_and_terrain_round_trip(self):
        with tempfile.TemporaryDirectory() as d:
            with open(os.path.join(d, "b"), "wb") as f:
                f.write(struct.pack("<8i", 1, 10, 20, 30, 2, -5, 6, -7))
            self.assertEqual(wp.read_blocks(os.path.join(d, "b")), [(1, 10, 20, 30), (2, -5, 6, -7)])
            terrain_file(os.path.join(d, "t"), 2, height=77, province=3)
            t = wp.Terrain.read(os.path.join(d, "t"))
        self.assertEqual((t.height(40, 33), t.province(40, 33)), (77, 3))
        self.assertEqual(t.bounds(), (0, 0, 64, 64))
        self.assertIsNone(t.height(500, 500))


class Measures(unittest.TestCase):
    def test_every_kind_is_a_seam_of_the_mod(self):
        self.assertLessEqual(set(wp.KINDS.values()), set(wp.load_deposits(wp.DEPOSITS_DEFAULT)))

    def test_dip_is_recovered_from_the_blocks(self):
        """Fails when fit_plane returns 0 (the dip 0 mutation of the generator reads as 0 here)."""
        a = world(good_world(dip=0.3))
        self.assertAlmostEqual(a["bodies"][0]["dip"], 0.3, delta=0.01)
        self.assertAlmostEqual(world(good_world(dip=0.0))["bodies"][0]["dip"], 0.0, delta=0.01)

    def test_blocks_host_share_and_nodes_are_counted(self):
        b = world(good_world())["bodies"][0]
        self.assertEqual(b["blocks"], GOOD_RUN * GOOD_STRIKE * GOOD_THICK)
        self.assertAlmostEqual(b["hostShare"], GOOD_RUN * GOOD_STRIKE * GOOD_THICK / (160 * 240 * 3 * 0.85), places=3)
        self.assertTrue(b["nodesHuge"])
        self.assertEqual(b["nodes"], 13 * GOOD_STRIKE * GOOD_THICK)

    def test_bands_split_by_cover_below_the_surface(self):
        """Fails when a band edge moves: cover 6 is B, 5 dry, 36 is D, 48 deeper."""
        self.assertEqual(
            [wp.band_of(c) for c in (5, 6, 15, 16, 35, 36, 47, 48)],
            ["dry", "B", "B", "C", "C", "D", "D", "deeper"],
        )

    def test_a_sheets_blocks_are_banded_by_their_cover(self):
        b = world(good_world())["bodies"][0]
        self.assertEqual(sum(b["bands"].values()), b["blocks"])
        self.assertEqual(set(b["bands"]), {"dry", "B", "C", "D"})

    def test_two_overlapping_sheets_are_two_bodies(self):
        """Fails when split_planes is skipped: one cluster of two headings measures a dip near 0."""
        blocks = sheet("iiex:seamore-ironstone", 300, 300, 150, 100, 0.3, 0, 125)
        blocks += sheet("iiex:seamore-ironstone", 330, 300, 100, 150, 0.3, 90, 110)
        bodies = world(blocks)["bodies"]
        self.assertEqual(len(bodies), 2)
        for b in bodies:
            self.assertAlmostEqual(b["dip"], 0.3, delta=0.02)

    def test_edge_bodies_are_flagged(self):
        blocks = sheet("iiex:seamore-ironstone", 0, 300, 100, 100, 0.3, 0, 125)
        self.assertTrue(world(blocks)["bodies"][0]["edge"])
        self.assertFalse(world(good_world())["bodies"][0]["edge"])

    def test_bodies_per_km2_use_the_province_of_their_centre(self):
        a = world(good_world(), province=3)
        self.assertEqual(a["provinces"]["basin"]["bodies"], {"ironstone": 1})
        self.assertAlmostEqual(a["provinces"]["basin"]["areaKm2"], 1600 * 1024 / 1e6)

    def test_belts_and_the_spawn_distance(self):
        """Fails when the distance is taken to the belt's centre or to the farthest stone."""
        a = world(good_world(belt_x=560))
        self.assertEqual(len(a["belts"]), 1)
        self.assertEqual(a["belts"][0]["loose"], 40)
        self.assertAlmostEqual(a["nearestBelt"], math.hypot(60, 40), delta=25)
        self.assertEqual(a["spawnProvince"], "platform")

    def test_density_words_follow_the_pick(self):
        """Fails when the word scale is not total factor x 7.5 clamped to 0..5."""
        words = {0: "very poor", 0.14: "poor", 0.35: "decent", 0.5: "high", 0.6: "very high", 0.7: "ultra high", 5: "ultra high"}
        for factor, word in words.items():
            self.assertEqual(wp.density_word(factor), word, factor)

    def test_readings_attach_the_word_to_the_body(self):
        blocks = good_world()
        with tempfile.TemporaryDirectory() as d:
            path = os.path.join(d, "t.terrain")
            terrain_file(path, 40)
            terrain = wp.Terrain.read(path)
        packed = [(CODES.index(c), x, y, z) for c, x, y, z in blocks]
        first = wp.analyze(report(), packed, terrain, DEPOSITS)["bodies"][0]
        readings = {
            "readings": [
                {"x": first["x"], "z": first["z"], "codes": {"ironstone": {"totalFactor": 0.35, "ppt": 1.5}}}
            ]
        }
        b = wp.analyze(report(), packed, terrain, DEPOSITS, readings)["bodies"][0]
        self.assertEqual(b["density"]["word"], "decent")


PAIRED = {"seconds": 10.1, "baselineSeconds": 10.0, "extraTimePct": 1.0, "cpuSeconds": 100.0, "baselineCpuSeconds": 100.0, "extraCpuPct": 0.0, "seamSeconds": 1.0, "seamSharePct": 1.0}
MATCHED = {"with": 5, "baseline": 5, "outsideWith": 5, "outsideBaseline": 5, "differing": 0, "lost": 0, "gained": 0, "noise": 8}
BOUND = int(wp.ORE_NOISE_FACTOR * MATCHED["noise"])


def ore_world(extra_with=(), extra_base=(), body=True, extra_other=None):
    """analyze() of a run and its baseline, each with vanilla ore blocks: a shared one outside the sheet, one
    inside it, plus the extra blocks given as (x, y, z). extra_other, when given, adds a second baseline run of
    the shared blocks, the inside one and those extras."""
    shared = [(wp.VANILLA_ORE, 100, 50, 100), (wp.VANILLA_ORE, 101, 50, 100)]
    inside = [(wp.VANILLA_ORE, 310, 126, 305)]
    blocks = (good_world() if body else []) + shared + [(wp.VANILLA_ORE, *p) for p in extra_with]
    base = shared + inside + [(wp.VANILLA_ORE, *p) for p in extra_base]
    with tempfile.TemporaryDirectory() as d:
        path = os.path.join(d, "t.terrain")
        terrain_file(path, 40)
        terrain = wp.Terrain.read(path)
    pack = lambda bs: [(CODES.index(c), x, y, z) for c, x, y, z in bs]
    other = None
    if extra_other is not None:
        other = (report(), pack(shared + inside + [(wp.VANILLA_ORE, *p) for p in extra_other]))
    return wp.analyze(report(), pack(blocks), terrain, DEPOSITS, baseline=report(), baseline_blocks=pack(base), other=other)


class Ore(unittest.TestCase):
    def test_ore_under_the_bodies_may_differ_and_the_rest_may_not(self):
        """Fails when the footprint test is dropped (the inside block then counts as a difference)."""
        ore = ore_world()["ore"]
        self.assertEqual((ore["with"], ore["baseline"], ore["differing"]), (2, 3, 0))
        self.assertEqual((ore["outsideWith"], ore["outsideBaseline"]), (2, 2))
        self.assertEqual((ore["insideWith"], ore["insideBaseline"]), (0, 1))

    def test_ore_that_moved_outside_the_bodies_is_named(self):
        """Fails when the symmetric difference is not taken: an added and a lost block each count."""
        ore = ore_world(extra_with=[(200, 60, 200)], extra_base=[(201, 60, 200)])["ore"]
        self.assertEqual(ore["differing"], 2)
        self.assertEqual(ore["differingSample"], [(200, 60, 200), (201, 60, 200)])

    def test_lost_and_gained_are_counted_apart_outside_the_bodies(self):
        """Fails when lost and gained are swapped or the footprint test is dropped from them."""
        ore = ore_world(extra_with=[(200, 60, 200), (202, 60, 200), (311, 126, 305)], extra_base=[(201, 60, 200)])["ore"]
        self.assertEqual((ore["lost"], ore["gained"]), (1, 2))

    def test_the_second_baseline_run_sets_the_noise(self):
        """Fails when the noise is counted against the run with iiex instead of the first baseline."""
        ore = ore_world(extra_with=[(200, 60, 200)], extra_other=[(210, 60, 200), (211, 60, 200)])["ore"]
        self.assertEqual(ore["noise"], 2)
        self.assertNotIn("noise", ore_world()["ore"])

    def test_no_baseline_blocks_gives_no_comparison(self):
        self.assertNotIn("ore", world(good_world()))


class Table(unittest.TestCase):
    def test_the_pooled_line_counts_complete_sedimentary_bodies(self):
        a = world(good_world())
        a.update(**PAIRED)
        a["bodies"][0]["blocks"] = 4000
        tiny = dict(a["bodies"][0], province="shield", blocks=100, x=1, z=1)
        edge = dict(a["bodies"][0], edge=True, blocks=900, x=2, z=2)
        a["bodies"] += [tiny, edge]
        lines = wp.table([a])
        self.assertEqual(len(lines), 5)
        self.assertIn("Pooled, 1 complete sedimentary ironstone bodies on 1 seeds", lines[-1])
        self.assertIn("median 4,000", lines[-1])
        self.assertIn("| 1 | 3 (2) |", lines[2])

    def test_quartiles_are_inclusive(self):
        self.assertEqual(wp.quartiles([1, 2, 3, 4, 5]), (2, 3, 4))
        self.assertEqual(wp.quartiles([7]), (7, 7, 7))
        self.assertIsNone(wp.quartiles([]))


BOUND_100 = int(wp.ORE_NOISE_FACTOR * 100)


class Assertions(unittest.TestCase):
    def results(self, blocks, **kw):
        a = world(blocks)
        a.update(**PAIRED, ore=MATCHED)
        return wp.assess([a], **kw)

    def test_a_good_world_passes_every_assertion(self):
        r = self.results(good_world())
        self.assertEqual(failed(r), set(), r)

    def test_dip_zero_fails_the_dip_assertion(self):
        """Mutation: dip 0 in the deposit file."""
        self.assertEqual(failed(self.results(good_world(dip=0.0))), {"dip"})

    def test_an_empty_host_list_fails_the_body_assertions(self):
        """Mutation: allowedVariants empty, no seam blocks placed."""
        self.assertEqual(failed(self.results(good_world(hosts=False))), {"bodies", "dip", "host", "blocks"})

    def test_surface_chance_zero_fails_the_belt_assertions(self):
        """Mutation: surfaceBlockChance 0, no loose stones."""
        self.assertEqual(failed(self.results(good_world(loose=False))), {"belts", "spawn"})

    def test_a_far_belt_fails_the_spawn_assertion(self):
        self.assertEqual(failed(self.results(good_world(belt_x=1100), )), {"spawn"})

    def test_bodies_in_shield_do_not_count_toward_blocks_and_host(self):
        """Mutation: sedimentary() returns every body."""
        a = world(good_world())
        a.update(**PAIRED, ore=MATCHED)
        tiny = dict(a["bodies"][0], province="shield", blocks=100, hostShare=0.002, x=1, z=1)
        a["bodies"] += [tiny, dict(tiny, x=2)]
        self.assertEqual(failed(wp.assess([a])), set())

    def test_the_block_band_is_enforced(self):
        """Mutation: BLOCKS_BAND widened to (0, 10**9)."""
        for blocks in (500, 100000):
            a = world(good_world())
            a.update(**PAIRED, ore=MATCHED)
            a["bodies"][0]["blocks"] = blocks
            self.assertEqual(failed(wp.assess([a])), {"blocks"}, blocks)

    def test_the_host_band_is_enforced(self):
        """Mutation: HOST_BAND widened to (0, 1)."""
        for share in (0.002, 0.2):
            a = world(good_world())
            a.update(**PAIRED, ore=MATCHED)
            a["bodies"][0]["hostShare"] = share
            self.assertEqual(failed(wp.assess([a])), {"host"}, share)

    def test_the_bands_are_the_rounded_out_pooled_quartiles(self):
        """Fails when a band edge is not the measured Q1 or Q3 rounded out to two figures."""
        self.assertEqual(wp.BLOCKS_BAND, (1000, 26000))
        self.assertEqual(wp.HOST_BAND, (0.004, 0.086))

    def vanilla_verdict(self, **ore):
        a = world(good_world())
        a.update(**PAIRED, ore=dict(MATCHED, **ore))
        return failed(wp.assess([a]))

    def test_vanilla_ore_differing_over_the_noise_bound_fails(self):
        """Mutation: the differing count dropped from the bound check in assess."""
        self.assertEqual(self.vanilla_verdict(differing=BOUND + 1, lost=0, gained=0), {"vanilla"})

    def test_vanilla_ore_lost_over_the_noise_bound_fails(self):
        """Mutation: the lost count dropped from the bound check in assess."""
        self.assertEqual(self.vanilla_verdict(differing=BOUND, lost=BOUND + 1), {"vanilla"})

    def test_vanilla_ore_gained_over_the_noise_bound_fails(self):
        """Mutation: the gained count dropped from the bound check in assess."""
        self.assertEqual(self.vanilla_verdict(differing=BOUND, gained=BOUND + 1), {"vanilla"})

    def test_vanilla_ore_at_the_noise_bound_passes(self):
        """Mutation: the factor lowered below 1.5 or the comparison made strict."""
        self.assertEqual(self.vanilla_verdict(differing=BOUND, lost=BOUND, gained=BOUND), set())

    def test_the_bound_follows_the_seed_s_own_noise(self):
        """Mutation: the seed's noise replaced by a constant."""
        self.assertEqual(self.vanilla_verdict(noise=100, differing=BOUND_100, lost=BOUND_100, gained=BOUND_100), set())
        self.assertEqual(self.vanilla_verdict(noise=100, differing=BOUND_100 + 1), {"vanilla"})

    def test_a_seed_without_a_second_baseline_run_fails_naming_it(self):
        """Mutation: a missing noise count treated as passing."""
        a = world(good_world())
        a["seed"] = 7
        a.update(**PAIRED, ore={k: v for k, v in MATCHED.items() if k != "noise"})
        verdict = {name: detail for name, ok, detail in wp.assess([a]) if not ok}
        self.assertEqual(set(verdict), {"vanilla"})
        self.assertIn("lacking a second run without iiex [7]", verdict["vanilla"])

    def test_a_missing_ore_count_fails_unless_skipped(self):
        a = world(good_world())
        a.update(**PAIRED)
        self.assertEqual(failed(wp.assess([a])), {"vanilla"})
        self.assertEqual(failed(wp.assess([a], skip=["vanilla"])), set())

    def test_a_seam_pass_over_the_limit_fails(self):
        """Mutation: the limit raised in assess."""
        a = world(good_world())
        a.update(cpuSeconds=100.0, seamSeconds=3.5, seamSharePct=3.5, ore=MATCHED)
        self.assertEqual(failed(wp.assess([a])), {"time"})
        self.assertEqual(failed(wp.assess([a], time_limit=4.0)), set())

    def test_the_paired_run_is_only_a_report_line(self):
        """Mutation: assess fails the gate on the paired CPU difference."""
        a = world(good_world())
        a.update(cpuSeconds=110.0, baselineCpuSeconds=100.0, extraCpuPct=10.0, seamSeconds=1.0, seamSharePct=0.9, ore=MATCHED)
        r = wp.assess([a])
        self.assertEqual(failed(r), set())
        self.assertIn("paired run CPU +10.00 %", [d for n, _, d in r if n == "time"][0])

    def test_no_seam_time_fails_the_time_gate(self):
        """Mutation: assess passes a run that logged no seam pass time."""
        a = world(good_world())
        a.update(cpuSeconds=100.0, baselineCpuSeconds=100.0, extraCpuPct=0.0, ore=MATCHED)
        self.assertEqual(failed(wp.assess([a])), {"time"})

    def test_the_time_gate_pools_seam_seconds_over_the_seeds(self):
        """Mutation: the mean of the per-seed percentages in place of the pooled seconds."""
        a = world(good_world())
        b = world(good_world())
        a.update(cpuSeconds=100.0, seamSeconds=6.0, seamSharePct=6.0, ore=MATCHED)
        b.update(cpuSeconds=900.0, seamSeconds=9.0, seamSharePct=1.0, ore=MATCHED)
        self.assertEqual(failed(wp.assess([a, b])), set())

    def test_seam_share_is_the_seam_seconds_over_the_cpu_seconds(self):
        """Mutation: the share taken over the wall seconds."""
        rep = report()
        rep.update(cpuSeconds=200.0, seamSeconds=3.0, seconds=50.0)
        out = world(good_world(), run=rep)
        self.assertAlmostEqual(out["seamSharePct"], 1.5)

    def test_no_baseline_fails_unless_skipped(self):
        a = world(good_world())
        a["ore"] = MATCHED
        self.assertEqual(failed(wp.assess([a])), {"time"})
        self.assertEqual(failed(wp.assess([a], skip=["time"])), set())

    def test_teleports_list_each_body_and_belt(self):
        lines = wp.teleports(world(good_world()))
        self.assertEqual(len([l for l in lines if l.startswith("/tp")]), 2)
        self.assertIn("ironstone", lines[1])


if __name__ == "__main__":
    unittest.main()
