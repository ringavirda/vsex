"""Tests for a wide `exmod test -Filter` run of a partitioned assembly in exmod/src.ps1: one test host per partition that
holds a selected test. Run through pwsh; skipped when none is found."""

import json
import os
import sys
import unittest
from collections import Counter

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from exmod_harness import PWSH, touch  # noqa: E402
from test_exmod_shards import TESTS, Run  # noqa: E402

LAW = {"name": "law", "heapGb": 2, "filter": "FullyQualifiedName~.Law."}
ROW_A = {"name": "rowa", "heapGb": 3, "filter": "DisplayName~row: a"}
ROW_B = {"name": "rowb", "heapGb": 3, "filter": "DisplayName~row: b"}
REST = {"name": "rest", "heapGb": 4}
PARTS = [LAW, ROW_A, ROW_B, REST]
ALL = "FullyQualifiedName~.Tests."


def recorded(seconds, methods):
    """An earlier run that gives each of `methods` that many seconds."""
    return {"before": (0, {"1.22-A.Tests.tsv": [(seconds, m.rsplit(".", 1)[0], m) for m in methods]})}


METHODS = sorted({t.split("(")[0] for t in TESTS})

ONE_PART = "$p = [pscustomobject]@{ Parts = @([pscustomobject]@{ Name = 'rest'; Filter = ''; HeapGb = $null }) }; "


class Wide(Run):
    """A Run of `-Filter <filter> -Shards 2` over a manifest with `parts`; `found` is the display names the per-test
    files of the run hold. `whole` runs without a filter."""

    def __init__(self, filter=ALL, parts=PARTS, seconds=900, setups=("Rows",), memory=None, extra=", '-Shards', '2'",
                 methods=METHODS, whole=False, **kw):
        manifest = {"partitions": {"A.Tests": {"parts": parts}}}
        if setups:
            manifest["affectedSetups"] = [{"class": c, "files": "x", "recordings": "y"} for c in setups]
        if memory:
            manifest["testMemory"] = {"A.Tests": memory}

        def prepare(d, repo):
            touch(os.path.join(repo, "exmod.json"), json.dumps(manifest))
            return {}

        def inspect(d, repo):
            here = os.path.join(d, "times", "shardrun")
            if not os.path.isdir(here):
                return []
            ran = []
            for f in os.listdir(here):
                if f.endswith(".tsv"):
                    with open(os.path.join(here, f)) as t:
                        ran += [line.rstrip("\n").split("\t")[3] for line in t]
            return ran

        super().__init__("" if whole else f"'-Filter', '{filter}'" + extra, times=recorded(seconds, methods) if seconds else None,
                         prepare=prepare, inspect=inspect, **kw)

    def shards(self):
        return sorted(x["shard"] for x in self.records)

    def filter_of(self, needle):
        return [f for f in self.filters() if needle in f]


