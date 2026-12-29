"""Tests for the two mod sets a run command loads: the default (the manifest's mods) and, under -Samples, the samples
with the mods they depend on. Run through pwsh ($PWSH, PATH, or the nearest .dotnet/tools above the checkout) with
exmod_harness's prelude; skipped when no pwsh is found."""

import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from exmod_harness import PWSH, exmod_env, exmod_script, touch  # noqa: E402

# mid depends on base, the sample on mid and on an outside mod; top stands apart.
MODS = {"base": {}, "mid": {"base": "1.0.0"}, "top": {"base": "1.0.0"}}
SAMPLES = {"demo": {"mid": "1.0.0", "outside": "2.0.0"}}

COMMON = r"""
function Resolve-OneDependency([string]$Id, [string]$Floor, [string]$Configuration) {
  [pscustomobject]@{ Id = $Id; Path = (Join-Path $env:TEST_REPO "dep/$Id") }
}
function Names($dirs) { @($dirs | ForEach-Object { (Get-Content (Join-Path $_ 'modinfo.json') -Raw | ConvertFrom-Json).modid }) -join ',' }
"""

# A server is a record of the mods it got and a log: the lines the real judge reads, with an error when the server
# holds the mod $env:TEST_BAD.
SERVERS = r"""
function Resolve-SmokeServer([string]$version) { return 'server' }
function New-ScratchServer([string]$Tag, [string[]]$ModDirs) {
  $names = Names $ModDirs
  Write-Host "new: $names"
  $log = Join-Path $env:TEST_REPO "$($names.Replace(',', '-')).log"
  $text = '1 check(s) run, 0 error(s) found.'
  if ($env:TEST_BAD -and $names.Split(',') -contains $env:TEST_BAD) { $text += "`n[Error] bad" }
  Set-Content $log $text
  return [pscustomobject]@{ Root = $env:TEST_REPO; Log = $log; Proc = $null; Port = $null; Names = $names }
}
function Start-ScratchServer($Server, [string]$ServerDir, [int]$Port, [bool]$Quiet = $false) {
  $Server.Proc = [pscustomobject]@{ StandardInput = [System.IO.StringWriter]::new() }
  Write-Host "start: $($Server.Names) $Port quiet=$Quiet"
}
function Wait-ScratchServer($Server, [int]$Timeout) { Write-Host "wait: $($Server.Names)" }
function Stop-ScratchServer($Server) { Write-Host "stop: $($Server.Names)" }
function Remove-ScratchServer($Server) { Write-Host "removed: $($Server.Names)" }
function Lock-ExmodMemory([double]$Gb, [string]$Label) { Write-Host "memory: $Gb $Label" }
function Unlock-ExmodMemory { }
try { Invoke-Smoke @(__ARGS__); Write-Host 'passed' }
catch { Write-Host "threw: $($_.Exception.Message)" }
"""


