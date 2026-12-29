"""lane new, land, list and gc."""
import os
import unittest

from fixture import LaneCase, put


class NewLane(LaneCase):
    def test_new_branches_off_dev_with_the_installs_linked(self):
        tree = self.new_lane('a')
        self.assertEqual(tree, self.trees / 'vsex-a')
        self.assertEqual(self.head('a'), self.head())
        self.assertEqual((tree / '.game').resolve(), self.tmp / 'installs' / '.game')

    def test_a_linked_local_note_is_linked_into_the_lane(self):
        put(self.tmp / 'notes.md', 'rules\n')
        (self.main / 'RULES.local.md').symlink_to(self.tmp / 'notes.md')
        put(self.main / 'PLAIN.local.md', 'own\n')
        tree = self.new_lane('a')
        self.assertEqual(os.readlink(tree / 'RULES.local.md'), str(self.tmp / 'notes.md'))
        self.assertFalse((tree / 'PLAIN.local.md').exists())

    def test_the_work_folder_install_wins(self):
        (self.root / '.game').mkdir(parents=True)
        self.assertEqual((self.new_lane('a') / '.game').resolve(), self.root / '.game')

    def test_a_name_on_the_test_tree_list_is_refused(self):
        put(self.root / 'work' / 'master' / 'test-tree.txt', ' a  # merged\n')
        self.ok(self.lane('new', 'vsex', 'a'), 3)
        self.assertFalse((self.trees / 'vsex-a').exists())


class LandLane(LaneCase):
    def test_land_brings_the_lane_onto_a_moved_dev(self):
        tree = self.new_lane('a', b__txt='lane\n')
        self.commit(self.main, c__txt='dev\n')
        self.ok(self.lane('land', str(tree)))
        self.assertTrue((self.main / 'b.txt').exists() and (self.main / 'c.txt').exists())
        self.assertFalse(tree.exists())
        self.assertNotIn('a', self.git(self.main, 'branch', '--format=%(refname:short)').split())

    def test_a_dirty_lane_is_not_landed(self):
        tree = self.new_lane('a', b__txt='lane\n')
        put(tree / 'b.txt', 'edited\n')
        before = self.head()
        self.ok(self.lane('land', str(tree)), 1)
        self.assertEqual(self.head(), before)
        self.assertTrue(tree.exists())


class Gc(LaneCase):
    def test_only_merged_lanes_are_removed(self):
        merged, ahead, fresh, kept, dirty = (self.new_lane(n) for n in ('merged', 'ahead', 'fresh', 'kept', 'dirty'))
        for tree in (merged, kept, dirty):
            self.commit(tree, **{f'{tree.name}__txt': 'x\n'})
            self.git(self.main, 'merge', '-q', '--no-edit', self.git(tree, 'rev-parse', 'HEAD'))
        self.commit(ahead, ahead__txt='x\n')
        put(dirty / 'a.txt', 'edited\n')
        out = self.ok(self.lane('gc', '--keep', 'vsex-kept'))
        self.assertIn(f'remove {merged} merged merged', out)
        self.assertTrue(merged.exists())
        self.ok(self.lane('gc', '--apply', '--keep', 'vsex-kept'))
        self.assertEqual([t.exists() for t in (merged, ahead, fresh, kept, dirty)], [False, True, True, True, True])
        self.assertEqual(self.ok(self.lane('list')).split(), sorted(map(str, (ahead, dirty, fresh, kept))))


if __name__ == '__main__':
    unittest.main()
