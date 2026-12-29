"""Tests for wrappers/exmod.sh: which tools checkout it hands to pwsh. Each case builds a temporary repository holding
the launcher, with a stub pwsh that prints its argv."""

import os
import shutil
import stat
import subprocess
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from exmod_harness import ROOT, touch  # noqa: E402

PWSH_STUB = "#!/usr/bin/env bash\nprintf '%s\\n' \"$@\"\n"


@unittest.skipUnless(shutil.which("bash"), "needs bash")
class ToolsRung(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)
        self.base = os.path.realpath(self.dir.name)
        self.repo = os.path.join(self.base, "ws", "starter")
        os.makedirs(os.path.join(self.repo, "scripts"))
        shutil.copy(os.path.join(ROOT, "wrappers", "exmod.sh"), os.path.join(self.repo, "scripts", "exmod.sh"))
        touch(os.path.join(self.repo, "exmod.json"), "{}")
        self.pwsh = os.path.join(self.base, "pwsh")
        touch(self.pwsh, PWSH_STUB)
        os.chmod(self.pwsh, os.stat(self.pwsh).st_mode | stat.S_IEXEC)

    def launch(self, **extra):
        env = {k: v for k, v in os.environ.items() if k != "EXTOOLS_HOME"}
        return subprocess.run(["bash", os.path.join(self.repo, "scripts", "exmod.sh"), "arg"],
                              env={**env, "PWSH": self.pwsh, **extra}, capture_output=True, text=True)

    def test_extools_home_names_the_tools_checkout(self):
        """Fails when the launcher ignores EXTOOLS_HOME."""
        tools = os.path.join(self.base, "named")
        touch(os.path.join(tools, "exmod.ps1"))
        done = self.launch(EXTOOLS_HOME=tools)
        self.assertEqual(done.returncode, 0, done.stderr)
        self.assertIn(os.path.join(tools, "exmod.ps1"), done.stdout.split("\n"))
        self.assertIn(self.repo, done.stdout.split("\n"))

    def test_a_checkout_beside_the_repository_is_not_looked_for(self):
        """Fails when the launcher takes an extools folder beside the repository."""
        touch(os.path.join(self.base, "ws", "extools", "exmod.ps1"))
        done = self.launch()
        self.assertEqual(done.returncode, 1, done.stdout)
        self.assertIn("no tools checkout found", done.stderr)


if __name__ == "__main__":
    unittest.main()