@unittest.skipUnless(PWSH, "pwsh not found")
class ModSetTests(unittest.TestCase):
    def setUp(self):
        self.tmp = os.path.realpath(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp)
        self.repo = os.path.join(self.tmp, "repo")
        manifest = {"mods": {m: {"path": f"mods/{m}"} for m in MODS},
                    "samples": {s: {"path": f"samples/{s}"} for s in SAMPLES}}
        touch(os.path.join(self.repo, "exmod.json"), json.dumps(manifest))
        for folder, entries in (("mods", MODS), ("samples", SAMPLES)):
            for name, deps in entries.items():
                src = os.path.join(self.repo, folder, name, "src")
                info = json.dumps({"modid": name, "dependencies": {"game": "1.22.0", **deps}})
                touch(os.path.join(src, f"{name}.csproj"), "<Project />")
                touch(os.path.join(src, "modinfo.json"), info)
                touch(os.path.join(src, "bin/Debug/Mods/mod/modinfo.json"), info)
        for name in ("outside",):
            touch(os.path.join(self.repo, "dep", name, "modinfo.json"), json.dumps({"modid": name}))

    def run_body(self, body, **env):
        done = subprocess.run([PWSH, "-NoProfile", "-NonInteractive", "-Command", exmod_script(COMMON + body)],
                              env=exmod_env(os.path.join(self.tmp, "local"), TEST_REPO=self.repo,
                                            EXMOD_PORTS_DIR=os.path.join(self.tmp, "ports"), **env),
                              capture_output=True, text=True)
        return done.stdout.splitlines()

    def test_the_default_scratch_mods_leave_the_samples_and_their_dependencies_out(self):
        # Fails if the default set holds a sample, or an outside mod only a sample names.
        self.assertEqual(["base,mid,top"], self.run_body("Write-Host (Names (Get-ScratchDefaultModDirs))"))

    def test_the_sample_set_takes_the_mods_the_samples_depend_on_through_each_other(self):
        # Fails if -Samples takes every mod, only the direct dependency, or no outside dependency.
        self.assertEqual(["base,mid,demo,outside"], self.run_body("Write-Host (Names (Get-ScratchDefaultModDirs -Samples))"))

    def test_the_scenario_default_mods_of_the_sample_set_beside_a_given_exlib(self):
        # Fails if -Samples is dropped on the branch with a given exlib folder.
        body = r"""Write-Host ((Get-ScenarioDefaultModDirs '/given' -Samples) -join '|').Replace($env:TEST_REPO, '')"""
        self.assertEqual(["/mods/base/src/bin/Debug/Mods/mod|/mods/mid/src/bin/Debug/Mods/mod|"
                          "/samples/demo/src/bin/Debug/Mods/mod|/dep/outside|/given"], self.run_body(body))

    def staged(self, args):
        body = ("function Invoke-Build { }; "
                f"Invoke-Stage @('-Dest', (Join-Path $env:TEST_REPO 'out'){args}) 6>$null; "
                "Write-Host ((Get-ChildItem (Join-Path $env:TEST_REPO 'out') -Name | Sort-Object) -join ',')")
        return self.run_body(body)

    def test_stage_takes_the_default_set(self):
        # Fails if stage takes the samples without -Samples.
        self.assertEqual(["base,mid,top"], self.staged(""))

    def test_stage_takes_the_sample_set_under_samples(self):
        # Fails if stage drops -Samples or reads it as a <name>=<src> pair.
        self.assertEqual(["base,demo,mid,outside"], self.staged(", '-Samples'"))

    def test_a_client_dry_run_names_the_mods_of_its_set(self):
        # Fails if a dry run prints no mod line, or -Samples does not reach it.
        stubs = ("function Find-UsableGameInstall { '/game' }; function Resolve-DotnetHost { 'dotnet' }; "
                 "function Reset-DevConfig { }; ")
        for flags, want in (("", ["base", "mid", "top"]), (", '-Samples'", ["base", "mid", "demo"])):
            lines = self.run_body(stubs + f"Invoke-Client @('-Linux', '-DryRun'{flags})")
            self.assertEqual(want, [line[5:] for line in lines if line.startswith("mod: ")], lines)

    def test_a_client_dry_run_with_mods_names_those_instead(self):
        # Fails if -Mods is left out of the mod lines.
        stubs = ("function Find-UsableGameInstall { '/game' }; function Resolve-DotnetHost { 'dotnet' }; "
                 "function Reset-DevConfig { }; ")
        lines = self.run_body(stubs + "Invoke-Client @('-Linux', '-DryRun', '-Mods', 'a,b')")
        self.assertEqual(["mod: a", "mod: b"], [line for line in lines if line.startswith("mod: ")], lines)

    def live(self, built=True):
        """Gives the repository a `live` key naming a mod of modid devlive, its output folder there when
        `built`."""
        path = os.path.join(self.repo, "exmod.json")
        with open(path) as f:
            manifest = json.load(f)
        manifest["live"] = {"path": "live"}
        touch(path, json.dumps(manifest))
        info = json.dumps({"modid": "devlive"})
        touch(os.path.join(self.repo, "live", "devlive.csproj"), "<Project />")
        touch(os.path.join(self.repo, "live", "modinfo.json"), info)
        if built:
            touch(os.path.join(self.repo, "live/bin/Debug/Mods/mod/modinfo.json"), info)

    def test_stage_takes_the_live_mod_beside_the_set(self):
        # Fails if stage leaves the manifest's live mod out, with or without -Samples.
        self.live()
        body = ("function Invoke-Build { }; function Resolve-DotnetHost { 'fake' }; "
                "function fake { $global:LASTEXITCODE = 0 }; "
                "Invoke-Stage @('-Dest', (Join-Path $env:TEST_REPO 'out')) 6>$null; "
                "Write-Host ((Get-ChildItem (Join-Path $env:TEST_REPO 'out') -Name | Sort-Object) -join ',')")
        self.assertEqual("base,devlive,mid,top", self.run_body(body)[-1])
        self.assertEqual("base,demo,devlive,mid,outside", self.run_body(body.replace("'out')) 6>", "'out'), '-Samples') 6>"))[-1])

    def test_a_run_builds_the_live_project_for_its_series(self):
        # Fails if the live project is not built, or is built under -NoBuild.
        self.live()
        stubs = ("function Invoke-Build { }; function Resolve-DotnetHost { 'fake' }; "
                 "function fake { Write-Host \"fake: $($args -join ' ')\"; $global:LASTEXITCODE = 0 }; ")
        lines = self.run_body(stubs + "$null = Get-RunModDirs $CurrentGameVersion 'Debug'")
        built = [line for line in lines if line.startswith("fake: ")]
        self.assertEqual(1, len(built), lines)
        self.assertIn(os.path.join(self.repo, "live", "devlive.csproj"), built[0])
        lines = self.run_body(stubs + "$null = Get-RunModDirs $CurrentGameVersion 'Debug' -NoBuild")
        self.assertFalse([line for line in lines if line.startswith("fake: ")], lines)

    def test_an_unbuilt_live_mod_stops_a_run_without_a_build(self):
        # Fails if -NoBuild stages past a live mod that has no output.
        self.live(built=False)
        lines = self.run_body("try { $null = Get-RunModDirs $CurrentGameVersion 'Debug' -NoBuild } "
                              "catch { Write-Host $_.Exception.Message }")
        self.assertIn("devlive", " ".join(lines))

    def test_an_older_series_takes_no_live_mod(self):
        # Fails if the live mod, which targets the current series alone, joins another series.
        self.live()
        self.assertEqual(["none"], self.run_body("if (-not (Get-RunLiveProject '0.1')) { Write-Host 'none' }"))

    def test_a_client_dry_run_names_the_live_mod_and_its_switch(self):
        # Fails if the dry run leaves the live mod out of its mod lines or prints no switch.
        self.live()
        stubs = ("function Find-UsableGameInstall { '/game' }; function Resolve-DotnetHost { 'dotnet' }; "
                 "function Reset-DevConfig { }; ")
        lines = self.run_body(stubs + "Invoke-Client @('-Linux', '-DryRun')")
        self.assertEqual(["base", "mid", "top", "devlive"], [line[5:] for line in lines if line.startswith("mod: ")], lines)
        self.assertIn("env: EXMOD_LIVE=1", lines)

    def test_a_client_launch_carries_the_switch(self):
        # Fails if the real launch does not set the switch in its environment.
        stubs = ("function Find-UsableGameInstall { '/game' }; function Resolve-DotnetHost { 'fake' }; "
                 "function fake { Write-Host \"switch: $env:EXMOD_LIVE\" }; function Publish-RunMods { 'mods' }; "
                 "function Reset-DevConfig { }; function Initialize-ClientSettings { }; ")
        self.assertIn("switch: 1", self.run_body(stubs + "Invoke-Client @('-Linux', '-NoBuild')", EXMOD_LIVE=""))

    def test_a_dedicated_server_carries_the_switch(self):
        # Fails if `server` starts the game without the switch.
        stubs = ("function Resolve-SmokeServer { '/server' }; function Publish-RunMods { 'mods' }; "
                 "function Reset-DevConfig { }; "
                 "function dotnet { Write-Host \"switch: $env:EXMOD_LIVE\"; $global:LASTEXITCODE = 0 }; ")
        self.assertIn("switch: 1", self.run_body(stubs + "Invoke-Server @('-NoBuild')", EXMOD_LIVE=""))

    def test_a_scratch_server_carries_the_switch(self):
        # Fails if Start-ScratchServer starts the server without the switch.
        body = ("$s = [pscustomobject]@{ Data = 'd'; Mods = 'm'; Port = $null; Proc = $null }; "
                "Start-ScratchServer $s $env:TEST_REPO 1 $true; "
                "Write-Host \"switch: $($s.Proc.StartInfo.Environment['EXMOD_LIVE'])\"; $s.Proc.Kill()")
        self.assertEqual(["switch: 1"], self.run_body(body, EXMOD_LIVE=""))

    def test_server_stages_the_sample_set_under_samples(self):
        # Fails if server drops -Samples.
        stubs = ("function Resolve-SmokeServer { '/server' }; function Invoke-Build { }; function Reset-DevConfig { }; "
                 "function Publish-ModDirs($ModDirs) { Write-Host \"staged: $(Names $ModDirs)\" }; function dotnet { }; ")
        lines = self.run_body(stubs + "Invoke-Server @('-Samples')")
        self.assertIn("staged: base,mid,demo,outside", lines)

    def smoke(self, args="", bad=""):
        return self.run_body(SERVERS.replace("__ARGS__", args), TEST_BAD=bad)

    def marks(self, lines):
        return [line for line in lines if line.split(":")[0] in ("new", "start", "wait", "stop", "passed", "threw")]

    def test_smoke_boots_both_sets_side_by_side_on_two_ports(self):
        # Fails if a set is missing, or one server is waited on before the other is started.
        lines = self.smoke()
        marks = self.marks(lines)
        self.assertEqual(["new: base,mid,top", "new: base,mid,demo,outside"], marks[:2], lines)
        starts = [line.split() for line in marks[2:4]]
        self.assertEqual([["start:", "base,mid,top", "quiet=True"], ["start:", "base,mid,demo,outside", "quiet=True"]],
                         [[s[0], s[1], s[3]] for s in starts], lines)
        self.assertNotEqual(starts[0][2], starts[1][2], lines)
        self.assertEqual(["wait: base,mid,top", "stop: base,mid,top", "wait: base,mid,demo,outside",
                          "stop: base,mid,demo,outside", "passed"], marks[4:], lines)
        self.assertIn("memory: 8 smoke x2", lines)
        self.assertEqual(2, len([line for line in lines if line.startswith("removed: ")]), lines)

    def test_smoke_fails_on_the_default_set_and_still_boots_the_other(self):
        # Fails if the first set's failure is dropped or ends the run before the second.
        lines = self.smoke(bad="top")
        self.assertIn("stop: base,mid,demo,outside", lines)
        self.assertEqual("threw: Smoke failed: default set: the server log holds [Error] or [Fatal] line(s).",
                         self.marks(lines)[-1], lines)

    def test_smoke_fails_on_the_sample_set(self):
        # Fails if only the default set is judged.
        lines = self.smoke(bad="demo")
        self.assertEqual("threw: Smoke failed: samples set: the server log holds [Error] or [Fatal] line(s).",
                         self.marks(lines)[-1], lines)

    def test_smoke_under_samples_boots_that_set_alone(self):
        # Fails if -Samples still boots the default set.
        marks = self.marks(self.smoke("'-Samples'"))
        self.assertEqual(["new: base,mid,demo,outside"], [m for m in marks if m.startswith("new:")])
        self.assertEqual("passed", marks[-1])

    def test_smoke_with_mods_boots_one_server_on_them(self):
        # Fails if -Mods still boots the sets.
        lines = self.smoke("'-Mods', 'mods/top/src/bin/Debug/Mods/mod'")
        self.assertEqual(["new: top"], [line for line in lines if line.startswith("new:")], lines)
        self.assertIn("memory: 4 smoke", lines)

    def test_scenario_hands_samples_to_its_default_mods(self):
        # Fails if Invoke-Scenario does not pass -Samples on.
        body = r"""
function Get-ScenarioSources { @([pscustomobject]@{ Dir = $env:TEST_REPO; ModId = 'exlib' }) }
function Get-ScenarioNames { @('exlib/sample') }
function Build-ScenarioExlibMod { $null }
function Build-ScenarioLiveMod { 'live' }
function Resolve-SmokeServer { 'server' }
function Get-ScenarioDefaultModDirs([string]$ExlibDir, [switch]$Samples) { Write-Host "samples: $Samples"; throw 'stop' }
foreach ($argv in @(), @('-Samples')) { try { Invoke-Scenario $argv } catch { } }
"""
        lines = self.run_body(body)
        self.assertEqual(["samples: False", "samples: True"], [line for line in lines if line.startswith("samples:")])

    def test_worlds_takes_the_sample_set_under_samples(self):
        # Fails if worlds drops -Samples from its mod lookup or from the -DryRun line.
        body = r"""
function Get-WorldSaves { @() }
function Build-ScenarioLiveMod { 'live' }
function Resolve-SmokeServer { 'server' }
function Get-ScratchDefaultModDirs([switch]$Samples) { Write-Host "samples: $Samples" }
foreach ($argv in @(), @('-Samples')) { Invoke-Worlds $argv; Invoke-Worlds (@($argv) + '-DryRun') }
"""
        lines = self.run_body(body)
        self.assertEqual(["samples: False", "mods: the built mods, and the live mod",
                          "samples: True", "mods: the sample set, and the live mod"],
                         [line for line in lines if line.startswith(("samples:", "mods:"))], lines)


if __name__ == "__main__":
    unittest.main()
