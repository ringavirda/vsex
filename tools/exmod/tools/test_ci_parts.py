"""The parts of tools/ci/test-part.sh against the matrix that runs them."""

import os
import re
import subprocess
import unittest

TREE = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
SCRIPT = os.path.join(TREE, "tools", "ci", "test-part.sh")


class TestParts(unittest.TestCase):
    def test_the_matrix_runs_every_part_of_the_script(self):
        # Fails when a part is dropped from the matrix or named there alone: its tests would run nowhere.
        with open(SCRIPT, encoding="utf-8") as f:
            parts = re.findall(r"'([^']+)'", re.search(r"^parts=\((.*)\)$", f.read(), re.M).group(1))
        with open(os.path.join(TREE, ".github", "workflows", "mods-tests.yml"), encoding="utf-8") as f:
            matrix = [p.strip() for p in re.search(r"^\s+part: \[(.*)\]$", f.read(), re.M).group(1).split(",")]
        self.assertEqual(parts + ["rest", "bbm"], matrix)

    def test_an_unknown_part_fails(self):
        # Fails when the script prints an empty or a whole filter for a name it does not know.
        r = subprocess.run(["bash", SCRIPT, "nope"], capture_output=True, text=True)
        self.assertEqual((2, ""), (r.returncode, r.stdout))


if __name__ == "__main__":
    unittest.main()
