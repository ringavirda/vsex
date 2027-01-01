"""Tests for the shards of a heavy `exmod test -Filter` run in exmod/src.ps1: the split of the listed test methods by
recorded seconds or count, the shard hosts and the merge of their results, counts and per-test files into one run.
Run through pwsh; skipped when none is found."""

import json
import os
import stat
import subprocess
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from exmod_harness import PWSH, exmod_env, exmod_script, touch  # noqa: E402

TESTS = ["Mod.Tests.Law.A", "Mod.Tests.Law.B", "Mod.Tests.Law.C", "Mod.Tests.Law.D", "Mod.Tests.Law.E",
         "Mod.Tests.Rows.Case(row: a)", "Mod.Tests.Rows.Case(row: b)", "Mod.Tests.Rows.Case(row: c)",
         "Mod.Tests.Rows.Other", "Mod.Tests.Lone.Only", "Mod.Tests.LawTwo.X", "Mod.Tests.LawTwo.Y"]

# A dotnet that knows TESTS (display names; a name's fully qualified name is the part before `(`). `vstest <dll>
# --ListTests [--TestCaseFilter:<f>]` prints the display names the filter selects, and TEST_LIST_EXTRA, appending its
# argv to TEST_LISTS; TEST_LIST_FAIL makes it exit 1 writing nothing.
# `test ... [--filter <f>]` evaluates f (terms <Property>[!]~|=<value>, `\` escapes, `&`, `|` and parentheses), appends
# its argv to TEST_ARGV, writes the trx its logger names (every test 1 s) and prints the VSTest summary, failing the
# test TEST_FAIL names. `vstest <dll> --TestCaseFilter:<f> --ResultsDirectory:<d> --logger:trx;LogFileName=<n>` runs the
# same way, appending {argv, cwd, game, docs} (VINTAGE_STORY and EXDOCS_ROOT) to TEST_REMOTE instead. A run whose
# filter contains TEST_DIE prints an aborted host and exits 1 with no summary; one whose filter contains TEST_NOMATCH
# prints dotnet's no-match line and exits 0; one whose filter contains TEST_SLOW appends its pid to TEST_PIDS and
# sleeps 60 s first; one whose filter contains the needle of TEST_DELAY (`<needle>:<seconds>`) sleeps that long first.
STUB = r'''#!/usr/bin/env python3
import json, os, sys, time
tests = %r
a = sys.argv[1:]

def parse(f):
    pos = [0]
    def peek():
        return f[pos[0]] if pos[0] < len(f) else ""
    def term():
        if peek() == "(":
            pos[0] += 1
            e = alt()
            pos[0] += 1
            return e
        i = pos[0]
        while f[pos[0]] not in "!~=":
            pos[0] += 1
        prop = f[i:pos[0]]
        neg = peek() == "!"
        if neg:
            pos[0] += 1
        op = peek()
        pos[0] += 1
        v = ""
        while pos[0] < len(f) and f[pos[0]] not in "&|)":
            if f[pos[0]] == "\\":
                pos[0] += 1
            v += f[pos[0]]
            pos[0] += 1
        def m(n):
            if prop == "Needs":
                return n.startswith(os.environ.get("TEST_CHECKOUT") or "-") != neg
            text = n if prop == "DisplayName" else n.split("(")[0]
            hit = (v.lower() in text.lower()) if op == "~" else text == v
            return hit != neg
        return m
    def conj():
        parts = [term()]
        while peek() == "&":
            pos[0] += 1
            parts.append(term())
        return lambda n: all(p(n) for p in parts)
    def alt():
        parts = [conj()]
        while peek() == "|":
            pos[0] += 1
            parts.append(conj())
        return lambda n: any(p(n) for p in parts)
    return alt()

def select(f):
    return [n for n in tests if not f or parse(f)(n)]

def opt(prefix):
    return ([x[len(prefix):] for x in a if x.startswith(prefix)] or [""])[0]

if a[:1] == ["vstest"] and "--ListTests" not in a:
    f, rd, lg = opt("--TestCaseFilter:"), opt("--ResultsDirectory:"), opt("--logger:trx;LogFileName=")
    open(os.environ["TEST_REMOTE"], "a").write(json.dumps({"argv": a, "cwd": os.getcwd(), "game": os.environ.get("VINTAGE_STORY"),
                                                          "docs": os.environ.get("EXDOCS_ROOT")}) + "\n")
    if os.environ.get("TEST_MISSING"):
        print("  Error Message:")
        print("   " + os.environ["TEST_MISSING"].replace("{game}", os.environ["VINTAGE_STORY"]).replace("{cwd}", os.getcwd()))
        print("Failed!  - Failed: 1, Passed: 0, Skipped: 0, Total: 1")
        sys.exit(1)
elif a[:1] == ["vstest"]:
    open(os.environ["TEST_LISTS"], "a").write(json.dumps(a) + "\n")
    if os.environ.get("TEST_LIST_FAIL"):
        print("listing failed")
        sys.exit(1)
    f = opt("--TestCaseFilter:")
    names = select(f) + [x for x in [os.environ.get("TEST_LIST_EXTRA")] if x]
    print("The following Tests are available:" if names else "No test matches the given testcase filter `%%s` in a.dll" %% f)
    print("".join("    " + n + "\n" for n in names))
    sys.exit(0)
elif a[:1] != ["test"]:
    sys.exit(0)
else:
    f = a[a.index("--filter") + 1] if "--filter" in a else ""
    rd = a[a.index("--results-directory") + 1] if "--results-directory" in a else ""
    lg = opt("trx;LogFileName=")
    open(os.environ["TEST_ARGV"], "a").write(json.dumps(a) + "\n")
if os.environ.get("TEST_SLOW") and os.environ["TEST_SLOW"] in f:
    open(os.environ["TEST_PIDS"], "a").write("%%d\n" %% os.getpid())
    time.sleep(60)
if os.environ.get("TEST_DELAY") and os.environ["TEST_DELAY"].split(":")[0] in f:
    time.sleep(float(os.environ["TEST_DELAY"].split(":")[1]))
if os.environ.get("TEST_DIE") and os.environ["TEST_DIE"] in f:
    print("The active test run was aborted. Reason: Test host process crashed")
    sys.exit(1)
if os.environ.get("TEST_NOMATCH") and os.environ["TEST_NOMATCH"] in f:
    print("No test matches the given testcase filter `%%s` in a.dll" %% f)
    sys.exit(0)
hit = select(f)
if f and not hit:
    print("No test matches the given testcase filter `%%s` in a.dll" %% f)
    sys.exit(0)
bad = [n for n in hit if n == os.environ.get("TEST_FAIL")]
if lg:
    os.makedirs(rd, exist_ok=True)
    ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"
    with open(os.path.join(rd, lg), "w") as t:
        t.write('<?xml version="1.0" encoding="UTF-8"?><TestRun xmlns="%%s"><Results>' %% ns)
        for i, n in enumerate(hit):
            t.write('<UnitTestResult testId="t%%d" duration="00:00:01.0000000" outcome="%%s"/>' %% (i, "Failed" if n in bad else "Passed"))
        t.write("</Results><TestDefinitions>")
        for i, n in enumerate(hit):
            t.write('<UnitTest name="%%s" id="t%%d"><TestMethod className="%%s" name="x"/></UnitTest>' %% (n, i, n.split("(")[0].rsplit(".", 1)[0]))
        t.write("</TestDefinitions></TestRun>")
for b in bad:
    print("  Failed %%s [1 ms]" %% b)
    print("  Error Message:")
    print("   boom")
print("%%s!  - Failed: %%d, Passed: %%d, Skipped: 0, Total: %%d" %% ("Failed" if bad else "Passed", len(bad), len(hit) - len(bad), len(hit)))
sys.exit(1 if bad else 0)
''' % (TESTS,)

