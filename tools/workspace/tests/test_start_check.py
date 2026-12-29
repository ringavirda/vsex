"""start-check."""
import unittest

from fixture import LaneCase, put

DLL = 'mods/iiex/tests/bin/Debug/net10.0/IronIndustryExpanded.Tests.dll'


class StartCheck(LaneCase):
    def check(self, **env):
        return self.run_script('start-check', str(self.main), START_CHECK_MEMORY_GB='100', **env)

    def test_every_host_runs_without_writing_recordings(self):
        put(self.main / DLL, '')
        out = self.ok(self.check(EX_WRITE_SETUPS='1'))
        hosts = [l for l in self.calls() if l.startswith('dotnet|')]
        self.assertEqual(len(hosts), 7)
        for line in hosts:
            self.assertTrue(line.endswith('|parked=/dev/null|write=|recordings=1'), line)
        self.assertIn('start-check: green, 7 hosts', out)

    def test_a_failed_test_or_a_host_without_one_is_red(self):
        put(self.main / DLL, '')
        script = self.main / 'tools' / 'workspace' / 'start-check'
        text = script.read_text()
        for setup, said in (('broken', '  it broke'), ('absent', 'red absent: no test')):
            with self.subTest(setup):
                script.write_text(text.replace("'play-power'", f"'{setup}'"))
                self.assertIn(said, self.ok(self.check(), 1))

    def test_a_tree_without_built_tests_is_refused(self):
        self.ok(self.check(), 3)


if __name__ == '__main__':
    unittest.main()
