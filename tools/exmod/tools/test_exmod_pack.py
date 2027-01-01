"""Tests for `exmod pack` and `exmod release` in exmod/dist.ps1: the playtester bundle, the output folder,
the release history and the refusal of the dev tools mod, with Cake stubbed. Run through pwsh ($PWSH, PATH, or the nearest
.dotnet/tools above the checkout) with exmod_harness's prelude; skipped when no pwsh is found. The
Cake tests build and run pack/CakeBuild.csproj and are skipped when no dotnet is found. Each test names the mutation it
fails under."""

import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
import zipfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from exmod_harness import PWSH, ROOT, exmod_env, exmod_script, touch  # noqa: E402


def _find_dotnet():
    d = ROOT
    while True:
        p = os.path.join(d, ".dotnet", "dotnet")
        if os.access(p, os.X_OK):
            return p
        up = os.path.dirname(d)
        if up == d:
            return shutil.which("dotnet")
        d = up


DOTNET = _find_dotnet()

# Cake records its arguments and leaves a copy of every zip of $env:TEST_PACKS in the output folder.
STUBS = r"""
$global:Cake = @()
function Invoke-CakeTarget($Target, $Configuration, $Extra = @()) {
  $global:Cake += "$Target|$Configuration|$($Extra -join ' ')"
  $out = $Extra | Where-Object { $_ -like '--output=*' } | Select-Object -First 1
  $dir = if ($out) { $out.Substring('--output='.Length) } else { Join-Path $RepoRoot 'dist/Releases' }
  $dir = Join-Path $dir '1.22.0'
  New-Item -ItemType Directory -Force $dir | Out-Null
  Copy-Item (Join-Path $env:TEST_PACKS '*.zip') $dir
}
function Invoke-CodesDump($Zips, $Version) { $global:Cake += "dump $(@($Zips).Name -join ',')"; return @('block iiex:a') }
function Invoke-Test($Argv) {
  $global:Cake += "test $($Argv -join ' ') $env:TEST_WRITE hosts=$env:EXMOD_TEST_HOSTS"
  if (-not $env:TEST_NO_SNAPSHOT) {
    New-Item -ItemType Directory -Force (Join-Path $RepoRoot 'released') | Out-Null
    Set-Content (Join-Path $RepoRoot "released/$env:TEST_WRITE.json") "$env:TEST_SNAPSHOT"
    if ($env:TEST_BENEATH) {
      New-Item -ItemType Directory -Force (Join-Path $RepoRoot 'released/stages') | Out-Null
      Set-Content (Join-Path $RepoRoot "released/stages/$env:TEST_WRITE.json") "$env:TEST_BENEATH"
    }
  }
}
"""


