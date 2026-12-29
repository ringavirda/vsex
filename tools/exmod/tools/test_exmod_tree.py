"""The commands that read the checkout holding the tools: `starter` (its samples and lib/), `scaffold` (its
lib/templates) and `release -Mod tools|shapes` (versions.json and the product's changelog)."""

import glob
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from exmod_harness import PWSH, ROOT, exmod_env, exmod_script, touch  # noqa: E402

TREE = os.path.dirname(os.path.dirname(ROOT))
# The dotnet on PATH and the SDK a checkout provisions for itself.
SDKS = [p for p in (shutil.which("dotnet"), os.path.join(TREE, ".dotnet", "dotnet")) if p and os.path.exists(p)]


def read_json(*parts):
    with open(os.path.join(*parts), encoding="utf-8-sig") as f:
        return json.load(f)


@unittest.skipUnless(PWSH and shutil.which("git"), "needs pwsh and git")
class TreeCommands(unittest.TestCase):
    def setUp(self):
        self.tmp = os.path.realpath(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp)
        self.repo = os.path.join(self.tmp, "repo")
        touch(os.path.join(self.repo, "exmod.json"), '{"mods": {}}')

    def pwsh(self, body, path=None):
        env = exmod_env(os.path.join(self.tmp, "local"), TEST_REPO=self.repo, HOME=self.tmp,
                        GIT_AUTHOR_NAME="t", GIT_AUTHOR_EMAIL="t@t", GIT_COMMITTER_NAME="t", GIT_COMMITTER_EMAIL="t@t")
        if path:
            env["PATH"] = path + os.pathsep + env["PATH"]
        done = subprocess.run([PWSH, "-NoProfile", "-NonInteractive", "-Command", exmod_script(body)],
                              env=env, capture_output=True, text=True)
        return done.stdout + done.stderr

    def test_the_starter_is_generated_from_the_samples_of_the_tree_holding_the_tools(self):
        # Mutation: the lib/ folder dropped from the path New-StarterMod is given. Fails here.
        dest = os.path.join(self.tmp, "starter")
        out = self.pwsh(f"Invoke-Starter @('{dest}')")
        samples = [mod for mod, entry in read_json(TREE, "exmod.json")["samples"].items()
                   if entry["path"].startswith("lib/samples/")]
        self.assertTrue(os.path.exists(os.path.join(dest, "exmod.json")), out)
        self.assertEqual(sorted(samples), sorted(read_json(dest, "exmod.json")["mods"]), out)
        version = read_json(TREE, "lib", "src", "ExpandedLib", "modinfo.json")["version"]
        for mod in samples:
            self.assertEqual(version, read_json(dest, "mods", mod, "src", "modinfo.json")["dependencies"]["exlib"])

    def test_a_starter_project_finds_the_sample_its_paths_name(self):
        # Mutation: the ../../<folder>/ rewrite dropped from New-StarterMod. Fails here.
        dest = os.path.join(self.tmp, "starter")
        out = self.pwsh(f"Invoke-Starter @('{dest}')")
        across = []
        for proj in glob.glob(os.path.join(dest, "mods", "**", "*.csproj"), recursive=True):
            with open(proj, encoding="utf-8-sig") as f:
                for path in re.findall(r'Include="(\.\./[^"*]+)"', f.read()):
                    there = os.path.normpath(os.path.join(os.path.dirname(proj), path))
                    self.assertTrue(os.path.exists(there), f"{proj}: {path}\n{out}")
                    across += [path] if path.startswith("../../") else []
        self.assertIn("../../levershear/src/LeverShear.csproj", across, out)

    def test_a_starter_runs_one_test_class_at_a_time_and_keeps_the_owners_build_settings(self):
        # Mutations: the copy of xunit.runner.json, or the guard for an existing Directory.Build.props, dropped.
        dest = os.path.join(self.tmp, "starter")
        out = self.pwsh(f"Invoke-Starter @('{dest}')")
        self.assertIs(False, read_json(dest, "xunit.runner.json")["parallelizeTestCollections"], out)
        props = os.path.join(dest, "Directory.Build.props")
        with open(props, encoding="utf-8-sig") as f:
            self.assertIn("xunit.runner.json", f.read(), out)
        touch(props, "<Project />")
        out = self.pwsh(f"Invoke-Starter @('{dest}')")
        with open(props, encoding="utf-8-sig") as f:
            self.assertEqual("<Project />", f.read().strip(), out)

    def test_the_starter_solution_lists_each_project_once_on_every_sdk(self):
        # Mutation: --include-references false dropped from New-StarterSolution, so adding a mod also adds
        # the sample it references and the later add of that sample fails.
        for number, sdk in enumerate(SDKS):
            with self.subTest(sdk=sdk):
                dest = os.path.join(self.tmp, f"starter{number}")
                out = self.pwsh(f"Invoke-Starter @('{dest}')", path=os.path.dirname(sdk))
                sln = os.path.join(dest, f"starter{number}.sln")
                self.assertTrue(os.path.exists(os.path.join(dest, "exmod.json")), out)
                with open(sln, encoding="utf-8-sig") as f:
                    listed = sorted(line.split('"')[5].replace("\\", "/")
                                    for line in f if line.startswith("Project(") and ".csproj" in line)
                there = sorted(os.path.relpath(p, dest)
                               for p in glob.glob(os.path.join(dest, "mods", "**", "*.csproj"), recursive=True))
                self.assertEqual(there, listed, out)

    def test_a_new_mod_joins_the_starter_solution_on_every_sdk(self):
        # Mutation: --include-references false dropped from Invoke-New, so adding the mod's tests after
        # the mod fails on the project already listed.
        tree = self.repo
        for number, sdk in enumerate(SDKS):
            with self.subTest(sdk=sdk):
                self.repo = tree
                dest = os.path.join(self.tmp, f"grown{number}")
                out = self.pwsh(f"Invoke-Starter @('{dest}')", path=os.path.dirname(sdk))
                self.assertTrue(os.path.exists(os.path.join(dest, "exmod.json")), out)
                self.repo = dest
                out = self.pwsh("Invoke-New @('probemod')", path=os.path.dirname(sdk))
                with open(os.path.join(dest, f"grown{number}.sln"), encoding="utf-8-sig") as f:
                    listed = [line.split('"')[5].replace("\\", "/") for line in f if line.startswith("Project(")]
                self.assertEqual(1, listed.count("mods/probemod/src/Probemod.csproj"), out)
                self.assertEqual(1, listed.count("mods/probemod/tests/Probemod.Tests.csproj"), out)

    def test_a_new_mod_has_its_page_and_its_tests_by_kind(self):
        # Mutation: the display name written unescaped, or a file written to the tests folder itself. Fails here.
        touch(os.path.join(self.repo, "Directory.Packages.props"),
              '<PackageVersion Include="ExpandedLib" Version="0.9.0" />')
        for mod, flag in (("probemod", ""), ("probemodule", ", '--module'")):
            with self.subTest(mod=mod):
                out = self.pwsh(f"Invoke-New @('{mod}', '-Name', 'Nuts & Bolts'{flag})")
                made = os.path.join(self.repo, "mods", mod)
                pascal = mod.capitalize()
                self.assertEqual(sorted([f"{pascal}.Tests.csproj", "Support/ModuleInit.cs", f"Unit/{pascal}SmokeTests.cs"]),
                                 sorted(os.path.relpath(p, os.path.join(made, "tests")) for p in
                                        glob.glob(os.path.join(made, "tests", "**", "*.*"), recursive=True)), out)
                with open(os.path.join(made, "moddb", "moddb.html"), encoding="utf-8-sig") as f:
                    page = f.read()
                self.assertIn("<h2>Nuts &amp; Bolts</h2>", page)
                self.assertIn("Expanded Library</a> 0.9.0.", page)

    def test_scaffold_installs_the_templates_under_lib(self):
        # Mutation: the template folder looked for anywhere but lib/templates/content. Fails here.
        os.makedirs(os.path.join(self.repo, "lib", "templates", "content", "exlib-block"))
        out = self.pwsh("function dotnet { Write-Host \"dotnet $args\"; $global:LASTEXITCODE = 0 }\n"
                        "Install-ScaffoldTemplate 'block'")
        self.assertIn(f"dotnet new install {self.repo}/lib/templates/content/exlib-block --force", out)

    def test_scaffold_finds_a_mods_goldens_in_either_folder(self):
        # Mutation: one of the two folders dropped from Test-ScaffoldGoldens. Fails here.
        mods = {"new": ["Data/goldens"], "old": ["goldens"], "both": ["Data/goldens", "goldens"], "none": ["Data/asbuilt"]}
        for mod, folders in mods.items():
            for folder in folders:
                os.makedirs(os.path.join(self.tmp, mod, "tests", folder, "m", "recipes"))
        out = self.pwsh("foreach ($m in 'new', 'old', 'both', 'none') "
                        f"{{ Write-Host \"$m=$(Test-ScaffoldGoldens (Join-Path '{self.tmp}' $m))\" }}")
        self.assertEqual(["new=True", "old=True", "both=True", "none=False"], out.split())

    def test_releasing_the_tools_tags_them_under_tools(self):
        # Mutation: the product's area read from its changelog folder, which is tools/exmod. Fails here.
        version = read_json(TREE, "versions.json")["products"]["tools"]
        touch(os.path.join(self.repo, "tools", "exmod", "CHANGELOG.md"), f"## [{version}]\n")
        subprocess.run(["git", "init", "-q", self.repo], check=True)
        out = self.pwsh("Invoke-Release @('-Mod', 'tools')")
        self.assertIn(f"tag tools/v{version}", out)

    def test_releasing_a_product_reads_its_version_and_changelog(self):
        # Mutation: the product branch removed from Invoke-Release, so -Mod shapes names no mod. Fails here.
        version = read_json(TREE, "versions.json")["products"]["shapes"]
        touch(os.path.join(self.repo, "tools", "shapes", "CHANGELOG.md"), f"## [Unreleased]\n\n## [{version}]\n")
        subprocess.run(["git", "init", "-q", self.repo], check=True)
        out = self.pwsh("Invoke-Release @('-Mod', 'shapes')")
        self.assertIn(f"newest entry is {version}", out)
        self.assertIn(f"tag shapes/v{version}", out)


if __name__ == "__main__":
    unittest.main()
