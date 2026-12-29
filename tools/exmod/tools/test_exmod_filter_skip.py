"""Tests for the hosts a filtered `exmod test` does not start: Test-ExmodFilterMayMatch and its use in
Invoke-Test, over small assemblies compiled in pwsh. Run through pwsh ($PWSH, PATH, or the checkout's
.dotnet/tools); skipped when no pwsh is found or off POSIX."""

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

# facts.dll stands for an assembly that declares a test attribute, helper.dll for one the test project
# references, user.dll for one built on facts.dll, xuser.dll for one built on an assembly of xunit's own.
FIXTURES = r"""
Add-Type -TypeDefinition 'public class LoadsTheCompiler {}'
function Make($name, $code, $refs) {
  $from = @([object].Assembly.Location, [System.Reflection.Assembly]::Load('System.Runtime').Location) +
    @($refs | Where-Object { $_ } | ForEach-Object { "$env:TEST_OUT/$_.dll" })
  $result = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($name,
    [Microsoft.CodeAnalysis.SyntaxTree[]]@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([string]$code)),
    [Microsoft.CodeAnalysis.MetadataReference[]]@($from | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) }),
    [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new('DynamicallyLinkedLibrary'))
  $file = [System.IO.File]::Create("$env:TEST_OUT/$name.dll")
  try { if (-not $result.Emit($file).Success) { throw "compile failed: $name" } }
  finally { $file.Dispose() }
}
Make facts 'public class FactAttribute : System.Attribute { public void Only_in_facts() {} } public class Rig {}'
Make xunit.fake 'public class TheoryAttribute : System.Attribute {} public class Kit {}'
Make helper 'public class HelperBase { public void Only_in_helper() {} }'
Make user 'public class Only_in_user : Rig {}' facts
Make xuser 'public class Only_in_xuser : Kit {}' xunit.fake
Make stranger 'public class Only_in_stranger {}'
Make A.Tests 'namespace Lone.Space { public class BoilerTests : HelperBase { public void Heats_water() {} } }' helper
"""

NAMES = ("facts", "xunit.fake", "helper", "user", "xuser", "stranger", "A.Tests")

RUN = r"""
$Manifest = [pscustomobject]@{ series = @('1.22') }
$CurrentGameVersion = '1.22'
function Resolve-DotnetHost { $env:TEST_STUB }
function Get-ExmodTestProjects {
  [ordered]@{ a = [pscustomobject]@{ Project = 'A.Tests'; Proj = $env:TEST_PROJ; Series = $Manifest.series } }
}
Invoke-Test (@('all', '-NoBuild') + $(if ($env:TEST_FILTER) { @('-Filter', $env:TEST_FILTER) }))
"""

STUB = """#!/bin/sh
[ "$1" = test ] || exit 0
printf '%s\\n' "$@" >> "$TEST_ARGS"
echo "Passed!  - Failed:     0, Passed:     1, Skipped:     0, Total:     1"
"""


def pwsh(script, env):
    return subprocess.run([PWSH, "-NoProfile", "-NonInteractive", "-Command", script], env=env,
                          capture_output=True, text=True)