@unittest.skipUnless(PWSH and shutil.which("git"), "needs pwsh and git")
class PackTests(unittest.TestCase):
    def setUp(self):
        self.tmp = os.path.realpath(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp)
        self.repo = os.path.join(self.tmp, "checkout")
        self.packs = os.path.join(self.tmp, "packs")
        os.makedirs(self.packs)
        self.manifest(live={"path": "dev"})

    def manifest(self, mods=None, **keys):
        touch(os.path.join(self.repo, "exmod.json"), json.dumps({"mods": mods or {}, **keys}))

    def mod(self, modid, version, *headings, **entry):
        """Writes a mod with that modinfo version and those released changelog headings; its manifest entry."""
        folder = os.path.join(self.repo, "mods", modid)
        touch(os.path.join(folder, modid + ".csproj"), "<Project />")
        touch(os.path.join(folder, "modinfo.json"), json.dumps({"modid": modid, "version": version}))
        touch(os.path.join(folder, "CHANGELOG.md"), "".join(f"## [{h}]\n" for h in headings))
        return {"path": "mods/" + modid, **entry}

    def sample(self, name, version, **dependencies):
        """Writes a sample with that modinfo; its manifest entry."""
        folder = os.path.join(self.repo, "samples", name)
        touch(os.path.join(folder, name + ".csproj"), "<Project />")
        touch(os.path.join(folder, "modinfo.json"),
              json.dumps({"modid": name, "version": version, "dependencies": dependencies}))
        return {"path": "samples/" + name}

    def codes(self, *marks):
        touch(os.path.join(self.repo, "codes.txt"), "".join(f"# {m}\n" for m in marks))

    def read(self, name):
        with open(os.path.join(self.repo, name), encoding="utf-8") as f:
            return f.read()

    def zip(self, name, modid=None, *files, into=None):
        path = os.path.join(into or self.packs, name)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with zipfile.ZipFile(path, "w") as z:
            if modid:
                z.writestr("modinfo.json", json.dumps({"modid": modid}))
            for f in files:
                z.writestr(f, "x")

    def pwsh(self, body, **extra):
        env = exmod_env(os.path.join(self.tmp, "local"), TEST_REPO=self.repo, HOME=self.tmp, TEST_PACKS=self.packs,
                        **extra)
        out = subprocess.run([PWSH, "-NoProfile", "-NonInteractive", "-Command", exmod_script(STUBS + body)],
                             env=env, capture_output=True, text=True, timeout=120)
        return out

    def pack(self, *argv, **env):
        """(the message the pack threw or None, the recorded Cake and server calls)."""
        args = ", ".join(f"'{a}'" for a in argv)
        out = self.pwsh(f"""
$threw = $null
try {{ Invoke-Pack @({args}) *>$null }} catch {{ $threw = "$($_.Exception.Message)" }}
ConvertTo-Json -Compress -InputObject @{{ threw = $threw; cake = @($global:Cake) }}
""", **env)
        got = json.loads(out.stdout.strip().splitlines()[-1])
        return got["threw"], got["cake"]

    def test_a_playtest_pack_takes_the_live_mod_into_its_own_folder_and_is_recorded(self):
        # Fails if -Playtest does not reach Cake, the bundle lands in dist/Releases, its dev tools zip is
        # refused, or the playtester bundle is not recorded or asks for no history.
        self.manifest({"iiex": self.mod("iiex", "0.7.0-preview.3")}, live={"path": "dev"}, shippedCodes=["codes.txt"],
                      releaseSnapshot={"folder": "released", "env": "TEST_WRITE", "filter": "F"})
        self.codes("iiex 0.7.0-preview.2")
        self.zip("exlibdev_0.8.4.zip", "exlibdev", "ExpandedLib.DevTools.dll")
        self.zip("iiex_0.7.0-preview.3.zip", "iiex")
        threw, cake = self.pack("-Playtest")
        self.assertIsNone(threw)
        self.assertEqual([f"|Release|--playtest --output={self.repo}/dist/Playtest", "dump iiex_0.7.0-preview.3.zip"],
                         cake[:2])
        self.assertTrue(os.path.exists(os.path.join(self.repo, "released", "iiex-0.7.0-preview.3.json")))
        self.assertIn("# iiex 0.7.0-preview.3\nblock iiex:a\n", self.read("codes.txt"))

    def test_an_output_folder_takes_the_pack_and_its_shipped_codes_are_read_from_it(self):
        # Fails if -Output does not reach Cake, or the codes or the last packed version are read from
        # dist/Releases.
        self.manifest({"iiex": self.mod("iiex", "0.7.0")}, shippedCodes=["codes.txt"])
        self.zip("iiex_0.7.0.zip", "iiex")
        threw, cake = self.pack("-Output", "out")
        self.assertIsNone(threw)
        self.assertEqual([f"|Release|--output={self.repo}/out", "dump iiex_0.7.0.zip"], cake)
        self.assertEqual("# iiex 0.7.0\nblock iiex:a\n", self.read("codes.txt"))
        self.zip("iiex_0.6.0.zip", "iiex", into=os.path.join(self.repo, "out", "1.22.0"))
        threw, cake = self.pack("-Output", "out")
        self.assertIn("iiex 0.6.0, packed before", threw or "")
        self.assertEqual([], cake)

    def test_a_verbose_pack_has_the_packer_list_what_it_leaves_out(self):
        # Fails if the dispatcher's -Verbose, which arrives as $VerbosePreference, does not reach Cake
        # (mutant: the $VerbosePreference test removed), or a plain pack asks for the list.
        out = self.pwsh("""
Invoke-Pack @('-Configuration', 'Debug') *>$null
$VerbosePreference = 'Continue'
Invoke-Pack @('-Configuration', 'Debug') *>$null
ConvertTo-Json -Compress -InputObject @($global:Cake)
""")
        self.assertEqual(["|Debug|", "|Debug|--list-left-out"], json.loads(out.stdout.strip().splitlines()[-1]))

    def test_a_pack_is_refused_while_the_preview_before_is_unrecorded(self):
        # Fails if the refusal reads only leftover zips, or takes another version for the one before.
        self.manifest({"iiex": self.mod("iiex", "0.7.0-preview.3")}, shippedCodes=["codes.txt"])
        self.zip("iiex_0.7.0-preview.3.zip", "iiex")
        self.codes("iiex 0.7.0-preview.1")
        threw, cake = self.pack("-Output", "empty")
        self.assertIn("iiex 0.7.0-preview.2, the version before 0.7.0-preview.3, was never recorded", threw or "")
        self.assertEqual([], cake)
        self.codes("iiex 0.7.0-preview.2")
        threw, _ = self.pack("-Output", "empty")
        self.assertIsNone(threw)

    def test_a_pack_is_refused_while_the_last_release_below_it_is_unrecorded(self):
        # Fails if a release is not looked up in the changelog, a heading of the packed version or above
        # counts as the one before, or a recorded version is asked for the one before it.
        entry = self.mod("iiex", "0.9.0", "0.9.0", "0.8.0", "0.7.0")
        self.manifest({"iiex": entry}, shippedCodes=["codes.txt"])
        self.zip("iiex_0.9.0.zip", "iiex")
        self.codes("iiex 0.7.0")
        threw, cake = self.pack()
        self.assertIn("iiex 0.8.0, the version before 0.9.0, was never recorded", threw or "")
        self.assertEqual([], cake)
        self.codes("iiex 0.9.0")
        threw, _ = self.pack("-Output", "again")
        self.assertIsNone(threw)

    def test_a_pack_is_refused_while_a_listed_history_file_is_not_there(self):
        # Fails if an absent history file is passed over.
        self.manifest({"iiex": self.mod("iiex", "0.7.0", history=["gone.cs"])}, shippedCodes=["codes.txt"])
        threw, cake = self.pack()
        self.assertIn("iiex has no history file at", threw or "")
        self.assertEqual([], cake)

    def test_a_dry_run_refuses_but_builds_and_writes_nothing(self):
        # Fails if -DryRun reaches Cake, the server or the tests, or skips the refusal.
        self.manifest({"iiex": self.mod("iiex", "0.7.0-preview.2")}, shippedCodes=["codes.txt"],
                      releaseSnapshot={"folder": "released", "env": "TEST_WRITE", "filter": "F"})
        threw, _ = self.pack("-DryRun")
        self.assertIn("was never recorded", threw or "")
        self.codes("iiex 0.7.0-preview.1")
        threw, cake = self.pack("-DryRun")
        self.assertIsNone(threw)
        self.assertEqual([], cake)
        self.assertEqual("# iiex 0.7.0-preview.1\n", self.read("codes.txt"))
        self.assertFalse(os.path.exists(os.path.join(self.repo, "released")))
        self.assertFalse(os.path.exists(os.path.join(self.repo, "dist")))

    def test_a_pack_writes_a_released_snapshot_and_never_overwrites_one(self):
        # Fails if no snapshot test runs, its file is named otherwise, it may run on a remote host, a
        # second pack overwrites the first, or an unchanged copy is kept.
        self.manifest({"iiex": self.mod("iiex", "0.7.0")}, shippedCodes=["codes.txt"],
                      releaseSnapshot={"folder": "released", "env": "TEST_WRITE", "filter": "F"})
        self.zip("iiex_0.7.0.zip", "iiex")
        threw, cake = self.pack(TEST_SNAPSHOT="one")
        self.assertIsNone(threw)
        self.assertEqual("test -Filter F iiex-0.7.0 hosts=none", cake[-1])
        threw, cake = self.pack(TEST_SNAPSHOT="one")
        self.assertEqual("test -Filter F iiex-0.7.0.2 hosts=none", cake[-1])
        self.assertEqual(["iiex-0.7.0.json"], os.listdir(os.path.join(self.repo, "released")))
        threw, _ = self.pack(TEST_SNAPSHOT="two")
        self.assertIsNone(threw)
        self.assertEqual("one\n", self.read("released/iiex-0.7.0.json"))
        self.assertEqual("two\n", self.read("released/iiex-0.7.0.2.json"))

    def test_a_snapshot_s_files_in_folders_beneath_it_are_kept_by_the_same_rules(self):
        # Fails if an unchanged copy beneath the folder is kept, a changed one is dropped with the unchanged
        # codes, or a pack after that takes a name a file beneath already has.
        self.manifest({"iiex": self.mod("iiex", "0.7.0")}, shippedCodes=["codes.txt"],
                      releaseSnapshot={"folder": "released", "env": "TEST_WRITE", "filter": "F"})
        self.zip("iiex_0.7.0.zip", "iiex")
        stages = os.path.join(self.repo, "released", "stages")
        for beneath, kept in (("a", [""]), ("a", [""]), ("b", ["", ".2"]), ("c", ["", ".2", ".3"])):
            threw, _ = self.pack(TEST_SNAPSHOT="one", TEST_BENEATH=beneath)
            self.assertIsNone(threw)
            self.assertEqual(sorted(f"iiex-0.7.0{n}.json" for n in kept), sorted(os.listdir(stages)))
        self.assertEqual("b\n", self.read("released/stages/iiex-0.7.0.2.json"))
        self.assertFalse(os.path.exists(os.path.join(self.repo, "released", "iiex-0.7.0.3.json")))

    def test_a_pack_fails_when_the_snapshot_tests_write_nothing(self):
        # Fails if a filter that matches no test passes as a record.
        self.manifest({"iiex": self.mod("iiex", "0.7.0")}, shippedCodes=["codes.txt"],
                      releaseSnapshot={"folder": "released", "env": "TEST_WRITE", "filter": "F"})
        self.zip("iiex_0.7.0.zip", "iiex")
        threw, _ = self.pack(TEST_NO_SNAPSHOT="1")
        self.assertIn("wrote no released snapshot", threw or "")

    def two_records(self):
        """iiex recorded by the root's keys and bbm, which depends on it, by its own; a server that lists both."""
        iiex = self.mod("iiex", "0.7.0")
        bbm = self.mod("bbm", "1.0.0", shippedCodes=["bbm.txt"],
                       releaseSnapshot={"folder": "released", "env": "TEST_WRITE", "filter": "B"})
        touch(os.path.join(self.repo, "mods", "bbm", "modinfo.json"),
              json.dumps({"modid": "bbm", "version": "1.0.0", "dependencies": {"game": "1.22.0", "iiex": "0.7.0"}}))
        self.manifest({"iiex": iiex, "bbm": bbm}, shippedCodes=["codes.txt"],
                      releaseSnapshot={"folder": "released", "env": "TEST_WRITE", "filter": "F"})
        self.zip("bbm_1.0.0.zip", "bbm")
        self.zip("iiex_0.7.0.zip", "iiex")
        return """
function Invoke-CodesDump($Zips, $Version) {
  $global:Cake += "dump $(@($Zips).Name -join ',')"
  $names = @('block iiex:a', 'blockentity Assembled', 'blockentity iiex.A')
  if (@($Zips).Name -like 'bbm_*') { $names += 'block bbm:b', 'blockentity bbm.B' }
  return $names
}
"""

    def pack_with(self, stub, *argv):
        args = ", ".join(f"'{a}'" for a in argv)
        out = self.pwsh(stub + f"""
$threw = $null
try {{ Invoke-Pack @({args}) *>$null }} catch {{ $threw = "$($_.Exception.Message)" }}
ConvertTo-Json -Compress -InputObject @{{ threw = $threw; cake = @($global:Cake) }}
""")
        got = json.loads(out.stdout.strip().splitlines()[-1])
        return got["threw"], got["cake"]

    def test_a_mod_with_a_record_of_its_own_is_recorded_apart(self):
        # Fails if the other mod's zip is on the first server or in its marks, a name of one lands in the other's
        # list, or one snapshot takes both.
        threw, cake = self.pack_with(self.two_records())
        self.assertIsNone(threw)
        self.assertEqual(["|Release|", "dump iiex_0.7.0.zip", "dump bbm_1.0.0.zip,iiex_0.7.0.zip",
                          "test -Filter F iiex-0.7.0 hosts=none", "test -Filter B bbm-1.0.0 hosts=none"], cake)
        self.assertEqual("# iiex 0.7.0\nblock iiex:a\nblockentity Assembled\nblockentity iiex.A\n",
                         self.read("codes.txt"))
        self.assertEqual("# bbm 1.0.0\nblock bbm:b\nblockentity bbm.B\n", self.read("bbm.txt"))

    def test_a_pack_of_one_mod_takes_what_it_depends_on_and_writes_its_own_record_alone(self):
        # Fails if -Mod does not narrow Cake's mods, leaves a dependency out, or asks for or writes the other record.
        stub = self.two_records()
        touch(os.path.join(self.repo, "mods", "iiex", "CHANGELOG.md"), "## [0.6.0]\n")
        self.codes("iiex 0.7.0")
        threw, cake = self.pack_with(stub, "-Mod", "bbm")
        self.assertIsNone(threw)
        self.assertEqual(["|Release|--mods=iiex,bbm", "dump bbm_1.0.0.zip,iiex_0.7.0.zip",
                          "test -Filter B bbm-1.0.0 hosts=none"], cake)
        self.assertEqual("# iiex 0.7.0\n", self.read("codes.txt"))
        self.codes()
        threw, cake = self.pack_with(stub, "-Mod", "bbm", "-Output", "again")
        self.assertIsNone(threw)
        threw, cake = self.pack_with(stub, "-Mod", "iiex", "-Output", "again")
        self.assertIn("iiex 0.6.0, the version before 0.7.0, was never recorded", threw or "")
        self.assertEqual([], cake)

    def test_a_pack_of_one_mod_is_refused_for_no_such_mod_or_a_second_set(self):
        # Fails if any one guard is dropped: the pack then reaches Cake.
        stub = self.two_records()
        for argv, message in ((["-Mod", "nope"], "names no mod nope. Mods: iiex, bbm"),
                              (["-Mod", "bbm", "-All"], "-Mod takes no -All"),
                              (["-Mod", "bbm", "-Playtest"], "-Mod takes no -All, no -Playtest"),
                              (["-Mod", "bbm", "-Sample", "x"], "no -Sample")):
            threw, cake = self.pack_with(stub, *argv)
            self.assertIn(message, threw or "", argv)
            self.assertEqual([], cake, argv)

    def test_codes_are_not_read_without_a_mod_the_packed_one_needs(self):
        # Fails if a server is started with the mod's dependency missing.
        stub = self.two_records()
        os.remove(os.path.join(self.packs, "iiex_0.7.0.zip"))
        threw, cake = self.pack_with(stub, "-Mod", "bbm")
        self.assertIn("bbm needs iiex, which the pack does not hold", threw or "")
        self.assertEqual(1, len(cake))

    def shipped_rows(self):
        subprocess.run(["git", "init", "-q", self.repo], check=True)
        _, text = self.release()
        return {line.split()[1].strip("()"): " ".join(line.split()[2:])
                for line in text.splitlines() if line.strip().startswith("shipped (")}

    def test_release_fails_by_name_a_mod_with_no_history_unless_it_was_never_released(self):
        # Fails if a mod without a history is passed over, or released: false is not read.
        self.manifest({"bare": self.mod("bare", "1.0.0"), "new": self.mod("new", "1.0.0", released=False),
                       "old": self.mod("old", "1.0.0", history=["h.txt"])})
        touch(os.path.join(self.repo, "h.txt"), "# old 1.0.0\n")
        rows = self.shipped_rows()
        self.assertEqual("FAIL no history records a version of bare", rows["bare"])
        self.assertEqual("INFO exmod.json says it was never released", rows["new"])
        self.assertEqual("PASS 1 version(s) in its history", rows["old"])

    def test_release_fails_a_history_file_that_is_not_there(self):
        # Fails if an absent file is skipped while another file records the mod.
        self.manifest({"a": self.mod("a", "1.0.0", history=["tests/Seed.cs"])}, shippedCodes=["codes.txt"])
        self.codes("a 1.0.0")
        self.assertIn("FAIL no history file at", self.shipped_rows()["a"])

    def test_release_reads_the_register_rows_of_a_seed_and_fails_a_last_release_left_out(self):
        # Fails if only the seed's dictionary entry or only its Register rows are read, or the last release
        # is not looked for.
        self.manifest({"a": self.mod("a", "0.8.4", "0.8.4", "0.8.2", history=["Seed.cs"])})
        seed = os.path.join(self.repo, "Seed.cs")
        dictionary = 'new Dictionary<string, string> { ["a"] = "0.7.2" },\n'
        touch(seed, dictionary + 'ReleasedHistory.Register("a", "0.8.4", []);\n')
        self.assertEqual("PASS 2 version(s) in its history", self.shipped_rows()["a"])
        touch(seed, dictionary + 'ReleasedHistory.Register("a", "0.8.2", []);\n')
        self.assertEqual("FAIL not in its history: 0.8.4", self.shipped_rows()["a"])
        self.manifest({"a": self.mod("a", "0.7.2", "0.7.2", history=["Seed.cs"])})
        self.assertEqual("PASS 2 version(s) in its history", self.shipped_rows()["a"])

    def test_release_fails_a_packed_version_left_out(self):
        # Fails if the zips in dist/Releases are not held against the history.
        self.manifest({"a": self.mod("a", "1.1.0", history=["h.txt"])})
        touch(os.path.join(self.repo, "h.txt"), "# a 1.0.0\n")
        self.zip("a_1.1.0.zip", "a", into=os.path.join(self.repo, "dist", "Releases", "1.22.0"))
        self.assertEqual("FAIL not in its history: 1.1.0", self.shipped_rows()["a"])

    def test_release_asks_for_no_heading_that_is_unreleased_or_a_dev_version(self):
        # Fails if a heading that says Unreleased or a -dev version counts as the last release, or the release
        # below it is no longer asked for.
        self.manifest({"a": self.mod("a", "0.8.0", history=["h.txt"])})
        log = os.path.join(self.repo, "mods", "a", "CHANGELOG.md")
        released = "## [0.7.0] - 2026-10-05\n"
        for unreleased in ("## [0.8.0] - Unreleased\n", "## [0.8.0-dev.1] - 2026-12-29\n"):
            touch(log, unreleased + released)
            touch(os.path.join(self.repo, "h.txt"), "# a 0.7.0\n")
            self.assertEqual("PASS 1 version(s) in its history", self.shipped_rows()["a"], unreleased)
            touch(os.path.join(self.repo, "h.txt"), "# a 0.6.0\n")
            self.assertEqual("FAIL not in its history: 0.7.0", self.shipped_rows()["a"], unreleased)
        touch(log, "## [0.8.0] - 2026-12-30\n" + released)
        self.assertEqual("FAIL not in its history: 0.8.0", self.shipped_rows()["a"])

    def test_release_fails_a_tagged_version_left_out(self):
        # Fails if the tags are not read, a preview's tag stands above its release's, another mod's tag counts, or
        # firstVersion does not hold for a tag.
        entry = self.mod("a", "0.8.0", history=["h.txt"])
        self.manifest({"a": entry})
        touch(os.path.join(self.repo, "mods", "a", "CHANGELOG.md"), "## [0.8.0] - Unreleased\n")
        touch(os.path.join(self.repo, "h.txt"), "# a 0.7.0\n")
        self.shipped_rows()
        git = ["git", "-C", self.repo, "-c", "user.name=t", "-c", "user.email=t@t"]
        subprocess.run([*git, "commit", "-q", "--allow-empty", "-m", "x"], check=True)
        for tag in ("a/v0.7.0", "b/v0.9.0"):
            subprocess.run([*git, "tag", tag], check=True)
        self.assertEqual("PASS 1 version(s) in its history", self.shipped_rows()["a"])
        for tag in ("a/v0.8.0", "a/v0.8.0-preview.1"):
            subprocess.run([*git, "tag", tag], check=True)
        self.assertEqual("FAIL not in its history: 0.8.0", self.shipped_rows()["a"])
        self.manifest({"a": {**entry, "firstVersion": "0.9.0"}})
        self.assertEqual("PASS 1 version(s) in its history", self.shipped_rows()["a"])

    def test_release_takes_no_heading_below_the_first_version(self):
        # Fails if firstVersion is not read.
        self.manifest({"a": self.mod("a", "0.7.0", "0.6.3", history=["h.txt"], firstVersion="0.7.0")})
        touch(os.path.join(self.repo, "h.txt"), "# a 0.7.0-preview.1\n")
        self.assertTrue(self.shipped_rows()["a"].startswith("PASS"))

    @unittest.skipUnless(os.path.isfile(os.path.join(ROOT, "..", "..", "exmod.json")), "needs the checkout")
    def test_every_mod_of_this_checkout_has_its_history(self):
        # Fails if exmod.json's history path of a mod is wrong, or a mod's last release is in no file.
        self.repo = os.path.realpath(os.path.join(ROOT, "..", ".."))
        out = self.pwsh("""Get-ModManifests | ForEach-Object { "$($_.ModId)|$(Get-HistoryFault $_)" }""")
        self.assertEqual(["exlib|", "iiex|", "bbm|", "ppex|", "smex|"], out.stdout.split())

    def test_the_listing_names_each_zip_from_an_output_folder_given_with_dot_segments(self):
        # Fails if a name is cut by the length of the folder as it was given.
        self.zip("iiex_0.7.0.zip", "iiex")
        out = self.pwsh("Invoke-Pack @('-Output', './x/../out') 6>&1 | Out-String")
        self.assertIn("\n  1.22.0/iiex_0.7.0.zip  ", out.stdout.replace("\\", "/"))

    def test_a_deep_clean_removes_the_playtest_and_sample_bundles(self):
        # Fails if clean -Deep leaves dist/Playtest or dist/Samples, or a plain clean removes either.
        bundles = [os.path.join(self.repo, "dist", name) for name in ("Playtest", "Samples")]
        for bundle in bundles:
            touch(os.path.join(bundle, "1.22.0", "exlib_0.8.4.zip"), "x")
        self.pwsh("Invoke-Clean @()")
        self.assertEqual(bundles, [b for b in bundles if os.path.isdir(b)])
        self.pwsh("Invoke-Clean @('-Deep')")
        self.assertEqual([], [b for b in bundles if os.path.exists(b)])

    def test_a_release_pack_refuses_a_mod_holding_the_setups_assembly(self):
        # Fails if only the dev tools assembly is refused.
        self.zip("exlib_0.8.4.zip", "exlib", "exlib.dll", "ExpandedLib.Setups.dll")
        threw, _ = self.pack()
        self.assertIn("exlib_0.8.4.zip: holds ExpandedLib.Setups.dll", threw or "")

    def test_a_release_pack_takes_the_developer_bundle_with_its_setups_assembly(self):
        # Fails if the bundle is refused for the setups assembly, or is let through with the dev tools one.
        self.zip("exlib-testing_0.8.4.zip", None, "ExpandedLib.Testing.dll", "ExpandedLib.Setups.dll")
        threw, _ = self.pack()
        self.assertIsNone(threw)
        self.zip("exlib-testing_0.8.4.zip", None, "ExpandedLib.DevTools.dll")
        threw, _ = self.pack()
        self.assertIn("exlib-testing_0.8.4.zip: holds ExpandedLib.DevTools.dll", threw or "")

    def test_a_release_pack_refuses_a_zip_that_is_the_dev_tools_mod(self):
        # Fails if a release pack's zips are not read, or their modid is not.
        self.zip("renamed_1.0.0.zip", "exlibdev")
        threw, _ = self.pack()
        self.assertIn("renamed_1.0.0.zip: is the mod exlibdev", threw or "")

    def test_a_release_pack_refuses_a_mod_holding_the_dev_tools_assembly(self):
        # Fails if only the modid is read.
        self.zip("exlib_0.8.4.zip", "exlib", "exlib.dll", "ExpandedLib.DevTools.dll")
        threw, _ = self.pack()
        self.assertIn("exlib_0.8.4.zip: holds ExpandedLib.DevTools.dll", threw or "")

    def test_a_playtest_pack_is_refused_without_a_live_mod_or_with_all(self):
        # Fails if either guard is dropped: the pack then reaches Cake.
        threw, cake = self.pack("-Playtest", "-All")
        self.assertIn("takes no -All", threw or "")
        self.assertEqual([], cake)
        self.manifest()
        threw, cake = self.pack("-Playtest")
        self.assertIn("'live'", threw or "")
        self.assertEqual([], cake)

    def test_a_sample_pack_takes_that_sample_alone_into_its_own_folder_and_records_nothing(self):
        # Fails if -Sample does not reach Cake, the zip lands in dist/Releases, or a shipped codes list is asked
        # for the version before it or written.
        self.manifest({"iiex": self.mod("iiex", "0.7.0-preview.3")}, shippedCodes=["codes.txt"],
                      samples={"bbm": self.sample("bbm", "1.0.0", iiex="0.7.0-preview.3")})
        self.codes("iiex 0.7.0-preview.1")
        self.zip("bbm_1.0.0.zip", "bbm")
        threw, cake = self.pack("-Sample", "BBM")
        self.assertIsNone(threw)
        self.assertEqual([f"|Release|--output={self.repo}/dist/Samples --sample=bbm"], cake)
        self.assertEqual("# iiex 0.7.0-preview.1\n", self.read("codes.txt"))

    def test_a_sample_dry_run_names_the_sample_alone(self):
        # Fails if the dry run lists the mods, or reaches Cake.
        self.manifest({"iiex": self.mod("iiex", "0.7.0")}, samples={"bbm": self.sample("bbm", "1.0.0")})
        out = self.pwsh("Invoke-Pack @('-Sample', 'bbm', '-DryRun'); \"cake: $($global:Cake.Count)\"")
        self.assertIn("packs: bbm 1.0.0\n", out.stdout, out.stderr)
        self.assertIn("cake: 0", out.stdout)

    def test_a_sample_pack_is_refused_for_no_such_sample_another_dependency_version_or_a_second_set(self):
        # Fails if any one guard is dropped: the pack then reaches Cake.
        self.manifest({"iiex": self.mod("iiex", "0.7.0")}, live={"path": "dev"},
                      samples={"bbm": self.sample("bbm", "1.0.0", iiex="0.6.0"), "ok": self.sample("ok", "1.0.0")})
        for argv, message in ((["-Sample", "*"], "names no sample *. Samples: bbm, ok"),
                              (["-Sample", "iiex"], "names no sample iiex"),
                              (["-Sample", "bbm"], "bbm depends on iiex 0.6.0, and this checkout's iiex is 0.7.0"),
                              (["-Sample", "ok", "-All"], "takes no -All"),
                              (["-Sample", "ok", "-Playtest"], "no -Playtest"),
                              (["-Sample"], "-Sample needs a value")):
            threw, cake = self.pack(*argv)
            self.assertIn(message, threw or "", argv)
            self.assertEqual([], cake, argv)

    def release(self, *argv):
        args = ", ".join("'" + a + "'" for a in argv)
        out = self.pwsh(f"Invoke-Release @({args})")
        return out.returncode, out.stdout

    def two_products(self, *tags, workflows=("release-lib.yml", "release-iiex.yml")):
        """A committed checkout of exlib 0.9.0 under lib/ and iiex 0.7.0 under mods/iiex, with those tags."""
        touch(os.path.join(self.repo, "lib", "src", "Lib.csproj"), "<Project />")
        touch(os.path.join(self.repo, "lib", "src", "modinfo.json"), '{"modid": "exlib", "version": "0.9.0"}')
        touch(os.path.join(self.repo, "lib", "CHANGELOG.md"), "## [0.9.0]\n")
        touch(os.path.join(self.repo, "lib", "history.txt"), "# exlib 0.9.0\n# iiex 0.7.0\n")
        history = ["lib/history.txt"]
        self.manifest({"exlib": {"path": "lib/src", "history": history},
                       "iiex": self.mod("iiex", "0.7.0", "0.7.0", history=history)})
        touch(os.path.join(self.repo, ".gitignore"), "dist/\n")
        for workflow in workflows:
            touch(os.path.join(self.repo, ".github", "workflows", workflow), "")
        git = ["git", "-C", self.repo, "-c", "user.name=t", "-c", "user.email=t@t", "-c", "commit.gpgSign=false",
               "-c", "tag.gpgSign=false"]
        for args in (["init", "-q"], ["add", "-A"], ["commit", "-q", "-m", "t"], *(["tag", t] for t in tags)):
            subprocess.run(git + list(args), check=True)

    def test_release_gives_each_mod_a_tag_of_its_own_number(self):
        # Fails if one mod's number tags both, the folder is not in the tag, or a named workflow is not looked up.
        self.two_products()
        code, text = self.release()
        self.assertEqual(0, code, text)
        self.assertIn('git tag -a lib/v0.9.0 -m "0.9.0"', text)
        self.assertIn('git tag -a iiex/v0.7.0 -m "0.7.0"', text)
        self.assertIn("git push origin lib/v0.9.0", text)
        self.assertIn("git push origin iiex/v0.7.0", text)
        self.assertIn(".github/workflows/release-lib.yml runs on a lib/v* tag.", text)
        self.assertIn(".github/workflows/release-iiex.yml runs on a iiex/v* tag.", text)

    def test_release_looks_for_the_zips_of_each_mod_at_its_own_number(self):
        # Fails if the zips are looked for at one number for all.
        self.two_products()
        self.zip("iiex_0.7.0.zip", "iiex", into=os.path.join(self.repo, "dist", "Releases", "1.22.0"))
        code, text = self.release()
        self.assertEqual(0, code, text)
        self.assertRegex(text, r"archives \(iiex\) +PASS +1 zip\(s\) for 0\.7\.0")
        self.assertRegex(text, r"archives \(exlib\) +WARN +nothing for 0\.9\.0")

    def test_release_says_when_no_workflow_takes_a_tag(self):
        # Fails if a workflow is named without looking for its file.
        self.two_products(workflows=["release-lib.yml"])
        code, text = self.release()
        self.assertEqual(0, code, text)
        self.assertIn("There is no .github/workflows/release-iiex.yml to publish a iiex/v* tag.", text)

    def test_release_tags_a_mod_whose_changelog_is_at_the_root_with_the_number_alone(self):
        # Fails if the repository's own folder name goes into the tag.
        touch(os.path.join(self.repo, "CHANGELOG.md"), "## [0.7.0]\n")
        entry = self.mod("iiex", "0.7.0", history=["history.txt"])
        os.remove(os.path.join(self.repo, "mods", "iiex", "CHANGELOG.md"))
        self.manifest({"iiex": entry})
        touch(os.path.join(self.repo, "history.txt"), "# iiex 0.7.0\n")
        subprocess.run(["git", "init", "-q", self.repo], check=True)
        _, text = self.release()
        self.assertRegex(text, r"tag v0\.7\.0 +PASS")

    def test_release_of_one_mod_prints_its_tag_alone(self):
        # Fails if -Mod does not narrow the tags.
        self.two_products()
        code, text = self.release("-Mod", "iiex")
        self.assertEqual(0, code, text)
        self.assertIn("Ready to tag iiex/v0.7.0.", text)
        self.assertNotIn("lib/v", text)

    def test_release_refuses_a_taken_tag_of_any_mod(self):
        # Fails if v<version> is looked for in place of <folder>/v<version>, or the first mod's tag alone is.
        self.two_products("iiex/v0.7.0")
        code, text = self.release()
        self.assertEqual(1, code, text)
        self.assertIn("already exists: iiex/v0.7.0", text)

    def test_release_refuses_one_version_for_two_mods(self):
        # Fails if -Version is given to every mod.
        self.two_products()
        out = self.pwsh("Invoke-Release @('-Version', '1.0.0')")
        self.assertIn("name it with -Mod", out.stdout + out.stderr)
        self.assertNotIn("Ready to tag", out.stdout)

    def test_release_refuses_a_dev_tools_zip_among_the_releases(self):
        # Fails if exmod release does not read dist/Releases for the dev tools.
        self.zip("exlibdev_0.8.4.zip", "exlibdev", into=os.path.join(self.repo, "dist", "Releases", "1.22.0"))
        subprocess.run(["git", "init", "-q", self.repo], check=True)
        code, text = self.release()
        self.assertEqual(1, code)
        self.assertIn("dist/Releases holds exlibdev_0.8.4.zip: is the mod exlibdev", text)

    def test_release_refuses_the_dev_tools_among_the_mods(self):
        # Fails if exmod release does not look at what exmod.json's mods name.
        self.manifest({"live": {"path": "dev"}})
        touch(os.path.join(self.repo, "dev", "Dev.csproj"), "<Project />")
        touch(os.path.join(self.repo, "dev", "modinfo.json"), '{"modid": "exlibdev", "version": "0.8.4"}')
        touch(os.path.join(self.repo, "CHANGELOG.md"), "## [0.8.4]\n")
        subprocess.run(["git", "init", "-q", self.repo], check=True)
        code, text = self.release()
        self.assertEqual(1, code)
        self.assertIn("exmod.json's mods name exlibdev", text)


