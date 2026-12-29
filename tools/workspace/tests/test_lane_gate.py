"""lane close, merge-int, park, unpark and gate."""
import json
import re
import unittest

from fixture import LaneCase, put


GENERATOR = '''import pathlib, sys
(pathlib.Path(sys.argv[2]) / 'made.json').write_text('{}')
'''


class Int(LaneCase):
    def setUp(self):
        super().setUp()
        self.int = self.new_lane('int')
        self.first = self.head('int')

    def holds(self, *names):
        return [(self.int / n).exists() for n in names]


class Close(Int):
    def record(self, branch):
        return json.loads((self.tmp / 'closing' / f'vsex-{branch}.json').read_text())

    def test_the_lane_is_checked_and_its_record_written(self):
        tree = self.new_lane('a', **{'lib/tests/FooTests__cs': 'public class FooTests {}\n'})
        self.ok(self.lane('close', str(tree)))
        calls = self.calls('vsex-a')
        self.assertEqual([c.split()[0] for c in calls], ['format', 'build', 'test', 'test', 'smoke'])
        self.assertIn('FullyQualifiedName~GuardA|FullyQualifiedName~.FooTests.', calls[2])
        self.assertEqual(calls[3], f'test -NoBuild -Affected -Base {self.first}')
        self.assertEqual((self.record('a')['head'], self.record('a')['exit']), (self.head('a'), 0))

    def test_a_red_close_is_recorded_and_the_lane_cannot_land(self):
        tree = self.new_lane('a', red__txt='x\n')
        self.ok(self.lane('close', str(tree)), 1)
        self.assertEqual(self.record('a')['exit'], 1)
        self.ok(self.lane('merge-int', 'a'), 3)
        self.assertEqual(self.head('int'), self.first)

    def test_light_needs_a_row_for_each_changed_setup_that_is_not_parked(self):
        setups = 'mods/iiex/tests/live/setups'
        tree = self.new_lane('a', **{f'{setups}/one__json': '{}', f'{setups}/two__json': '{}'})
        self.ok(self.lane('park', 'belts', 'sec-a', 'two'))
        p = self.lane('close', str(tree), '--light', '--filter', 'FullyQualifiedName~X')
        self.ok(p, 3)
        self.assertIn('no row of one;', p.stderr)
        self.assertEqual(self.calls('vsex-a'), [])
        self.ok(self.lane('close', str(tree), '--light', '--filter', 'DisplayName~row: one\\)'))
        self.assertTrue(self.record('a')['light'])


    def test_light_reads_the_setups_changed_under_end_to_end(self):
        # Mutation: EndToEnd dropped from SETUP_FILE, or live_folder returning tests/live. Fails here.
        tests = 'mods/iiex/tests/EndToEnd'
        tree = self.new_lane('a', **{f'{tests}/live/setups/one__json': '{}', f'{tests}/Recordings/1.22/two__json': '{}',
                                     f'{tests}/live/gen/three__py': GENERATOR})
        p = self.lane('close', str(tree), '--light', '--filter', 'FullyQualifiedName~X')
        self.ok(p, 3)
        for setup in ('one', 'two', 'made'):
            self.assertRegex(p.stderr, rf'no row of .*\b{setup}\b')