RUN = r"""
function Resolve-DotnetHost { $env:TEST_STUB }
function Get-ExmodTestProjects {
  [ordered]@{ a = [pscustomobject]@{ Project = 'A.Tests'; Proj = 'a.csproj'; Series = @('1.22') } }
}
%s
try { Invoke-Test (@('1.22') + @(%s)) } catch { Write-Host "threw: $_" }
"""


def tsv(rows):
    """The text of a per-test file: rows of (seconds, class, display name), all passed."""
    return "".join(f"Passed\t{s:.3f}\t{c}\t{d}\n" for s, c, d in rows)


class Run:
    """One stubbed `exmod test` run: out, runs (argv of each test host), lists (argv of each listing), records (the
    run log's rows) and times (the per-test file names of the run, by run directory). `prepare(dir, repo)` runs
    once the repository and the dotnet stub exist and returns more environment; `inspect(dir, repo)` runs after
    the run, before the folders go, and its value is `found`."""

    def __init__(self, args, env_extra=None, body="", times=None, heavy=True, prepare=None, inspect=None):
        assert PWSH
        with tempfile.TemporaryDirectory() as d:
            repo = os.path.join(d, "repo")
            touch(os.path.join(repo, "exmod.json"), "{}")
            stub = os.path.join(d, "dotnet")
            touch(stub, STUB)
            os.chmod(stub, os.stat(stub).st_mode | stat.S_IEXEC)
            store = os.path.join(d, "times")
            for run_id, (age, files) in (times or {}).items():
                for name, rows in files.items():
                    touch(os.path.join(store, run_id, name), tsv(rows))
                os.utime(os.path.join(store, run_id), (1_000_000 + age, 1_000_000 + age))
            extra = prepare(d, repo) if prepare else {}
            argv = os.path.join(d, "argv.log")
            lists = os.path.join(d, "lists.log")
            env = exmod_env(os.path.join(d, "local"), TEST_REPO=repo, TEST_STUB=stub, TEST_ARGV=argv, TEST_LISTS=lists,
                            EXMOD_TIMES_DIR=store, EXMOD_RUN_ID="shardrun",
                            **{"EXMOD_PARKED": os.devnull, **({"EXMOD_HEAVY": "1"} if heavy else {}), **extra,
                               **(env_extra or {})})
            done = subprocess.run([PWSH, "-NoProfile", "-NonInteractive", "-Command",
                                   exmod_script(RUN % (body, args))], env=env, capture_output=True, text=True)
            self.out = done.stdout + done.stderr
            self.runs = self._lines(argv)
            self.lists = self._lines(lists)
            self.records = self._lines(env["EXMOD_RUN_LOG"])
            here = os.path.join(store, "shardrun")
            self.files = sorted(os.listdir(here)) if os.path.isdir(here) else []
            self.found = inspect(d, repo) if inspect else None

    @staticmethod
    def _lines(path):
        if not os.path.exists(path):
            return []
        with open(path) as f:
            return [json.loads(line) for line in f if line.strip()]

    def filters(self):
        return [a[a.index("--filter") + 1] if "--filter" in a else "" for a in self.runs]


