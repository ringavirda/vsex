"""The parts of tools/ci/test-part.sh against the matrix that runs them."""

import json
import os
import re
import subprocess
import unittest

TREE = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
SCRIPT = os.path.join(TREE, "tools", "ci", "test-part.sh")
# The mods whose tests are one part.
SMALL = ["bbm", "ppex", "smex"]


class TestParts(unittest.TestCase):
    def test_the_matrix_runs_every_part_of_the_script(self):
        # Fails when a part is dropped from the matrix or named there alone: its tests would run nowhere.
        with open(SCRIPT, encoding="utf-8") as f:
            parts = re.findall(r"'([^']+)'", re.search(r"^parts=\((.*)\)$", f.read(), re.M).group(1))
        self.assertEqual(parts + ["rest", *SMALL], self.listed(""))
        with open(os.path.join(TREE, ".github", "workflows", "mods-tests.yml"), encoding="utf-8") as f:
            text = f.read()
        self.assertIn('test-part.sh --list "$MOD"', text)
        self.assertIn("part: ${{ fromJSON(needs.parts.outputs.parts) }}", text)

    def test_a_release_runs_the_parts_of_its_own_mod_alone(self):
        # Fails when a mod's list takes a part of another, or a release workflow names no mod or another's.
        for mod in SMALL:
            self.assertEqual([mod], self.listed(mod))
        self.assertEqual([p for p in self.listed("") if p not in SMALL], self.listed("iiex"))
        for mod in ("iiex", *SMALL):
            with open(os.path.join(TREE, ".github", "workflows", f"release-{mod}.yml"), encoding="utf-8") as f:
                text = f.read()
            self.assertIn(f"      mod: {mod}\n", text)
            self.assertIn(f"pack -Mod {mod}\n", text)
            self.assertIn(f"/{mod}_*.zip dist/assets/", text)
            self.assertIn(f"- '{mod}/v*'\n", text)
            for other in {"iiex", *SMALL} - {mod}:
                self.assertNotIn(other, text)

    def test_the_part_of_a_small_mod_takes_its_own_assembly(self):
        # Fails when a part's filter or assembly is another mod's, or names a test project that is not there.
        for mod in SMALL:
            out = subprocess.run(["bash", SCRIPT, mod], capture_output=True, text=True, check=True).stdout
            name = re.search(r"^assemblies=(\w+)\\\.Tests$", out, re.M).group(1)
            self.assertIn(f"filter=FullyQualifiedName~{name}.\n", out)
            self.assertTrue(os.path.exists(os.path.join(TREE, "mods", mod, "tests", f"{name}.Tests.csproj")))

    def test_an_unknown_mod_has_no_parts(self):
        # Fails when a misspelt mod lists nothing, or every part, and passes.
        r = subprocess.run(["bash", SCRIPT, "--list", "nope"], capture_output=True, text=True)
        self.assertEqual((2, ""), (r.returncode, r.stdout))

    def listed(self, mod):
        out = subprocess.run(["bash", SCRIPT, "--list", mod], capture_output=True, text=True, check=True).stdout
        return json.loads(out.removeprefix("parts="))

    def test_an_unknown_part_fails(self):
        # Fails when the script prints an empty or a whole filter for a name it does not know.
        r = subprocess.run(["bash", SCRIPT, "nope"], capture_output=True, text=True)
        self.assertEqual((2, ""), (r.returncode, r.stdout))


if __name__ == "__main__":
    unittest.main()
