"""Tests for the `-Filter` runs `exmod test` fails: an expression vstest cannot read (Get-ExmodFilterFault) and a run
in which no assembly ran a test. Run through pwsh ($PWSH, PATH, or the checkout's .dotnet/tools); skipped when no
pwsh is found or off POSIX."""

import json
import os
import shutil
import stat
import subprocess
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from exmod_harness import PWSH, exmod_env, exmod_script, touch  # noqa: E402

PROJECTS = r"""
function Get-ExmodTestProjects {
  $out = [ordered]@{}
  foreach ($n in 'A.Tests', 'B.Tests') {
    $out[$n] = [pscustomobject]@{ Project = $n; Proj = "$env:TEST_REPO/tests/$n/$n.csproj"; Series = @('1.22') }
  }
  $out
}
"""

RUN = PROJECTS + r"""
$Manifest = [pscustomobject]@{ series = @('1.22') }
$CurrentGameVersion = '1.22'
function Resolve-DotnetHost { $env:TEST_STUB }
function Get-ExmodAffectedPlanHere { [pscustomobject]@{ Classes = @('Turbine'); Filter = 'FullyQualifiedName~Turbine' } }
function Write-ExmodAffectedPlan {}
Invoke-Test (@('all', '-NoBuild') + @($env:TEST_ARGV | ConvertFrom-Json))
"""

# Runs one test in the assembly $TEST_MATCHES names and none in any other.
STUB = """#!/bin/sh
[ "$1" = test ] || exit 0
echo "$2" >> "$TEST_STARTED"
case "$2" in
  */"$TEST_MATCHES".csproj) echo "Passed!  - Failed:     0, Passed:     1, Skipped:     0, Total:     1" ;;
  *) echo "No test matches the given testcase filter in the assembly" ;;
esac
"""


