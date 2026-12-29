"""gated."""
import os
import time
import unittest

from fixture import LaneCase, put


class Gated(LaneCase):
    def gated(self, code=0, cwd=None, **env):
        p = self.run_script('gated', 't', '--', 'true', cwd=cwd, **env)
        self.ok(p, code)
        return p.stdout

    def key(self, cwd=None):
        """The cache key gated hands to `vsshape gate` for the tree as it is."""
        self.gated(cwd=cwd)
        args = self.calls()[-1].split()
        key = args[args.index('--key') + 1]
        self.assertIn(f't-{key[:12]}', args)
        return key

    def test_the_key_changes_with_the_tree_and_only_with_it(self):
        keys = [self.key()]
        self.assertEqual(self.key(), keys[0])
        self.assertEqual(self.key(cwd=self.new_lane('a')), keys[0])
        put(self.main / 'a.txt', 'two\n')
        keys.append(self.key())
        put(self.main / 'sub' / 'new.txt', 'one\n')
        keys.append(self.key())
        put(self.main / 'sub' / 'new.txt', 'two\n')
        keys.append(self.key(cwd=self.main / 'sub'))
        self.commit(self.main)
        keys.append(self.key())
        self.assertEqual(len(set(keys)), len(keys))

    def test_a_red_gate_passes_its_exit_and_names_the_log(self):
        out = self.gated(5, GATE_EXIT='5')
        self.assertRegex(out, rf'log: {self.main}/\.git/gatecache/t-[0-9a-f]{{12}}\.log')

    def test_entries_older_than_a_week_are_pruned(self):
        cache = self.main / '.git' / 'gatecache'
        old, new = put(cache / 'old.json', ''), put(cache / 'new.json', '')
        for path, days in ((old, 8), (new, 6)):
            when = time.time() - days * 24 * 3600
            os.utime(path, (when, when))
        self.gated()
        self.assertEqual([old.exists(), new.exists()], [False, True])

    def test_the_default_vsshape_is_the_main_checkouts(self):
        put(self.main / 'tools' / 'vsshape' / '.venv' / 'bin' / 'vsshape', '#!/bin/sh\necho own >> "$CALLS"\n', 0o755)
        del self.env['VSSHAPE']
        self.gated(cwd=self.new_lane('a'))
        self.assertEqual(self.calls()[-1], 'own')


if __name__ == '__main__':
    unittest.main()