def split(names, seconds, count):
    """The shards Split-ExmodTestShards makes, as a list of (names, seconds), and the By of the first."""
    body = ("$s = @{}; " + "".join(f"$s['{k}'] = {v}; " for k, v in seconds.items())
            + f"$r = Split-ExmodTestShards @({', '.join(repr(n) for n in names)}) $s {count}; "
            + "foreach ($x in $r) { Write-Host \"SHARD $($x.Seconds)|$($x.By)|$($x.Names -join ',')\" }; return")
    out = Run("", body=body).out
    rows = [line[len("SHARD "):].split("|") for line in out.splitlines() if line.startswith("SHARD ")]
    return [(r[2].split(","), float(r[0])) for r in rows], ({r[1] for r in rows} or {None}).pop()


@unittest.skipUnless(PWSH, "pwsh not found")
@unittest.skipIf(sys.platform == "win32", "the dotnet stub is a shell script")
class SplitTests(unittest.TestCase):
    def test_tests_go_heaviest_first_to_the_lightest_shard_by_recorded_seconds(self):
        # Fails when the weights are dropped for a count (3 and 3 by name) or the heaviest-first order is lost.
        names = [f"M.T.Law.{x}" for x in "ABCDEF"]
        shards, by = split(names, dict(zip(names, [10, 8, 6, 5, 4, 3])), 2)
        self.assertEqual("recorded seconds", by)
        self.assertEqual([(["M.T.Law.A", "M.T.Law.D", "M.T.Law.F"], 18.0), (["M.T.Law.B", "M.T.Law.C", "M.T.Law.E"], 18.0)],
                         sorted(shards, key=lambda s: s[0]))

    def test_a_class_within_its_fair_share_stays_whole_and_a_heavier_one_splits_by_test(self):
        # Fails when every test is its own unit (Small.y lands apart from Small.x) or every class is one (Big whole).
        names = ["M.T.Big.A", "M.T.Big.B", "M.T.Small.x", "M.T.Small.y"]
        shards, _ = split(names, {"M.T.Big.A": 10, "M.T.Big.B": 10, "M.T.Small.x": 0.5, "M.T.Small.y": 0.6}, 2)
        self.assertEqual([["M.T.Big.A", "M.T.Small.x", "M.T.Small.y"], ["M.T.Big.B"]], sorted(s[0] for s in shards))

    def test_a_test_with_no_record_weighs_the_mean_of_the_recorded_ones(self):
        # Fails when an unrecorded test weighs 0 or 1 in place of the mean: shards [A] and [B, C, D].
        names = ["M.T.Law.A", "M.T.Law.B", "M.T.Law.C", "M.T.Law.D"]
        shards, _ = split(names, {"M.T.Law.A": 10, "M.T.Law.C": 4, "M.T.Law.D": 4}, 2)
        self.assertEqual([["M.T.Law.A", "M.T.Law.D"], ["M.T.Law.B", "M.T.Law.C"]], sorted(s[0] for s in shards))

    def test_with_nothing_recorded_the_split_is_by_count(self):
        # Fails when the count fallback is dropped: with no weights every test weighs 0 and all land in one shard.
        names = [f"M.T.Law.{x}" for x in "ABCDE"]
        shards, by = split(names, {}, 2)
        self.assertEqual("count", by)
        self.assertEqual([2, 3], sorted(len(s[0]) for s in shards))

    def test_six_thousand_methods_in_two_shards_keep_each_filter_under_the_limit(self):
        # Fails when a whole class puts a `=` term per method: each filter is then above 250000 characters.
        body = ("$n = @(foreach ($i in 0..5999) { 'Mod.Tests.' + ('C{0:000}' -f ($i % 900)).PadRight(50, 'x') + '.M' + $i }); "
                "foreach ($x in (Split-ExmodTestShards $n @{} 2)) { Write-Host \"SHARD $($x.Names.Count) $($x.Filter.Length)\" }; "
                "Write-Host \"CLASS $($n[0].LastIndexOf('.'))\"; return")
        out = Run("", body=body).out
        self.assertIn("CLASS 60", out)
        shards = [line.split()[1:] for line in out.splitlines() if line.startswith("SHARD ")]
        self.assertEqual(2, len(shards), out)
        self.assertEqual(6000, sum(int(names) for names, _ in shards))
        for _, length in shards:
            self.assertLess(int(length), 100000)

    def test_never_more_shards_than_test_methods(self):
        shards, _ = split(["M.T.Law.A", "M.T.Law.B"], {}, 4)
        self.assertEqual(2, len(shards))

    def test_a_theory_takes_the_seconds_of_all_its_rows_from_the_newest_run_that_holds_it(self):
        # Fails when a row's seconds replace the ones before (5, not 9) or an older run wins (30).
        times = {"old": (0, {"1.22-A.Tests.tsv": [(30, "M.T.Rows", "M.T.Rows.Case(row: a)")]}),
                 "new": (100, {"1.22-A.Tests-walks.tsv": [(4, "M.T.Rows", "M.T.Rows.Case(row: a)")],
                               "1.22-A.Tests-setup0.tsv": [(5, "M.T.Rows", "M.T.Rows.Case(row: b)")],
                               "1.22-B.Tests.tsv": [(7, "M.T.Rows", "M.T.Rows.Other")]})}
        body = ("$r = Get-ExmodRecordedTestSeconds 'A.Tests' @('M.T.Rows.Case', 'M.T.Rows.Other'); "
                "Write-Host \"CASE $($r['M.T.Rows.Case']) OTHER $($r.ContainsKey('M.T.Rows.Other'))\"; return")
        out = Run("", body=body, times=times).out
        self.assertIn("CASE 9 OTHER False", out)