@unittest.skipUnless(PWSH, "pwsh not found")
@unittest.skipIf(sys.platform == "win32", "the dotnet stub is a shell script")
class FilterFaultTests(unittest.TestCase):
    def setUp(self):
        self.tmp = os.path.realpath(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp)
        self.repo = os.path.join(self.tmp, "repo")
        touch(os.path.join(self.repo, "exmod.json"), "{}")
        self.declare('[Trait("Speed", "Slow")]\nclass A {}\nvar s = "[Trait(\\"a\\", \\"b\\")]";\n')
        self.started = os.path.join(self.tmp, "started.txt")

    def declare(self, code, name="A.cs"):
        touch(os.path.join(self.repo, "tests", "A.Tests", name), code)

    def pwsh(self, body, **extra):
        env = exmod_env(os.path.join(self.tmp, "local"), TEST_REPO=self.repo, **extra)
        env.pop("EXLIB_WRITE_GOLDENS", None)
        return subprocess.run([PWSH, "-NoProfile", "-NonInteractive", "-Command", exmod_script(body)], env=env,
                              capture_output=True, text=True)

    def faults(self, *filters):
        out = self.pwsh(PROJECTS + "foreach ($f in ($env:TEST_FILTERS | ConvertFrom-Json)) "
                        "{ \"fault=$(Get-ExmodFilterFault $f)\" }", TEST_FILTERS=json.dumps(filters))
        got = [l[len("fault="):] for l in out.stdout.splitlines() if l.startswith("fault=")]
        self.assertEqual(len(filters), len(got), out.stdout + out.stderr)
        return dict(zip(filters, got))

    def assert_refused(self, reason, *filters):
        for f, fault in self.faults(*filters).items():
            self.assertIn(reason, fault, f)

    def assert_read(self, *filters):
        self.assertEqual({f: "" for f in filters}, self.faults(*filters))

    def test_a_term_without_a_property_is_refused(self):
        self.assert_refused("names no property", "~PuddlingCinder|~ShankLadle", "Boiler|=X", "(!~X)&Boiler")

    def test_a_term_without_a_value_is_refused(self):
        self.assert_refused("has no value", "FullyQualifiedName~", "Boiler|Name!= ")

    def test_two_operators_are_refused_and_an_escaped_one_is_not(self):
        self.assert_refused("more than one operator", "Name=a=b", "DisplayName~x~y")
        self.assert_read("DisplayName~a\\=b", "DisplayName~row: x\\)", "DisplayName~\\(a\\|b\\)")

    def test_an_empty_term_is_refused(self):
        self.assert_refused("a term is empty", "A|", "|A", "A||B", "A&&B", "()", "(A|)")

    def test_an_unpaired_parenthesis_is_refused(self):
        self.assert_refused("a ( has no )", "(A|B", "((A)")
        self.assert_refused("a ) has no (", "A)", "(A))")

    def test_the_grammar_of_vstest_is_read(self):
        self.assert_read("Boiler", "FullyQualifiedName~.A.|Name=B", "(A|B) & FullyQualifiedName!~.C.", "displayname!=x",
                         "((A))", "A(&B", "Category=Slow", "exmod.Tests.Boiler+Heats", "X!", "A(B)", "(A)B|")

    def test_a_property_is_vstests_or_a_declared_trait(self):
        self.assert_read("Speed=Slow", "speed!=Slow")
        self.assert_refused("unknown property Sped", "Sped=Slow", "Boiler|Sped~x")
        self.assert_refused("unknown property a", "a=b")

    def test_a_trait_in_build_output_does_not_count(self):
        self.declare('[Trait("Built", "x")]', os.path.join("obj", "G.cs"))
        self.assert_refused("unknown property Built", "Built=x")

    def test_any_property_is_taken_when_a_trait_name_is_not_a_literal(self):
        self.declare('[Trait(Names.Area, "x")]', "B.cs")
        self.assert_read("Sped=Slow")

    def test_any_property_is_taken_beside_a_trait_attribute_class(self):
        self.declare("class AreaAttribute : System.Attribute, ITraitAttribute {}", "B.cs")
        self.assert_read("Sped=Slow")

    def run_test(self, *argv, matches="none"):
        for n in ("A.Tests", "B.Tests"):
            touch(os.path.join(self.repo, "tests", n, "bin", "Debug", "net10.0", n + ".dll"))
        stub = os.path.join(self.tmp, "dotnet")
        touch(stub, STUB)
        os.chmod(stub, os.stat(stub).st_mode | stat.S_IEXEC)
        out = self.pwsh(RUN, TEST_STUB=stub, TEST_STARTED=self.started, TEST_MATCHES=matches,
                        TEST_ARGV=json.dumps(argv))
        return out.returncode, out.stdout + out.stderr

    def test_an_unreadable_filter_starts_no_host(self):
        code, text = self.run_test("-Filter", "~Turbine")
        self.assertEqual(1, code, text)
        self.assertIn("-Filter ~Turbine cannot be read", text)
        self.assertIn("FullyQualifiedName~Boiler", text)
        self.assertFalse(os.path.exists(self.started), text)

    def test_a_filter_no_assembly_matches_fails_the_run(self):
        code, text = self.run_test("-Filter", "Turbine|Boiler")
        self.assertEqual(1, code, text)
        self.assertIn("no test matched the filter in any assembly: Turbine|Boiler", text)
        self.assertNotIn("test run(s) passed", text)

    def test_a_filter_one_assembly_matches_passes(self):
        code, text = self.run_test("-Filter", "Turbine", matches="B.Tests")
        self.assertEqual(0, code, text)
        self.assertIn("All 2 test run(s) passed.", text)

    def test_an_affected_run_that_runs_no_test_passes(self):
        code, text = self.run_test("-Affected")
        self.assertEqual(0, code, text)
        self.assertIn("All 2 test run(s) passed.", text)


if __name__ == "__main__":
    unittest.main()