class MergeInt(Int):
    def test_one_closed_lane_on_the_tip_is_fast_forwarded(self):
        self.closed('a', b__txt='x\n')
        self.ok(self.lane('merge-int', 'a'))
        self.assertEqual(self.head('int'), self.head('a'))
        self.assertEqual([c.split()[0] for c in self.calls('vsex-a')], ['format', 'test', 'smoke'])

    def test_a_lane_red_alone_is_dropped_and_named(self):
        self.closed('good', b__txt='x\n')
        self.closed('bad', red__txt='x\n')
        out = self.ok(self.lane('merge-int', 'good', 'bad'), 4)
        self.assertIn('dropped bad: red alone\n  Stub.RedClass.Bad', out)
        self.assertIn('landed good', out)
        self.assertEqual(self.holds('b.txt', 'red.txt'), [True, False])
        self.assertFalse((self.trees / 'vsex-int-batch').exists())
        self.assertEqual(self.head(), self.first)

    def batch_guards(self, path):
        self.closed('a', **{path: '{}'})
        self.closed('b', b__txt='x\n')
        self.ok(self.lane('merge-int', 'a', 'b'))
        return [c for c in self.calls('vsex-int-batch') if 'GuardA' in c][0]

    def test_a_batch_with_a_changed_blocktype_runs_the_shape_guards(self):
        self.assertIn('LayoutWildcardGuards', self.batch_guards('mods/iiex/assets/iiex/blocktypes/one__json'))

    def test_a_batch_with_a_changed_golden_runs_the_shape_guards(self):
        # Mutation: Data/ dropped from SHAPES_PATH. Fails here.
        self.assertIn('LayoutWildcardGuards', self.batch_guards('mods/iiex/tests/Data/goldens/one__json'))

    def test_a_batch_with_a_changed_itemtype_runs_the_shape_guards(self):
        self.assertIn('LayoutWildcardGuards', self.batch_guards('mods/iiex/assets/iiex/itemtypes/one__json'))

    def test_a_record_older_than_the_head_is_refused(self):
        tree = self.closed('a', b__txt='x\n')
        self.commit(tree, c__txt='x\n')
        p = self.lane('merge-int', 'a')
        self.ok(p, 3)
        self.assertIn('stale', p.stderr)
        self.assertEqual(self.head('int'), self.first)


class Parked(Int):
    def parked(self):
        return (self.root / 'work' / 'master' / 'parked.txt').read_text()

    def test_park_knows_the_setups_of_either_live_folder(self):
        # Mutation: live_folder returning one folder alone, or Recordings read with no series folder. Fails here.
        for path in ('old/tests/live/setups/a', 'new/tests/EndToEnd/live/setups/b', 'new/tests/live/setups/stale',
                     'old/tests/Setups/Recordings/1.22/c', 'new/tests/EndToEnd/Recordings/1.22/d'):
            put(self.int / 'mods' / f'{path}.json', '{}')
        p = self.lane('park', 'belts', 'sec-a', 'a', 'b', 'c', 'd', 'stale')
        self.assertEqual(re.findall(r'no setup (\S+)', p.stderr), ['stale'])

    def test_park_and_unpark_keep_one_line_a_feature(self):
        self.ok(self.lane('park', 'belts', 'sec-a', 'one'))
        self.ok(self.lane('park', 'belts', 'sec-a', 'two', 'one'))
        self.ok(self.lane('park', 'belts', 'sec-b', 'three'), 3)
        self.assertEqual(self.parked(), 'belts sec-a: one two\n')
        self.ok(self.lane('unpark', 'belts', 'one'))
        self.assertEqual(self.parked(), 'belts sec-a: two\n')
        self.ok(self.lane('unpark', 'belts'))
        self.assertEqual(self.parked(), '')

    def gate(self, *setups):
        self.commit(self.int, b__txt='x\n')
        self.ok(self.lane('park', 'belts', 'sec-a', *setups))
        return self.lane('gate', 'sec-a', LANE_GATE_MEMORY_GB='100')

    def test_a_parked_row_with_no_test_fails_the_gate(self):
        p = self.gate('one', 'absent')
        self.ok(p, 1)
        self.assertIn('red belts: no test for absent', p.stdout)
        self.assertEqual(self.parked(), 'belts sec-a: one absent\n')
        self.assertEqual(self.head(), self.first)

    def test_a_red_row_names_its_feature_and_keeps_it_parked(self):
        p = self.gate('broken')
        self.ok(p, 1)
        self.assertIn('red belts: Stub.Row (row: broken)', p.stdout)
        self.assertEqual(self.parked(), 'belts sec-a: broken\n')
        self.assertEqual(self.head(), self.first)

    def test_a_green_gate_unparks_and_lands_with_coverage(self):
        self.ok(self.gate('one', 'big'))
        self.assertEqual(self.parked(), '')
        self.assertEqual(self.head(), self.head('int'))
        self.assertIn('test -Coverage', self.calls('vsex-frozen'))
        hosts = {l.split('|')[1]: l for l in self.calls() if l.startswith('dotnet|')}
        heaps = sorted(l.split('heap=')[1].split('|')[0] for l in hosts.values())
        self.assertEqual(heaps, [f'0x{13 << 30:X}', f'0x{20 << 30:X}'])


if __name__ == '__main__':
    unittest.main()
