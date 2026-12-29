"""Tests for `exmod asset` in exmod/shapes.ps1, run through pwsh with `dotnet` and the tool's dll stubbed;
skipped when no pwsh is found. Each test names the mutation it fails under."""

import os
import shutil
import subprocess
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from exmod_harness import PWSH, exmod_env, exmod_script, touch  # noqa: E402


@unittest.skipUnless(PWSH, "pwsh not found")
class AssetCommandTests(unittest.TestCase):
    def setUp(self):
        self.tmp = os.path.realpath(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.tmp)
        self.repo = os.path.join(self.tmp, "repo")
        touch(os.path.join(self.repo, "exmod.json"), "{}")

    def test_asset_passes_its_arguments_on_and_exits_with_the_tools_code(self):
        # Fails if the command exits 0 whatever the tool returns, or drops the verb or an argument.
        script = exmod_script("""
function Get-ExlibShapesRunDll { 'tool.dll' }
function Resolve-GameInstall { 'game' }
function dotnet { Write-Host ($args -join '|'); $global:LASTEXITCODE = 2 }
$asset = Resolve-ExmodCommand 'asset'
& $asset.Action @('lang', 'set', 'k', '--en', 'A b', '--dry-run')""")
        env = exmod_env(os.path.join(self.tmp, "local"), TEST_REPO=self.repo)
        out = subprocess.run([PWSH, "-NoProfile", "-NonInteractive", "-Command", script],
                             env=env, capture_output=True, text=True)
        self.assertEqual(2, out.returncode, out.stdout + out.stderr)
        self.assertIn("tool.dll|asset|lang|set|k|--en|A b|--dry-run", out.stdout)


if __name__ == "__main__":
    unittest.main()
