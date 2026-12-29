"""lane test-tree."""
import unittest

from fixture import LaneCase, put


class TestTree(LaneCase):
    def setUp(self):
        super().setUp()
        self.int = self.new_lane('int')
        self.tree = self.trees / 'vsex-test'

    def listed(self, *branches):
        put(self.root / 'work' / 'master' / 'test-tree.txt', ''.join(f'{b}  # lane\n' for b in branches))

    def test_the_listed_lanes_are_built_on_int(self):
        self.new_lane('a', b__txt='x\n')
        self.new_lane('b', c__txt='x\n')
        self.listed('a', 'b')
        self.ok(self.lane('test-tree'))
        self.assertTrue((self.tree / 'b.txt').exists() and (self.tree / 'c.txt').exists())
        self.assertTrue((self.tree / '.game').is_symlink())
        self.assertIn('vsex-test\tbuild -Tests\tlock=.vsex-build.lock\t', self.calls()[-1])

    def test_a_red_build_keeps_the_last_green_tree(self):
        self.new_lane('a', b__txt='x\n')
        self.listed('a')
        self.ok(self.lane('test-tree'))
        green = self.git(self.tree, 'rev-parse', 'HEAD')
        self.new_lane('b', c__txt='x\n')
        self.listed('a', 'b')
        self.ok(self.lane('test-tree', RED_STEP='build -Tests'), 1)
        self.assertEqual(self.git(self.tree, 'rev-parse', 'HEAD'), green)

    def test_a_conflict_names_the_other_lane_and_try_builds_nothing(self):
        self.new_lane('a', a__txt='a\n')
        self.new_lane('b', a__txt='b\n')
        self.listed('a')
        self.assertIn('try: clean', self.ok(self.lane('test-tree', '--try')))
        p = self.lane('test-tree', '--try', 'b')
        self.assertIn('try: conflict', self.ok(p, 1))
        self.assertIn('b conflicts with a: a.txt', p.stderr)
        self.assertEqual(self.calls('vsex-test'), [])
        self.assertFalse(self.tree.exists())

    def test_public_api_lines_of_both_lanes_are_kept(self):
        self.commit(self.int, PublicAPI__Unshipped__txt='base\n')
        for name in ('a', 'b'):
            tree = self.new_lane(name)
            self.git(tree, 'merge', '-q', 'int')
            self.commit(tree, PublicAPI__Unshipped__txt=f'base\n{name}\n')
        self.listed('a', 'b')
        self.ok(self.lane('test-tree'))
        lines = (self.tree / 'PublicAPI.Unshipped.txt').read_text().split()
        self.assertEqual(sorted(lines), ['a', 'b', 'base'])


if __name__ == '__main__':
    unittest.main()
