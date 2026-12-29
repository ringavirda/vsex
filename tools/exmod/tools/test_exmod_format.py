"""Tests for `exmod format` (Invoke-DotnetFormatWhitespace, -Since and the cache in src.ps1), against
`dotnet` and `csharpier` functions that stand in for the tools. Run through pwsh ($PWSH, PATH, or the checkout's .dotnet/tools);
skipped when no pwsh is found."""

import os
import shutil
import subprocess
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from exmod_harness import PWSH, exmod_env, exmod_script, touch  # noqa: E402

CONFIG_LINE = "Project C#.csproj is using configuration from '/repo/.editorconfig'."


def fake_dotnet(*lines, code=0):
    """A `dotnet` function that prints `lines` and exits `code`; every call adds a line to $env:TEST_CALLS."""
    body = "; ".join("'" + line.replace("'", "''") + "'" for line in lines)
    return (f"function dotnet {{ Add-Content $env:TEST_CALLS ($args -join ' '); {body}; "
            f"$global:LASTEXITCODE = {code} }}\n")


@unittest.skipUnless(PWSH, "pwsh not found")
class DotnetFormatPassTests(unittest.TestCase):
    def setUp(self):
        self.tmp = os.path.realpath(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp)
        self.repo = os.path.join(self.tmp, "repo")
        touch(os.path.join(self.repo, "exmod.json"), "{}")
        self.src = os.path.join(self.repo, "src")
        self.calls = os.path.join(self.tmp, "calls.txt")

    def source(self, text="class A {\n}\n", name="A.cs"):
        touch(os.path.join(self.src, name), text)

    def run_pass(self, fake):
        env = exmod_env(os.path.join(self.tmp, "local"), TEST_REPO=self.repo, TEST_CALLS=self.calls)
        proc = subprocess.run([PWSH, "-NoProfile", "-NonInteractive", "-Command",
                               exmod_script(fake + f"Invoke-DotnetFormatWhitespace '{self.src}'")],
                              env=env, capture_output=True, text=True, timeout=60)
        return proc.returncode, proc.stdout + proc.stderr

    def call_count(self):
        return len(open(self.calls).read().split("\n")) - 1 if os.path.exists(self.calls) else 0

    def test_a_report_with_files_formatted_passes(self):
        # Fails if a throw is added for a pass that formatted files.
        self.source()
        code, out = self.run_pass(fake_dotnet(CONFIG_LINE, "Formatted 3 of 5 files."))
        self.assertEqual(0, code, out)
        self.assertIn("Formatted 3 of 5 files.", out)

    def test_a_pass_that_read_no_editorconfig_fails_after_one_retry(self):
        # Fails if the missing .editorconfig line is not checked, or the retry is dropped.
        self.source()
        code, out = self.run_pass(fake_dotnet("Formatted 3 of 5 files."))
        self.assertNotEqual(0, code, out)
        self.assertIn("read no .editorconfig", out)
        self.assertEqual(2, self.call_count(), out)

    def test_a_pass_that_loads_no_file_fails(self):
        # Fails if a summary of zero files is accepted.
        self.source()
        code, out = self.run_pass(fake_dotnet(CONFIG_LINE, "Formatted 0 of 0 files."))
        self.assertNotEqual(0, code, out)
        self.assertIn("loaded no file", out)

    def test_a_pass_with_no_summary_fails(self):
        # Fails if a report without a formatted-files line is accepted.
        self.source()
        code, out = self.run_pass(fake_dotnet(CONFIG_LINE))
        self.assertNotEqual(0, code, out)
        self.assertIn("loaded no file", out)

    def test_a_pass_that_changes_nothing_while_a_lone_brace_stands_fails(self):
        # Fails if the Allman check after the pass is removed.
        self.source("class A\n{\n}\n")
        code, out = self.run_pass(fake_dotnet(CONFIG_LINE, "Formatted 0 of 5 files."))
        self.assertNotEqual(0, code, out)
        self.assertIn("changed nothing", out)

        self.assertEqual(2, self.call_count(), out)

    def test_a_pass_that_changes_nothing_is_run_again(self):
        # Fails if an empty pass over Allman braces throws without a second run, or the first report,
        # which holds what dotnet format said, is not printed.
        self.source("class A\n{\n}\n")
        fake = ("function dotnet { Add-Content $env:TEST_CALLS 'x'; \"" + CONFIG_LINE + "\"; "
                "if (@(Get-Content $env:TEST_CALLS).Count -eq 1) { 'first run'; 'Formatted 0 of 5 files.' } "
                "else { 'Formatted 1 of 5 files.' }; $global:LASTEXITCODE = 0 }\n")
        code, out = self.run_pass(fake)
        self.assertEqual(0, code, out)
        self.assertEqual(2, self.call_count(), out)
        self.assertIn("first run", out)
        self.assertIn("Formatted 1 of 5 files.", out)

    def test_a_pass_that_changes_nothing_in_a_braceless_directory_passes(self):
        # Fails if a zero-change pass is rejected without looking for a lone brace.
        self.source("using System;\n")
        code, out = self.run_pass(fake_dotnet(CONFIG_LINE, "Formatted 0 of 5 files."))
        self.assertEqual(0, code, out)

    def test_a_lone_brace_in_a_generated_file_passes(self):
        # Fails if *.g.cs files, which dotnet format skips, count as left with Allman braces.
        self.source("class A\n{\n}\n", "A.g.cs")
        code, out = self.run_pass(fake_dotnet(CONFIG_LINE, "Formatted 0 of 1 files."))
        self.assertEqual(0, code, out)

    def test_a_non_zero_exit_fails_with_the_report(self):
        # Fails if the exit code is not checked.
        self.source()
        code, out = self.run_pass(fake_dotnet(CONFIG_LINE, "Formatted 3 of 5 files.", "boom", code=3))
        self.assertNotEqual(0, code, out)
        self.assertIn("exited 3", out)
        self.assertIn("boom", out)

    def test_a_directory_without_csharp_files_is_not_formatted(self):
        # Fails if the directory is handed to dotnet format regardless.
        touch(os.path.join(self.src, "readme.md"), "x")
        code, out = self.run_pass(fake_dotnet("unreached"))
        self.assertEqual(0, code, out)
        self.assertEqual(0, self.call_count(), out)


