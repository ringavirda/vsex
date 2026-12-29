"""Subprocess tests for boxedit --dry-run against temp trees."""
import os, pathlib, shutil, subprocess, tempfile, unittest

BOXEDIT = pathlib.Path(__file__).resolve().parents[1] / 'boxedit'


class BoxeditCase(unittest.TestCase):
    def setUp(self):
        self.root = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.root, True)
        self.exshapes = self.root / 'tools' / 'shapes'
        self.dll = self.exshapes / 'ExlibShapes' / 'bin' / 'Release' / 'net10.0' / 'exlib-shapes.dll'
        self.viewer = self.exshapes / 'viewer'

    def touch(self, path, mtime):
        path.parent.mkdir(parents=True, exist_ok=True)
        if not path.exists():
            path.write_text('x')
        os.utime(path, (mtime, mtime))

    def fresh(self):
        self.touch(self.exshapes / 'ExlibShapes' / 'Program.cs', 1000)
        self.touch(self.viewer / 'src' / 'main.ts', 1000)
        self.touch(self.dll, 2000)
        self.touch(self.viewer / 'dist' / 'index.html', 2000)

    def env(self, **extra):
        env = {k: v for k, v in os.environ.items() if k not in ('EXMOD_BUILD_LOCK', 'BOXEDIT_ROOT')}
        return {**env, 'BOXEDIT_ROOT': str(self.root), **extra}

    def run_boxedit(self, *args, env=None, script=BOXEDIT):
        p = subprocess.run([str(script), '--dry-run', *args], capture_output=True, text=True, env=env or self.env())
        return p.returncode, p.stdout, p.stderr

    def labels(self, *args):
        code, out, err = self.run_boxedit(*args)
        self.assertEqual(code, 0, err)
        return [l.split(':')[0] for l in out.splitlines()], out.splitlines()

    def serve_line(self, *args):
        return self.labels(*args)[1][-1]

    def test_serve_command_carries_every_path_and_the_port(self):
        self.fresh()
        line = self.serve_line('--exmods', '/x/mods', '--port', '5999')
        self.assertIn('serve --exmods /x/mods --port 5999 --ui ' + str(self.viewer / 'dist'), line)
        self.assertIn(str(self.dll), line)

    def test_printed_url_is_the_ipv4_loopback_address(self):
        self.fresh()
        p = subprocess.run([str(BOXEDIT), '--port', '5999'], capture_output=True, text=True, env=self.env(), timeout=60)
        self.assertIn('boxedit: http://127.0.0.1:5999/#/', p.stdout.splitlines()[0])

    def test_exmods_defaults_to_the_tree_and_game_passes_through(self):
        self.fresh()
        line = self.serve_line('--game', '/g')
        self.assertIn(f'serve --exmods {self.root} --port 5180', line)
        self.assertTrue(line.endswith('--game /g'))

    def test_the_tree_is_the_one_holding_the_script(self):
        self.fresh()
        script = self.exshapes / 'boxedit'
        shutil.copy2(BOXEDIT, script)
        env = self.env()
        del env['BOXEDIT_ROOT']
        code, out, err = self.run_boxedit(env=env, script=script)
        self.assertEqual(code, 0, err)
        self.assertIn(f'serve --exmods {self.root} ', out)
        self.assertIn(str(self.dll), out)

    def test_fresh_outputs_run_no_build(self):
        self.fresh()
        self.assertEqual(self.labels()[0], ['serve'])

    def test_newer_source_builds_exshapes_under_the_lock(self):
        self.fresh()
        self.touch(self.exshapes / 'ExlibShapes' / 'Program.cs', 3000)
        labels, lines = self.labels()
        self.assertEqual(labels, ['exshapes', 'serve'])
        self.assertIn(f'-w 170 -o {self.root / ".exmods-build.lock"} dotnet build', lines[0])
        self.assertIn('-c Release', lines[0])

    def test_the_named_build_lock_is_taken(self):
        self.fresh()
        self.dll.unlink()
        code, out, err = self.run_boxedit(env=self.env(EXMOD_BUILD_LOCK='/x/lane.lock'))
        self.assertEqual(code, 0, err)
        self.assertIn('-w 170 -o /x/lane.lock dotnet build', out.splitlines()[0])

    def test_missing_exe_builds_exshapes(self):
        self.fresh()
        self.dll.unlink()
        self.assertEqual(self.labels()[0][0], 'exshapes')

    def test_newer_viewer_source_installs_frozen_and_builds(self):
        self.fresh()
        self.touch(self.viewer / 'src' / 'main.ts', 3000)
        labels, lines = self.labels()
        self.assertEqual(labels, ['viewer', 'serve'])
        self.assertIn('pnpm install --frozen-lockfile && pnpm build', lines[0])
        self.assertIn(f'cd {self.viewer} ', lines[0])

    def test_build_output_folders_do_not_make_a_source_stale(self):
        self.fresh()
        self.touch(self.exshapes / 'ExlibShapes' / 'obj' / 'x.cs', 5000)
        self.touch(self.viewer / 'node_modules' / 'x' / 'package.json', 5000)
        self.assertEqual(self.labels()[0], ['serve'])

    def test_files_the_build_does_not_read_do_not_make_it_stale(self):
        self.fresh()
        self.touch(self.exshapes / 'ExlibShapes.Tests' / 'T.cs', 5000)
        self.touch(self.root / 'tools' / 'exmod' / 'x.json', 5000)
        self.assertEqual(self.labels()[0], ['serve'])

    def test_each_build_input_outside_the_projects_builds_exshapes(self):
        for name in ['tools/assets/ExlibAssets/A.cs', 'tools/Directory.Build.props', 'tools/Directory.Build.targets',
                     'tools/shapes/Directory.Build.targets', 'Directory.Packages.props', 'global.json',
                     'versions.json', 'lib/build/schemas/layout.1.json']:
            with self.subTest(name):
                self.fresh()
                self.touch(self.root / name, 3000)
                self.assertEqual(self.labels()[0], ['exshapes', 'serve'])
                (self.root / name).unlink()

    def test_bad_port_exits_2(self):
        self.assertEqual(self.run_boxedit('--port', 'abc')[0], 2)


if __name__ == '__main__':
    unittest.main()