@unittest.skipUnless(DOTNET, "needs dotnet")
class CakePackageTests(unittest.TestCase):
    def setUp(self):
        self.tmp = os.path.realpath(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp)
        with open(os.path.join(ROOT, "..", "..", "versions.json"), encoding="utf-8") as f:
            self.game = json.load(f)["game"]["series"][0] + ".0"
        mod = os.path.join(self.tmp, "mods", "a")
        touch(os.path.join(self.tmp, "exmod.json"), json.dumps({"mods": {"a": {"path": "mods/a"}}}))
        touch(os.path.join(mod, "A.csproj"), "<Project />")
        touch(os.path.join(mod, "modinfo.json"),
              '{"type": "code", "modid": "a", "name": "A", "version": "1.0.0", "dependencies": {"game": "%s"}}' % self.game)
        touch(os.path.join(mod, "bin", "Release", "Mods", "mod", "publish", "a.dll"), "x")
        touch(os.path.join(self.tmp, "LICENSE"), "licence")

    def packed(self):
        return os.path.join(self.tmp, "dist", "Releases", self.game, "a_1.0.0.zip")

    def package(self, target="Package", *extra, home=None):
        packages = os.environ.get("NUGET_PACKAGES", os.path.expanduser("~/.nuget/packages"))
        env = dict(os.environ, **({"HOME": home, "NUGET_PACKAGES": packages} if home else {}))
        return subprocess.run([DOTNET, "run", "--project", os.path.join(ROOT, "pack"), "--", "--repo", self.tmp,
                               "--target=" + target, "--exclusive", *extra], capture_output=True, text=True,
                              timeout=600, env=env)

    def samples(self, *names):
        """Adds built samples of those names to the manifest."""
        for name in names:
            folder = os.path.join(self.tmp, "samples", name)
            touch(os.path.join(folder, name + ".csproj"), "<Project />")
            touch(os.path.join(folder, "modinfo.json"),
                  '{"type": "code", "modid": "%s", "name": "S", "version": "1.0.0", "dependencies": {"game": "%s"}}'
                  % (name, self.game))
            touch(os.path.join(folder, "bin", "Release", "Mods", "mod", "publish", name + ".dll"), "x")
        manifest = os.path.join(self.tmp, "exmod.json")
        with open(manifest, encoding="utf-8") as f:
            content = json.load(f)
        content["samples"] = {name: {"path": "samples/" + name} for name in names}
        touch(manifest, json.dumps(content))
        touch(os.path.join(self.tmp, "NOTICE"), "notice")

    def test_a_sample_pack_holds_that_sample_alone(self):
        # Fails if the mods or the other samples are packed with it.
        self.samples("s", "other")
        out = self.package("Package", "--sample=s")
        self.assertEqual(0, out.returncode, out.stdout + out.stderr)
        folder = os.path.join(self.tmp, "dist", "Releases", self.game)
        self.assertEqual(["s_1.0.0.zip"], sorted(f for f in os.listdir(folder) if f.endswith(".zip")))
        out = self.package("Package", "--sample=a")
        self.assertIn("exmod.json: no sample a.", out.stdout + out.stderr)

    def test_a_sample_that_declares_releases_is_handed_to_the_trim(self):
        # Fails if a sample pack looks for exlib among what it packs: it then says it builds without exlib's
        # sources and leaves nothing out.
        self.samples("s")
        manifest = os.path.join(self.tmp, "exmod.json")
        with open(manifest, encoding="utf-8") as f:
            content = json.load(f)
        content["mods"]["exlib"] = {"path": "lib/src/ExpandedLib"}
        touch(manifest, json.dumps(content))
        touch(os.path.join(self.tmp, "samples", "s", "src", "S.cs"), '[assembly: ExShips("alpha")]\n')
        out = self.package("Package", "--sample=s")
        self.assertNotIn("not trimmed", out.stdout)
        self.assertIn("leaving out later releases failed", out.stdout + out.stderr)

    def test_a_mod_that_names_a_folder_of_this_machine_is_not_zipped(self):
        # Fails if a file kind, the user's home, a spelling of the path or the names of a pdb's sources is not
        # read, or a path that only ends like one of them is refused.
        touch(os.path.join(self.tmp, "NOTICE"), "notice")
        home = os.path.realpath(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, home)
        publish = os.path.join(self.tmp, "mods", "a", "bin", "Release", "Mods", "mod", "publish")
        for name, content, held in (
                ("a.dll", b"\x41" + self.tmp.encode() + b"/obj/a.pdb\0", self.tmp + "/obj/a.pdb"),
                ("a.dll", b"x" + (home + "/a").encode("utf-16-le") + b"\0\0", home + "/a"),
                ("a.dll", b"xx" + (home + "/a").encode("utf-16-le") + b"\0\0", home + "/a"),
                ("a.pdb", b'{"documents":{"' + self.tmp.encode() + b'/*":"u"}}', self.tmp + "/*"),
                (os.path.join("assets", "a", "b.json"), json.dumps({"k": home + "/c"}).encode(), home + "/c"),
                ("a.deps.json", home.replace("/", "\\\\").encode(), home.replace("/", "\\\\"))):
            with self.subTest(name=name, content=content):
                path = os.path.join(publish, name)
                before = open(path, "rb").read() if os.path.exists(path) else None
                os.makedirs(os.path.dirname(path), exist_ok=True)
                with open(path, "wb") as f:
                    f.write(content)
                out = self.package(home=home)
                self.assertNotEqual(0, out.returncode)
                self.assertIn(f"  {name}: {held}\n", out.stdout + out.stderr)
                self.assertFalse(os.path.exists(self.packed()))
                os.remove(path)
                if before is not None:
                    touch(path, before.decode())
        touch(os.path.join(publish, "assets", "a", "b.json"), json.dumps({"k": "textures" + home + "/c"}))
        out = self.package(home=home)
        self.assertEqual(0, out.returncode, out.stdout + out.stderr)

    def test_a_pdb_that_names_its_sources_in_full_is_not_zipped(self):
        # Fails if the source names of a pdb, which it stores in parts, are not read.
        touch(os.path.join(self.tmp, "NOTICE"), "notice")
        built = os.path.join(self.tmp, "built")
        touch(os.path.join(built, "S.cs"), "class S { int F() => 1; }")
        touch(os.path.join(built, "S.csproj"),
              '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework>'
              '<EnableSourceLink>false</EnableSourceLink></PropertyGroup></Project>')
        subprocess.run([DOTNET, "build", built, "-o", os.path.join(built, "out"), "-v:q"], check=True,
                       capture_output=True, timeout=300)
        pdb = os.path.join(built, "out", "S.pdb")
        with open(pdb, "rb") as f:
            self.assertNotIn(self.tmp.encode(), f.read())
        shutil.copy(pdb, os.path.join(self.tmp, "mods", "a", "bin", "Release", "Mods", "mod", "publish", "a.pdb"))
        out = self.package()
        self.assertNotEqual(0, out.returncode)
        self.assertIn(f"  a.pdb: {built}/S.cs\n", out.stdout + out.stderr)
        self.assertFalse(os.path.exists(self.packed()))

    def test_a_packed_zip_holds_the_notice(self):
        # Fails if NOTICE is not copied into the stage folder.
        touch(os.path.join(self.tmp, "NOTICE"), "notice")
        out = self.package()
        self.assertEqual(0, out.returncode, out.stdout + out.stderr)
        with zipfile.ZipFile(os.path.join(self.tmp, "dist", "Releases", self.game, "a_1.0.0.zip")) as z:
            self.assertIn("NOTICE.txt", z.namelist())

    def test_a_missing_notice_fails_the_pack(self):
        # Fails if NOTICE is copied only when the repository has one.
        out = self.package()
        self.assertNotEqual(0, out.returncode)
        self.assertIn("NOTICE", out.stdout + out.stderr)

    def test_the_developer_bundle_holds_every_assembly_the_harness_compiles_against(self):
        # Fails if an assembly, exlib's modinfo or assets, or the targets file that copies them is left out of the bundle.
        exlib = os.path.join(self.tmp, "lib", "src", "ExpandedLib")
        touch(os.path.join(self.tmp, "exmod.json"), json.dumps({"mods": {"exlib": {"path": "lib/src/ExpandedLib"}}}))
        touch(os.path.join(exlib, "ExpandedLib.csproj"), "<Project />")
        touch(os.path.join(exlib, "modinfo.json"),
              '{"type": "code", "modid": "exlib", "name": "E", "version": "1.0.0", "dependencies": {"game": "%s"}}' % self.game)
        built = {"ExpandedLib.Testing": ["ExpandedLib.Testing.dll", "ExpandedLib.Setups.dll"],
                 "ExpandedLib.Generators": [os.path.join("netstandard2.0", "ExpandedLib.Generators.dll")]}
        for project, files in built.items():
            folder = os.path.join(self.tmp, "lib", "src", project)
            touch(os.path.join(folder, project + ".csproj"),
                  '<Project><Target Name="Restore" /><Target Name="Build" /></Project>')
            for name in files:
                touch(os.path.join(folder, "bin", "Release", name), "x")
        for name in ("exlib.dll", "exlib.industry.dll"):
            touch(os.path.join(exlib, "bin", "Release", "Mods", "mod", "publish", name), "x")
        touch(os.path.join(exlib, "assets", "exlib", "lang", "en.json"), "{}")
        touch(os.path.join(self.tmp, "lib", "build", "ExpandedLib.Testing.targets"), "<Project />")
        touch(os.path.join(self.tmp, "NOTICE"), "notice")
        out = self.package("PackageTesting")
        self.assertEqual(0, out.returncode, out.stdout + out.stderr)
        with zipfile.ZipFile(os.path.join(self.tmp, "dist", "Releases", self.game, "exlib-testing_1.0.0.zip")) as z:
            for name in ("ExpandedLib.Testing.dll", "ExpandedLib.Setups.dll", "exlib.dll", "exlib.industry.dll",
                         "exlib/modinfo.json", "exlib/assets/exlib/lang/en.json", "build/ExpandedLib.Testing.targets"):
                self.assertIn(name, z.namelist())