@unittest.skipUnless(PWSH, "pwsh not found")
@unittest.skipIf(sys.platform == "win32", "the dotnet stub is a shell script")
class WideRunTests(unittest.TestCase):
    def test_a_test_no_partition_runs_fails_the_unfiltered_run(self):
        # Fails when an unfiltered run lists nothing: it then passes.
        lost = "Mod.Tests.Rows.Case(row: lost)"
        for extra in ("", lost):
            r = Wide(whole=True, env_extra={"TEST_LIST_EXTRA": extra})
            self.assertEqual(Counter(TESTS), Counter(r.found), r.out)
            self.assertEqual(extra != "", f"{lost}: selected, and run by no test host" in r.out, r.out)
            self.assertEqual(extra == "", "All 1 test run(s) passed." in r.out, r.out)

    def test_an_unfiltered_run_whose_tests_cannot_be_listed_fails(self):
        # Fails when a failed listing is taken for nothing to check.
        r = Wide(whole=True, env_extra={"TEST_LIST_FAIL": "1"})
        self.assertIn("its tests could not be listed", r.out)
        self.assertNotIn("All 1 test run(s) passed.", r.out)

    def test_every_test_and_row_runs_in_exactly_one_part(self):
        # Fails when the `DisplayName!~` terms are left out of the last part: rows a and b then run twice.
        r = Wide(env_extra={"EXMOD_TEST_HOSTS": "far u@far 64 8"})
        self.assertEqual(Counter(TESTS), Counter(r.found), r.out)
        self.assertRegex(r.out, rf"PASS  1\.22/A\.Tests\s+{len(TESTS)} tests in 4 shards")
        self.assertIn("shards: 1.22/A.Tests runs as its partitions: 4 of 4 parts hold a selected test, by recorded seconds",
                      r.out)
        self.assertEqual(1, len(r.lists))
        self.assertNotIn("remote:", r.out)

    def test_a_part_of_whole_classes_takes_their_class_terms_and_a_row_part_its_own_text(self):
        # Fails when every part takes its own filter: `~.Law.` then stands in place of the class term.
        r = Wide()
        self.assertIn(f"({ALL})&(FullyQualifiedName~Mod.Tests.Law.)", r.filters(), r.out)
        self.assertIn(f"({ALL})&(DisplayName~row: a)", r.filters())
        self.assertEqual([f"({ALL})&((FullyQualifiedName~Mod.Tests.Rows.|FullyQualifiedName~Mod.Tests.Lone.|"
                          "FullyQualifiedName~Mod.Tests.LawTwo.)&DisplayName!~row: a&DisplayName!~row: b)"],
                         r.filter_of("!~"))

    def test_the_first_part_that_names_a_method_owns_it_and_the_rest_of_its_class_goes_by_name(self):
        # Fails when a later part takes the method over, or when a partly owned class gets a class term: Law.A runs twice.
        walk = {"name": "walk", "filter": "FullyQualifiedName~.Law.A"}
        r = Wide(parts=[walk, LAW, REST])
        self.assertIn(f"({ALL})&(FullyQualifiedName~.Law.A)", r.filters(), r.out)
        self.assertIn(f"({ALL})&(FullyQualifiedName=Mod.Tests.Law.B|FullyQualifiedName=Mod.Tests.Law.C|"
                      "FullyQualifiedName=Mod.Tests.Law.D|FullyQualifiedName=Mod.Tests.Law.E)", r.filters())
        self.assertEqual(Counter(TESTS), Counter(r.found))

    def test_a_part_with_no_listed_test_is_not_started(self):
        # Fails when the check is dropped: law and both row parts then start and match nothing.
        r = Wide(filter="FullyQualifiedName~.Lone.|FullyQualifiedName~.LawTwo.")
        self.assertEqual(["rest"], r.shards(), r.out)
        self.assertIn("1 of 4 parts hold a selected test", r.out)

    def test_a_row_part_whose_class_is_listed_starts_and_may_match_nothing(self):
        # Fails when a row part that matches nothing is red like a shard, or leaves the merged count empty.
        r = Wide(filter="FullyQualifiedName=Mod.Tests.Rows.Other")
        self.assertEqual(["rest", "rowa", "rowb"], r.shards(), r.out)
        self.assertRegex(r.out, r"rowa\s+no test matched the filter")
        self.assertRegex(r.out, r"PASS  1\.22/A\.Tests\s+1 tests in 3 shards")

    def test_row_parts_start_when_the_manifest_names_no_setup_class(self):
        # Fails when no setup class reads as none listed: the row parts are then left out.
        r = Wide(filter="FullyQualifiedName~.Lone.", setups=())
        self.assertEqual(["rest", "rowa", "rowb"], r.shards(), r.out)

    def test_the_last_part_of_rows_other_parts_run_may_match_nothing(self):
        # Fails when the last part must match a test: all its listed methods are rows of rowa.
        r = Wide(filter="DisplayName~row: a")
        self.assertRegex(r.out, r"rest\s+no test matched the filter", r.out)
        self.assertRegex(r.out, r"PASS  1\.22/A\.Tests\s+1 tests in 3 shards")

    def test_899_recorded_seconds_give_shards_and_900_give_parts(self):
        # Fails when the comparison is turned round or is `-gt`.
        below = Wide(seconds=224.75, methods=["Mod.Tests.Law.A"])
        self.assertEqual(["shard1", "shard2"], below.shards(), below.out)
        self.assertEqual(1, len(below.lists))
        self.assertEqual(["law", "rest", "rowa", "rowb"], Wide(seconds=225, methods=["Mod.Tests.Law.A"]).shards())

    def test_with_nothing_recorded_41_classes_are_wide_and_40_are_not(self):
        # Fails when the class threshold moves, or methods are counted: 40 classes hold 5000 methods.
        body = (ONE_PART +
                "foreach ($c in 40, 41) { $n = [string[]]@(foreach ($i in 1..5000) { \"M.T.C$($i % $c).m$i\" }); "
                "Write-Host \"$c $($null -ne (Get-ExmodWidePlan $p 'x' 'A.Tests' $n 'f' ''))\" }; return")
        out = Run("", body=body).out
        self.assertIn("40 False", out)
        self.assertIn("41 True", out)

    def wide_of(self, seconds):
        """Whether classes C0, C1... are wide, each recorded with its entry of `seconds`, None for no record."""
        times = {"before": (0, {"1.22-A.Tests.tsv": [(s, f"M.T.C{i}", f"M.T.C{i}.m")
                                                    for i, s in enumerate(seconds) if s is not None]})}
        names = ",".join(f"'M.T.C{i}.m'" for i in range(len(seconds)))
        body = (ONE_PART + f"Write-Host \"WIDE $($null -ne (Get-ExmodWidePlan $p 'x' 'A.Tests' @({names}) 'f' ''))\"; return")
        out = Run("", body=body, times=times).out
        self.assertRegex(out, "WIDE (True|False)")
        return "WIDE True" in out

    def test_a_class_with_no_recorded_time_counts_at_the_median_of_the_others(self):
        # Fails when it counts as nothing (700 s) or at the mean (the second case is then 1165 s).
        self.assertTrue(self.wide_of([100, 100, 500, None, None]))
        self.assertFalse(self.wide_of([100, 100, 499, None, None]))

    def test_the_median_of_an_even_number_of_classes_is_between_the_two_middle_ones(self):
        # Fails when the median is one of the middle values: the lower gives 700 s, the upper is wide at 499.
        self.assertTrue(self.wide_of([100, 500, None]))
        self.assertFalse(self.wide_of([100, 499, None]))

    def test_each_host_runs_under_its_parts_heap(self):
        # Fails when a part takes the assembly's heap (9) or the filtered run's limit (1).
        r = Wide(memory={"heapGb": 9, "filterHeapGb": 5, "filterStartGb": 1})
        limits = sorted((a[a.index("--filter") + 1].split("&", 1)[1][:25], int(a[a.index("-e") + 1].split("=")[1], 16) >> 30)
                        for a in r.runs)
        self.assertEqual([2, 3, 3, 4], sorted(g for _, g in limits), r.out)
        by_part = {("!~" in f, "Law." in f): int(a[a.index("-e") + 1].split("=")[1], 16) >> 30
                   for a in r.runs for f in [a[a.index("--filter") + 1]]}
        self.assertEqual(2, by_part[(False, True)])
        self.assertEqual(4, by_part[(True, False)])

    def test_the_memory_budget_and_not_shards_says_how_many_parts_run(self):
        # Fails when the parts are cut to -Shards or to the shares of a filtered run: a 3 GiB budget holds no two.
        r = Wide(env_extra={"EXMOD_MEMORY_GB": "3"})
        self.assertEqual(["law", "rest", "rowa", "rowb"], r.shards(), r.out)
        self.assertNotIn("Partitions:", r.out)

    def test_shards_one_runs_one_host_and_lists_nothing(self):
        # Fails when a wide run no longer asks for -Shards above 1.
        r = Wide(extra=", '-Shards', '1'")
        self.assertEqual([ALL], r.filters(), r.out)
        self.assertEqual([], r.lists)

    def test_a_part_records_its_name_as_shard(self):
        # Fails when the unit does not carry Shard: the name is then recorded as `part`.
        r = Wide()
        self.assertEqual([(f"1.22/A.Tests/{n}", None, n) for n in ("law", "rest", "rowa", "rowb")],
                         sorted((x["label"], x["part"], x["shard"]) for x in r.records), r.out)

    def test_a_part_filter_past_the_limit_runs_that_part_as_two_by_class(self):
        # Fails when the limit is not asked, or sends the assembly to one host.
        r = Wide(body="$ExmodShardFilterMax = 160")
        self.assertEqual(["law", "rest.1", "rest.2", "rowa", "rowb"], r.shards(), r.out)
        self.assertEqual(Counter(TESTS), Counter(r.found))
        self.assertIn("4 of 4 parts", r.out)

    def test_the_parked_filter_counts_against_the_limit(self):
        # Fails when the length leaves the parked filter out: the part then stays one host.
        body = ("$ExmodShardFilterMax = 100; " + ONE_PART +
                "$n = [string[]]@(foreach ($i in 1..5000) { \"M.T.C$($i % 2).m$i\" }); "
                "foreach ($k in '', ('x' * 40)) { "
                "Write-Host \"HOSTS $(@(Get-ExmodWidePlan $p 'x' 'A.Tests' $n 'f' $k).Name -join ',')\" }; return")
        out = Run("", body=body, times=recorded(900, ["M.T.C0.m2"])).out
        self.assertIn("HOSTS rest\n", out)
        self.assertIn("HOSTS rest.1,rest.2\n", out)

    def test_a_failed_listing_runs_one_host_and_is_asked_once(self):
        # Fails when the shard plan lists again after the wide plan's listing failed.
        r = Wide(env_extra={"TEST_LIST_FAIL": "1"})
        self.assertEqual(1, len(r.lists), r.out)
        self.assertEqual([ALL], r.filters())


if __name__ == "__main__":
    unittest.main()