@unittest.skipUnless(PWSH, "pwsh not found")
@unittest.skipIf(sys.platform == "win32", "the dotnet stub is a shell script")
class FilterSkipTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.built = os.path.realpath(tempfile.mkdtemp())
        cls.addClassCleanup(shutil.rmtree, cls.built)
        out = pwsh(FIXTURES, {**os.environ, "TEST_OUT": cls.built})
        assert all(os.path.exists(os.path.join(cls.built, n + ".dll")) for n in NAMES), out.stdout + out.stderr

    def setUp(self):
        self.tmp = os.path.realpath(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp)
        self.make_repo(os.path.join(self.tmp, "repo"))

    def make_repo(self, repo):
        self.repo = repo
        touch(os.path.join(repo, "exmod.json"), "{}")
        self.proj = os.path.join(repo, "tests", "A.Tests", "A.Tests.csproj")
        self.out = os.path.join(repo, "tests", "A.Tests", "bin", "Debug", "net10.0")
        shutil.copytree(self.built, self.out)
        self.dll = os.path.join(self.out, "A.Tests.dll")
        self.deps = os.path.join(self.out, "A.Tests.deps.json")
        runtime = {f"{n}/1.0.0": {"runtime": {f"lib/net10.0/{n}.dll": {}}} for n in NAMES}
        touch(self.deps, json.dumps({"targets": {".NETCoreApp,Version=v10.0": runtime}}))

    def may(self, *filters):
        """Test-ExmodFilterMayMatch of the fixture test dll for each filter, in order."""
        env = exmod_env(os.path.join(self.tmp, "local"), TEST_REPO=self.repo, TEST_DLL=self.dll,
                        TEST_FILTERS=json.dumps(filters))
        out = pwsh(exmod_script("foreach ($f in ($env:TEST_FILTERS | ConvertFrom-Json)) "
                                "{ \"may=$(Test-ExmodFilterMayMatch $env:TEST_DLL $f)\" }"), env)
        got = [l == "may=True" for l in out.stdout.splitlines() if l.startswith("may=")]
        self.assertEqual(len(filters), len(got), out.stdout + out.stderr)
        return dict(zip(filters, got))

    def assert_may(self, expected, *filters):
        self.assertEqual({f: expected for f in filters}, self.may(*filters))

    def test_a_name_no_searched_assembly_holds_cannot_match(self):
        # Fails if the function always answers True.
        self.assert_may(False, "Turbine", "FullyQualifiedName~Turbine", "Turbine|FullyQualifiedName~Flywheel")

    def test_a_name_of_the_test_assembly_may_match_whatever_its_case(self):
        # Fails if the search compares case, or only the first term of an OR is read.
        self.assert_may(True, "BoilerTests", "boilertests", "FullyQualifiedName~HEATS_water", "Turbine|Boiler")

    def test_a_name_only_in_an_assembly_that_declares_a_test_attribute_may_match(self):
        # Fails if the assemblies mentioning FactAttribute are not searched.
        self.assert_may(True, "Only_in_facts")

    def test_a_name_only_in_a_referenced_assembly_may_match(self):
        # Fails if the test assembly's references are not searched.
        self.assert_may(True, "Only_in_helper")

    def test_a_name_only_in_an_assembly_built_on_one_with_a_test_attribute_may_match(self):
        # Fails if only the assemblies that mention the attribute themselves are searched.
        self.assert_may(True, "Only_in_user")

    def test_a_name_only_in_an_assembly_that_can_define_no_test_cannot_match(self):
        # Fails if every dll of the folder is searched; the second if xunit's own assemblies count as sources.
        self.assert_may(False, "Only_in_stranger", "Only_in_xuser")

    def test_a_dotted_term_is_searched_by_its_longest_piece(self):
        # Fails if the whole term, its first or its last piece is searched.
        self.assert_may(True, "Nope.Heats_water.x", "Zz+BoilerTests.Ab")
        self.assert_may(False, "Boiler.Turbine_spins_up", "Lone+Turbine_spins_up.Heats")

    def test_any_other_filter_may_match(self):
        # Fails if the term pattern admits an operator, a property, a parenthesis or an escape.
        self.assert_may(True, "Turbine&Flywheel", "Name=Turbine", "DisplayName~Turbine", "FullyQualifiedName!~Turbine",
                        "FullyQualifiedName=Turbine", "(Turbine)", "Turbine\\,x", "Turbine|Category=Slow", "Turbine|", ".")

    def test_a_missing_test_assembly_may_match(self):
        # Fails if a dll that is not there counts as holding nothing.
        os.remove(self.dll)
        with open(self.deps, "w") as f:
            f.write('{"targets": {}}')
        self.assert_may(True, "Turbine")

    def test_a_missing_deps_file_may_match(self):
        # Fails if the missing file is passed over.
        os.remove(self.deps)
        self.assert_may(True, "Turbine")

    def test_a_dll_the_deps_file_names_and_the_folder_lacks_may_match(self):
        # Fails if the deps.json entries are not checked.
        os.remove(os.path.join(self.out, "stranger.dll"))
        self.assert_may(True, "Turbine")

    def test_an_unreadable_dll_may_match(self):
        # Fails if a dll that cannot be read is passed over, or the catch answers False.
        with open(os.path.join(self.out, "stranger.dll"), "w") as f:
            f.write("not an assembly")
        self.assert_may(True, "Turbine")

    def run_test(self, filter):
        stub = os.path.join(self.tmp, "dotnet")
        touch(stub, STUB)
        os.chmod(stub, os.stat(stub).st_mode | stat.S_IEXEC)
        self.args = os.path.join(self.tmp, "args.txt")
        env = exmod_env(os.path.join(self.tmp, "local"), TEST_REPO=self.repo, TEST_STUB=stub, TEST_ARGS=self.args,
                        TEST_PROJ=self.proj)
        env.pop("EXLIB_WRITE_GOLDENS", None)
        env.pop("TEST_FILTER", None)
        if filter:
            env["TEST_FILTER"] = filter
        out = pwsh(exmod_script(RUN), env)
        return out.returncode, out.stdout.splitlines(), out.stdout + out.stderr

    def assert_skipped(self, code, lines, text):
        self.assertEqual(1, code, text)
        self.assertIn("no test matched the filter in any assembly: Turbine", text)
        self.assertFalse(os.path.exists(self.args), text)
        passed = [l for l in lines if l.startswith("PASS")]
        self.assertEqual(1, len(passed), text)
        self.assertIn("1.22/A.Tests", passed[0])
        self.assertTrue(passed[0].endswith("no test matched the filter"), text)

    def test_a_filtered_run_starts_no_host_for_an_assembly_that_cannot_match(self):
        # Fails if the lane starts the host whatever the check says, or the skip writes no log.
        code, lines, text = self.run_test("Turbine")
        self.assert_skipped(code, lines, text)
        self.assertIn("Filter: 1 test assembly(ies) hold no name of it; no test host is started for them.", lines)
        with open(os.path.join(self.repo, ".exmod", "test-logs", "1.22-A.Tests.log")) as f:
            self.assertIn("no test host was started", f.read())

    def test_a_lane_run_is_judged_by_the_filter_before_the_heavy_terms(self):
        # Fails if the check reads the filter with the FullyQualifiedName!~ terms a lane adds.
        self.make_repo(os.path.join(self.tmp, "ws", "sessions", ".worktrees", "lane"))
        touch(os.path.join(self.repo, "heavy-tests.txt"), "WalkTests\n")
        self.assert_skipped(*self.run_test("Turbine"))

    def test_a_filtered_run_starts_the_host_of_an_assembly_that_may_match(self):
        # Fails if every assembly of a filtered run is skipped.
        code, lines, text = self.run_test("BoilerTests")
        self.assertEqual(0, code, text)
        self.assertTrue(os.path.exists(self.args), text)
        self.assertNotIn("no test host is started", text)

    def test_an_unfiltered_run_starts_the_host(self):
        # Fails if an empty filter counts as one that nothing matches.
        code, lines, text = self.run_test(None)
        self.assertEqual(0, code, text)
        self.assertTrue(os.path.exists(self.args), text)


if __name__ == "__main__":
    unittest.main()