@unittest.skipUnless(DOTNET, "needs dotnet")
class HarnessPackageTests(unittest.TestCase):
    def dotnet(self, *args):
        out = subprocess.run([DOTNET, *args, "-nodeReuse:false"], cwd=self.tmp, capture_output=True, text=True)
        self.assertEqual(0, out.returncode, out.stdout + out.stderr)
        return out.stdout

    def files(self, root):
        return {os.path.relpath(os.path.join(d, f), root) for d, _, names in os.walk(root) for f in names}

    def test_the_harness_package_puts_exlibs_assets_into_a_consumers_test_output(self):
        # Fails if the harness project packs no exlib folder or no targets file, or the targets file copies nothing.
        self.tmp = os.path.realpath(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp)
        src = os.path.join(ROOT, "..", "..", "lib", "src")
        project = os.path.join(src, "ExpandedLib.Testing", "ExpandedLib.Testing.csproj")
        package = os.path.join(self.tmp, "package")
        self.dotnet("restore", project, "-v:quiet")
        self.dotnet("pack", project, "--no-build", "-p:IncludeBuildOutput=false", "-p:IncludeSymbols=false", "-o", self.tmp)
        nupkg = next(f for f in os.listdir(self.tmp) if f.endswith(".nupkg"))
        with zipfile.ZipFile(os.path.join(self.tmp, nupkg)) as z:
            z.extractall(package)
        consumer = os.path.join(self.tmp, "consumer", "Consumer.csproj")
        touch(consumer, '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>'
                        '<Import Project="../package/build/ExpandedLib.Testing.targets" /></Project>')
        self.dotnet("build", consumer, "-o", os.path.join(self.tmp, "out"), "-v:quiet")
        assets = os.path.join(src, "ExpandedLib", "assets")
        self.assertIn(os.path.join("exlib", "lang", "en.json"), self.files(assets))
        self.assertEqual({"modinfo.json"} | {os.path.join("assets", f) for f in self.files(assets)},
                         self.files(os.path.join(self.tmp, "out", "exlib")))


if __name__ == "__main__":
    unittest.main()