@unittest.skipUnless(PWSH, "pwsh not found")
@unittest.skipIf(sys.platform == "win32", "the dotnet stub is a shell script")
class ShardRunTests(unittest.TestCase):
    LAW = "'-Filter', 'FullyQualifiedName~.Law.'"

    def test_a_heavy_filter_run_splits_into_four_shards_and_merges_their_counts_and_times(self):
        # Fails when the merged line says partitions.
        r = Run(self.LAW)
        self.assertEqual(4, len(r.runs), r.out)
        self.assertEqual(1, len(r.lists))
        self.assertRegex(r.out, r"PASS  1\.22/A\.Tests\s+5 tests in 4 shards")
        self.assertIn("shards: 1.22/A.Tests in 4 test processes of 5 test methods, by count", r.out)
        self.assertEqual([f"1.22-A.Tests-shard{i}.tsv" for i in (1, 2, 3, 4)], [f for f in r.files if f.endswith(".tsv")])
        self.assertIn("5.0 Mod.Tests.Law shard1,shard2,shard3,shard4", r.out)
        ran = sorted(r.filters())
        self.assertIn("(FullyQualifiedName~.Law.)&(FullyQualifiedName=Mod.Tests.Law.A|FullyQualifiedName=Mod.Tests.Law.E)", ran)

    def test_recorded_seconds_from_an_earlier_run_balance_the_next(self):
        times = {"before": (0, {"1.22-A.Tests.tsv": [(40, "Mod.Tests.Law", "Mod.Tests.Law.A")] +
                                [(1, "Mod.Tests.Law", f"Mod.Tests.Law.{x}") for x in "BCDE"]})}
        r = Run(self.LAW + ", '-Shards', '2'", times=times)
        self.assertIn("by recorded seconds: 1 test(s) 40 s, 4 test(s) 4 s", r.out)
        self.assertIn("(FullyQualifiedName~.Law.)&(FullyQualifiedName=Mod.Tests.Law.A)", r.filters())

    def test_a_whole_class_is_one_prefix_term_and_a_split_class_a_term_per_method(self):
        # Fails when the class term loses its trailing dot: `~Mod.Tests.Law` then runs LawTwo's tests in Law's shard too
        # and the count is above 7.
        times = {"before": (0, {"1.22-A.Tests.tsv": [(1, "Mod.Tests.Law", f"Mod.Tests.Law.{x}") for x in "ABCDE"] +
                                [(5, "Mod.Tests.LawTwo", f"Mod.Tests.LawTwo.{x}") for x in "XY"]})}
        r = Run("'-Filter', 'FullyQualifiedName~.Tests.Law', '-Shards', '2'", times=times)
        self.assertRegex(r.out, r"PASS  1\.22/A\.Tests\s+7 tests in 2 shards")
        self.assertEqual(["(FullyQualifiedName~.Tests.Law)&(FullyQualifiedName=Mod.Tests.LawTwo.X)",
                          "(FullyQualifiedName~.Tests.Law)&(FullyQualifiedName~Mod.Tests.Law.|FullyQualifiedName=Mod.Tests.LawTwo.Y)"],
                         sorted(r.filters(), key=len), r.out)

    def test_a_class_term_runs_only_the_methods_the_run_filter_picks(self):
        # Fails when a shard's filter loses the run's own filter: all of Law and Rows then run.
        r = Run("'-Filter', 'FullyQualifiedName=Mod.Tests.Law.A|FullyQualifiedName=Mod.Tests.Rows.Other', '-Shards', '2'")
        run = "(FullyQualifiedName=Mod.Tests.Law.A|FullyQualifiedName=Mod.Tests.Rows.Other)"
        self.assertEqual([f"{run}&(FullyQualifiedName~Mod.Tests.Law.)", f"{run}&(FullyQualifiedName~Mod.Tests.Rows.)"],
                         sorted(r.filters()), r.out)
        self.assertRegex(r.out, r"PASS  1\.22/A\.Tests\s+2 tests in 2 shards")

    def test_a_theory_runs_its_rows_in_one_shard_and_only_the_rows_the_filter_selects(self):
        # Fails when a shard's filter loses the run's own filter: row c then runs too and the count is 4.
        r = Run("'-Filter', 'FullyQualifiedName~.Rows.&DisplayName!~row: c'")
        self.assertEqual(2, len(r.runs), r.out)
        self.assertRegex(r.out, r"PASS  1\.22/A\.Tests\s+3 tests in 2 shards")
        self.assertIn("FullyQualifiedName=Mod.Tests.Rows.Case", " ".join(r.filters()))

    def test_the_rows_a_display_name_term_selects_run_in_a_shard(self):
        # Fails when the listing asks `--ListFullyQualifiedTests`, which knows no DisplayName: rows a and b then run nowhere.
        r = Run(r"'-Filter', 'FullyQualifiedName~.Law.|DisplayName~row: a|DisplayName~row: b', '-Shards', '2'")
        self.assertRegex(r.out, r"PASS  1\.22/A\.Tests\s+7 tests in 2 shards")
        self.assertEqual(1, sum("FullyQualifiedName~Mod.Tests.Rows." in f for f in r.filters()), r.out)

    def test_a_listed_test_no_shard_runs_fails_the_run_and_is_named(self):
        # Fails when Set-ExmodTestsNotRun is not called: the run then passes.
        r = Run(self.LAW, {"TEST_LIST_EXTRA": "Mod.Tests.Rows.Case(row: lost)"})
        self.assertIn("1.22/A.Tests: 1 of 6 selected test(s) did not run", r.out)
        self.assertIn("Mod.Tests.Rows.Case(row: lost): selected, and run by no test host", r.out)
        self.assertRegex(r.out, r"FAIL  1\.22/A\.Tests")
        self.assertIn("1 test run(s) failed", r.out)

    def test_the_tests_not_run_are_told_by_name_and_count(self):
        # Fails when a name counts once however often it is listed (`twice`), when a bare theory asks for its own name
        # (`Free`), or when a character the console changed is compared (`mark`).
        body = ("$l = @('N.C.twice(a)', 'N.C.twice(a)', 'N.C.Free', 'N.C.mark(x\u00b7)', 'N.C.gone'); "
                "$r = @('N.C.twice(a)', 'N.C.Free(1)', 'N.C.mark(x?)', 'N.C.other'); "
                "Write-Host \"LOST $(@(Get-ExmodTestsNotRun $l $r) -join ' ')\"; return")
        self.assertIn("LOST N.C.twice(a) N.C.gone\n", Run("", body=body).out)

    def test_a_display_name_that_is_not_its_methods_runs_one_host(self):
        # Fails when such a name is taken for a method: a shard's filter then selects nothing.
        r = Run(self.LAW, {"TEST_LIST_EXTRA": "a name of its own"})
        self.assertIn("'a name of its own' does not begin with its method's name", r.out)
        self.assertEqual(["FullyQualifiedName~.Law."], r.filters())

    def test_a_row_the_filter_names_and_no_test_has_fails_the_run(self):
        # Fails when Get-ExmodDeadNames is not asked, or takes one of several terms that matched for all of them.
        for more, code in (("", "0"), (r"|DisplayName~row: gone\)", "1")):
            for shards in ("1", "2"):
                r = Run(r"'-Filter', 'FullyQualifiedName~.Law.|DisplayName~row: a\)" + more + f"', '-Shards', '{shards}'")
                self.assertEqual(more != "", "no test that ran has 'row: gone)' in its name" in r.out, r.out)
                self.assertNotIn("'row: a)'", r.out)
                self.assertEqual(code == "0", "All 1 test run(s) passed." in r.out)

    def test_a_parked_row_the_filter_names_fails_the_run_and_says_so(self):
        # Fails when the line leaves out that the setup is parked.
        def prepare(d, repo):
            touch(os.path.join(d, "parked.txt"), "some rows: a\n")
            return {"EXMOD_PARKED": os.path.join(d, "parked.txt")}
        r = Run(r"'-Filter', 'FullyQualifiedName~.Law.|DisplayName~row: a\)'", prepare=prepare)
        self.assertIn("no test that ran has 'row: a)' in its name: the setup is parked", r.out)
        self.assertNotIn("All 1 test run(s) passed.", r.out)

    def test_a_filter_that_selects_one_test_runs_as_one_host_under_that_filter(self):
        # Fails when one listed method still shards: the host then runs under a shard filter.
        r = Run("'-Filter', 'FullyQualifiedName~.Lone.'")
        self.assertIn("runs as one host: the filter selects 1 test method(s)", r.out)
        self.assertEqual(["FullyQualifiedName~.Lone."], r.filters())
        self.assertRegex(r.out, r"PASS  1\.22/A\.Tests\s+Passed!.*Total: 1")

    def test_shards_one_keeps_one_host_and_lists_nothing(self):
        # Fails when -Shards is not read: the heavy default of 4 then lists and splits.
        r = Run(self.LAW + ", '-Shards', '1'")
        self.assertEqual(["FullyQualifiedName~.Law."], r.filters())
        self.assertEqual([], r.lists)

    def test_a_filter_run_without_the_heavy_flag_is_not_sharded(self):
        # Fails when the default of 4 holds outside EXMOD_HEAVY=1.
        r = Run(self.LAW, heavy=False)
        self.assertEqual(["FullyQualifiedName~.Law."], r.filters())

    def test_the_memory_budget_cuts_the_shards_to_the_shares_it_holds(self):
        # Fails when the cut is dropped: four hosts of 2 GiB each in a 5 GiB budget.
        r = Run(self.LAW, {"EXMOD_MEMORY_GB": "5"})
        self.assertIn("shards: 1.22/A.Tests asks 4; the 5 GiB budget holds 2 share(s) of 2 GiB", r.out)
        self.assertEqual(2, len(r.runs))
        self.assertNotIn("Partitions:", r.out)

    def test_a_red_shard_fails_the_run_and_names_its_test(self):
        # Fails when the merge ignores the shards' verdicts (Ok = $true).
        r = Run(self.LAW + ", '-Shards', '2'", {"TEST_FAIL": "Mod.Tests.Law.B"})
        self.assertIn("FAIL  1.22/A.Tests", r.out)
        self.assertIn("Mod.Tests.Law.B: boom", r.out)
        self.assertIn("1 test run(s) failed: 1.22/A.Tests", r.out)

    def test_a_dead_shard_fails_the_run_and_leaves_no_partial_count(self):
        # Fails when the merged count sums the shards that printed one: `3 tests in 2 shards`.
        r = Run(self.LAW + ", '-Shards', '2'", {"TEST_DIE": "Law.B"})
        self.assertRegex(r.out, r"FAIL  1\.22/A\.Tests\s+ tests in 2 shards")
        self.assertRegex(r.out, r"shard\d\s+NO TEST SUMMARY")
        self.assertIn("1 test run(s) failed", r.out)

    def test_a_shard_that_matches_nothing_fails_the_run(self):
        # Fails when a shard's no-match reads as the ordinary empty filter run: the run then passes.
        r = Run(self.LAW + ", '-Shards', '2'", {"TEST_NOMATCH": "Law.B"})
        self.assertIn("FAIL  1.22/A.Tests", r.out)
        self.assertIn("1 test run(s) failed", r.out)

    def test_the_census_compare_sees_the_merged_count_of_the_shards(self):
        # Fails when the merged count is one shard's: the drop then reads (3, was 8).
        body = ("$parts = @([pscustomobject]@{ Name = '1.22/A.Tests'; Ok = $true; Total = 3; Part = 'shard1'; Shard = $true; Log = 'x' }, "
                "[pscustomobject]@{ Name = '1.22/A.Tests'; Ok = $true; Total = 4; Part = 'shard2'; Shard = $true; Log = 'y' }); "
                "$census = Join-Path $RepoRoot 'census.json'; Set-Content $census '{\"1.22/A.Tests\": 8}'; "
                "$merged = @(Merge-ExmodPartitionResults $parts); Write-Host \"LINE $($merged[0].Line)\"; "
                "Write-Host \"DROPS $(Compare-ExmodCensus $merged $census $false)\"; return")
        out = Run("", body=body).out
        self.assertIn("LINE 2 shards", out)
        self.assertIn("DROPS 1.22/A.Tests (7, was 8)", out)

    def test_a_failed_listing_runs_one_host(self):
        # Fails when the failed listing reads as an empty one: a `selects 0 test method(s)` line follows it.
        r = Run(self.LAW, {"TEST_LIST_FAIL": "1"})
        self.assertIn("shards: listing the tests of", r.out)
        self.assertNotIn("selects 0", r.out)
        self.assertEqual(["FullyQualifiedName~.Law."], r.filters())

    def test_a_shard_filter_past_the_limit_runs_one_host(self):
        # Fails when the length guard is dropped: the hosts then shard.
        r = Run(self.LAW, body="$ExmodShardFilterMax = 90")
        self.assertIn("runs as one host: a shard's filter would be", r.out)
        self.assertEqual(["FullyQualifiedName~.Law."], r.filters())

    def test_a_shard_records_its_name_as_shard_not_part(self):
        # Fails when a shard records its name as `part`: `-Parts red` would then take shards for partitions.
        r = Run(self.LAW + ", '-Shards', '2'")
        self.assertEqual([("1.22/A.Tests/shard1", None, "shard1"), ("1.22/A.Tests/shard2", None, "shard2")],
                         sorted((x["label"], x["part"], x["shard"]) for x in r.records))

    def test_shards_must_be_a_whole_number_of_at_least_one(self):
        self.assertIn("threw: -Shards takes a whole number of at least 1.", Run(self.LAW + ", '-Shards', '0'").out)

    def test_shards_above_one_need_a_filter(self):
        self.assertIn("threw: -Shards splits a -Filter or -Affected run", Run("'-Shards', '2'").out)