class FormatRunCase(unittest.TestCase):
    """`exmod format` in a repository on branch `lane`, with `src/old.cs`, `src/edited.cs` and
    `src/committed.cs` committed on `dev`. The stand-in csharpier turns `raw` into `done` in every C# file of the
    folder it is given."""

    def setUp(self):
        self.tmp = os.path.realpath(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp)
        self.repo = os.path.join(self.tmp, "repo")
        self.local = os.path.join(self.tmp, "local")
        self.calls = os.path.join(self.tmp, "calls.txt")
        touch(os.path.join(self.repo, "exmod.json"), "{}")
        touch(os.path.join(self.repo, ".editorconfig"), "root = true\n")
        for name in ("old", "edited", "committed"):
            self.write(name)
        self.git("init", "-q", "-b", "dev")
        self.commit()
        self.git("checkout", "-q", "-b", "lane")

    def write(self, name, text="class A {\n}\n"):
        touch(os.path.join(self.repo, "src", name + ".cs"), text)

    def read(self, name):
        with open(os.path.join(self.repo, "src", name + ".cs")) as f:
            return f.read()

    def git(self, *args):
        subprocess.run(["git", "-C", self.repo, "-c", "user.name=t", "-c", "user.email=t@example.org", *args],
                       check=True, capture_output=True)

    def commit(self):
        self.git("add", "-A")
        self.git("commit", "-q", "-m", "x")

    def run_format(self, *args, repo=None, sdk="10", code=0, during="", before=""):
        """Runs `format` with `args` and returns its exit code, its output and one set of file names (paths under
        the repository) for each pass that ran. `during` is run by the csharpier stand-in, `before` ahead of format;
        `code` is the dotnet pass's exit code."""
        names = "@(Get-ChildItem -LiteralPath $root -Recurse -File -Force | ForEach-Object { [IO.Path]::GetRelativePath($root, $_.FullName) }) -join ' '"
        fake = ("function Get-ExmodSourceRoots { 'src' }\n"
                "function csharpier { $root = $args[-1]; Add-Content $env:TEST_CALLS ('csharpier ' + (" + names + "))\n"
                "  foreach ($f in Get-ChildItem -LiteralPath $root -Recurse -File -Filter *.cs) { [IO.File]::WriteAllText($f, [IO.File]::ReadAllText($f).Replace('raw', 'done')) }\n"
                f"  {during}; $global:LASTEXITCODE = 0 }}\n"
                "function Resolve-CSharpier { 'csharpier' }\n"
                f"function dotnet {{ if ($args[0] -eq '--version') {{ '{sdk}'; return }}\n"
                "  $root = $args[2]; Add-Content $env:TEST_CALLS ('dotnet ' + (" + names + "))\n"
                f"  \"{CONFIG_LINE}\"; 'Formatted 1 of 1 files.'; $global:LASTEXITCODE = {code} }}\n")
        argv = ", ".join(f"'{a}'" for a in args)
        env = exmod_env(self.local, TEST_REPO=repo or self.repo, TEST_CALLS=self.calls)
        if os.path.exists(self.calls):
            os.remove(self.calls)
        proc = subprocess.run([PWSH, "-NoProfile", "-NonInteractive", "-Command",
                               exmod_script(fake + before + f"\nInvoke-Format @({argv})")],
                              env=env, capture_output=True, text=True, timeout=60)
        calls = open(self.calls).read().splitlines() if os.path.exists(self.calls) else []
        return proc.returncode, proc.stdout + proc.stderr, [set(c.replace(os.sep, "/").split()[1:]) for c in calls]

    def formatted(self, *args, **kwargs):
        """The names of the C# files a passing run_format went over."""
        code, out, calls = self.run_format(*args, **kwargs)
        self.assertEqual(0, code, out)
        return {os.path.basename(p)[:-3] for c in calls for p in c if p.endswith(".cs")}

    def entries(self):
        folder = os.path.join(self.local, "formatted")
        return sorted(os.path.join(folder, n) for n in os.listdir(folder)) if os.path.isdir(folder) else []