@unittest.skipUnless(PWSH, "pwsh not found")
class ChosenCountTests(unittest.TestCase):
    """The shard count of a -Filter run that is not heavy."""

    LAW = "'-Filter', 'FullyQualifiedName~.Law.'"

    @staticmethod
    def law(seconds, letters="ABCDE"):
        return {"before": (0, {"1.22-A.Tests.tsv": [(seconds, "Mod.Tests.Law", f"Mod.Tests.Law.{x}") for x in letters]})}

    def run_of(self, args=None, **kw):
        return Run(args or self.LAW, heavy=False, **kw)

    def test_a_run_under_both_floors_is_one_host(self):
        # Fails when the floor is dropped: 80 recorded seconds then ask for 2 hosts.
        r = self.run_of(times=self.law(16))
        self.assertIn("shards: 1.22/A.Tests runs as one host: 5 test method(s), 80 s recorded", r.out)
        self.assertEqual(["FullyQualifiedName~.Law."], r.filters())
        self.assertEqual(1, len(r.lists))

    def test_the_count_brings_each_host_near_90_recorded_seconds(self):
        # Fails when the count does not follow the seconds: 200 s are 3 hosts.
        r = self.run_of(times=self.law(40))
        self.assertIn("in 3 test processes of 5 test methods", r.out)
        self.assertRegex(r.out, r"PASS  1\.22/A\.Tests\s+5 tests in 3 shards")

    def test_the_count_is_at_most_four(self):
        # Fails without the cap: 1000 s ask for 12 and the 5 methods give 5.
        self.assertEqual(4, len(self.run_of(times=self.law(200)).runs))

    def test_a_method_with_no_record_counts_at_the_mean(self):
        # Fails when only the recorded seconds are summed: 30 s are then one host.
        self.assertEqual(2, len(self.run_of(times=self.law(30, "A")).runs))

    def test_the_method_floor_splits_a_run_of_no_recorded_time(self):
        # Fails when the floor reads seconds only, or the count has no lower bound of 2.
        r = self.run_of(body="$ExmodShardFloorTests = 5")
        self.assertEqual(2, len(r.runs), r.out)

    def test_the_count_keeps_each_host_under_the_method_floor(self):
        # Fails when the count follows the seconds only: 5 methods at 2 a host are 3 hosts.
        self.assertEqual(3, len(self.run_of(body="$ExmodShardFloorTests = 2").runs))

    def test_a_given_count_does_not_split_a_run_under_the_floor(self):
        # Fails when -Shards skips the floor.
        r = self.run_of(self.LAW + ", '-Shards', '4'")
        self.assertEqual(["FullyQualifiedName~.Law."], r.filters(), r.out)

    def test_a_given_count_holds_above_the_floor(self):
        # Fails when -Shards is replaced by the chosen count of 3.
        self.assertEqual(2, len(self.run_of(self.LAW + ", '-Shards', '2'", times=self.law(40)).runs))

    def test_a_filter_with_and_is_one_host_and_says_why(self):
        # Fails without the check: the run then splits into 3.
        r = self.run_of("'-Filter', 'FullyQualifiedName~.Law.&FullyQualifiedName~.Mod.'", times=self.law(40))
        self.assertIn("runs as one host: the filter has parentheses or &", r.out)
        self.assertEqual(1, len(r.runs))
        self.assertEqual([], r.lists)

    def test_an_escaped_parenthesis_does_not_stop_the_split(self):
        # Fails when escaped characters are read as syntax.
        r = self.run_of("'-Filter', 'FullyQualifiedName~.Law.|DisplayName~row: a\\)'", times=self.law(40))
        self.assertEqual(3, len(r.runs), r.out)

    def recorded(self, *records):
        """A run of Law at 200 recorded seconds after the run log records (filter, seconds, summary total, exit)."""
        body = "".join(
            f"Add-ExmodTestRunRecord 'r{i}' $env:TEST_REPO ([pscustomobject]@{{Commit='c';Dirty=$false}}) "
            f"'1.22/A.Tests' '' $true '{f}' {code} {s} @({summary(n)}) ''\n" for i, (f, s, n, code) in enumerate(records))
        return self.run_of(times=self.law(40), body=body)

    def test_a_short_last_run_of_the_same_filter_is_not_listed(self):
        # Fails when the record is not read: the run lists and splits.
        r = self.recorded(("FullyQualifiedName~.Law.", 12, 5, 0))
        self.assertEqual([], r.lists, r.out)
        self.assertEqual(1, len(r.runs))
        self.assertIn("runs as one host: its last run of this filter was short", r.out)

    def test_a_short_run_that_matched_nothing_is_not_listed(self):
        # Fails when a record without a summary never counts as short.
        self.assertEqual([], self.recorded(("FullyQualifiedName~.Law.", 12, None, 0)).lists)

    def test_a_long_large_dead_or_other_record_still_lists(self):
        # Each fails when its own condition is dropped from the record test.
        short = ("FullyQualifiedName~.Law.", 12, 5, 0)
        for records in ([("FullyQualifiedName~.Law.", 200, 5, 0)], [("FullyQualifiedName~.Law.", 12, 900, 0)],
                        [("FullyQualifiedName~.Law.", 12, None, 1)], [("FullyQualifiedName~.Lone.", 12, 5, 0)],
                        [short, ("FullyQualifiedName~.Law.", 200, 5, 0)]):
            with self.subTest(records=records):
                r = self.recorded(*records)
                self.assertEqual(1, len(r.lists), r.out)
                self.assertEqual(3, len(r.runs), r.out)


def summary(total):
    """The PowerShell literal of a host's summary line of `total` passed tests, empty for None."""
    return "" if total is None else f"'Passed!  - Failed: 0, Passed: {total}, Skipped: 0, Total: {total}'"


if __name__ == "__main__":
    unittest.main()