@unittest.skipUnless(PWSH, "pwsh not found")
class FormatSinceTests(FormatRunCase):
    def test_both_passes_run_once_over_the_changed_files_only(self):
        # Fails if either pass is given another file, or one of the diff and the untracked list is left out.
        self.write("committed", "class B {\n}\n")
        self.commit()
        self.write("edited", "class C {\n}\n")
        self.write("fresh")
        code, out, calls = self.run_format("-Since", "dev")
        self.assertEqual(0, code, out)
        given = {".editorconfig", "src/committed.cs", "src/edited.cs", "src/fresh.cs"}
        self.assertEqual([given, given], calls, out)

    def test_nothing_changed_runs_no_pass(self):
        # Fails if an empty list falls back to every file.
        code, out, calls = self.run_format("-Since", "dev")
        self.assertEqual((0, []), (code, calls), out)

    def test_an_unknown_ref_fails(self):
        # Fails if git's exit is not read: the diff is then empty and the run passes.
        self.write("edited", "class C {\n}\n")
        code, out, calls = self.run_format("-Since", "nowhere")
        self.assertNotEqual(0, code, out)
        self.assertIn("no common commit", out)
        self.assertEqual([], calls)


@unittest.skipUnless(PWSH, "pwsh not found")
class FormatCacheTests(FormatRunCase):
    def test_a_file_is_skipped_until_its_content_changes(self):
        # Fails if the hash recorded is the content handed in, not the one left; or if the content is not in the key.
        self.write("edited", "class raw {\n}\n")
        self.assertEqual({"old", "edited", "committed"}, self.formatted())
        self.assertEqual("class done {\n}\n", self.read("edited"))
        code, out, calls = self.run_format()
        self.assertEqual((0, []), (code, calls), out)
        self.assertIn("3 C# file(s) skipped as left formatted by an earlier run, 0 to format", out)
        self.write("edited", "class raw {\n}\n")
        self.assertEqual({"edited"}, self.formatted())

    def test_another_checkout_shares_the_cache(self):
        # Fails if the key holds a full path or the write time.
        self.formatted()
        other = os.path.join(self.tmp, "other", "lane")
        shutil.copytree(self.repo, other)
        self.assertEqual(set(), self.formatted(repo=other))

    def test_the_key_holds_the_tools_the_settings_and_the_path(self):
        # Fails for a subtest whose part is left out of the key.
        self.formatted()
        every = {"old", "edited", "committed"}
        with self.subTest("dotnet SDK"):
            self.assertEqual(every, self.formatted(sdk="11"))
        with self.subTest("CSharpier"):
            self.assertEqual(every, self.formatted(before="$CSharpierVersion = '9.9.9'"))
        for name in ("src/.editorconfig", ".csharpierrc", ".gitignore"):
            with self.subTest(name):
                touch(os.path.join(self.repo, name), "# one\n")
                self.assertEqual(every, self.formatted())
                touch(os.path.join(self.repo, name), "# two\n")
                self.assertEqual(every, self.formatted())
                self.assertEqual(set(), self.formatted())
        with self.subTest("settings of another folder"):
            touch(os.path.join(self.repo, "docs", ".editorconfig"), "x")
            self.assertEqual(set(), self.formatted())
        with self.subTest("path"):
            os.rename(os.path.join(self.repo, "src", "old.cs"), os.path.join(self.repo, "src", "moved.cs"))
            self.assertEqual({"moved"}, self.formatted())

    def test_the_passes_see_the_settings_of_every_folder_above_a_file(self):
        # Fails if a settings file above or inside the repository is not copied beside the files.
        touch(os.path.join(self.tmp, ".editorconfig"), "x")
        touch(os.path.join(self.repo, "src", "deep", ".csharpierrc"), "x")
        touch(os.path.join(self.repo, "src", "deep", "a.cs"), "class A {\n}\n")
        seen = "Add-Content $env:TEST_CALLS ('csharpier above:' + [IO.File]::Exists([IO.Path]::Combine($root, '../.editorconfig')))"
        code, out, calls = self.run_format(during=seen)
        self.assertEqual(0, code, out)
        self.assertLessEqual({".editorconfig", "src/deep/.csharpierrc", "src/deep/a.cs"}, calls[0])
        self.assertEqual({"above:True"}, calls[1])

    def test_check_and_nocache_go_over_every_file(self):
        # Fails if either flag still trusts the cache.
        self.formatted()
        for flag in ("-Check", "-NoCache"):
            with self.subTest(flag):
                self.assertEqual({"old", "edited", "committed"}, self.formatted(flag))

    def test_a_failed_pass_records_nothing_and_changes_no_file(self):
        # Fails if the entries or the files are written before both passes have passed.
        self.write("edited", "class raw {\n}\n")
        code, out, calls = self.run_format(code=3)
        self.assertNotEqual(0, code, out)
        self.assertEqual(2, len(calls), out)
        self.assertEqual("class raw {\n}\n", self.read("edited"))
        self.assertEqual([], self.entries())

    def test_a_check_that_finds_a_file_records_nothing(self):
        # Fails if the entries are written before the check's verdict.
        self.write("edited", "class raw {\n}\n")
        self.commit()
        code, out, _ = self.run_format("-Check")
        self.assertEqual(1, code, out)
        self.assertIn("src/edited.cs", out)
        self.assertEqual([], self.entries())

    def test_a_file_edited_during_the_passes_keeps_the_edit(self):
        # Fails if the result is written over content the passes did not read.
        self.write("edited", "class raw {\n}\n")
        code, out, _ = self.run_format(during="[IO.File]::WriteAllText(\"$env:TEST_REPO/src/edited.cs\", 'mine')")
        self.assertNotEqual(0, code, out)
        self.assertIn("changed while it was formatted", out)
        self.assertEqual("mine", self.read("edited"))
        self.assertEqual([], self.entries())

    def test_the_entries_used_longest_ago_are_dropped_over_the_limit(self):
        # Fails if the limit is not applied, the newest go first, or a hit does not renew its entry.
        self.formatted()
        kept = self.entries()
        for path in kept:
            os.utime(path, (1_000_000_000, 1_000_000_000))
        stale = os.path.join(self.local, "formatted", "STALE")
        touch(stale)
        os.utime(stale, (1_100_000_000, 1_100_000_000))
        self.write("fresh")
        self.assertEqual({"fresh"}, self.formatted(before="$ExmodFormatCacheMax = 4"))
        left = self.entries()
        self.assertEqual(4, len(left))
        self.assertLessEqual(set(kept), set(left))


if __name__ == "__main__":
    unittest.main()
