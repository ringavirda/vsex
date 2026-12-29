import importlib.util
import os
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
try:
    spec = importlib.util.spec_from_file_location("worldgen_render", os.path.join(HERE, "worldgen-render.py"))
    wr = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(wr)
except ImportError:
    wr = None


def terrain():
    columns = {(cx, cz): (0, tuple([100] * 64)) for cx in range(4) for cz in range(4)}
    return wr.wp.Terrain(columns)


def body():
    return {"kind": "ironstone", "blocks": 40, "x": 64, "z": 64, "yMin": 60, "yMax": 70, "edge": False,
            "province": "platform", "dip": 0.3, "dipHeading": 0.0}


@unittest.skipIf(wr is None, "PIL is not installed")
class RenderTests(unittest.TestCase):
    def test_every_kind_has_a_colour(self):
        self.assertLessEqual(set(wr.wp.KINDS.values()), set(wr.KIND_COLOUR))

    def test_section_draws_the_blocks_in_the_body_colour(self):
        pts = [(x, 70 - x // 4, 64) for x in range(40, 90)]
        with tempfile.TemporaryDirectory() as d:
            path = os.path.join(d, "s.png")
            img = wr.section({}, body(), pts, terrain(), path)
            self.assertTrue(os.path.exists(path))
            colours = {c for _, c in img.getcolors(1 << 20)}
            self.assertIn(wr.KIND_COLOUR["ironstone"], colours)

    def test_contact_sheet_wraps_rows_at_the_width(self):
        a = wr.Image.new("RGB", (900, 100), (255, 0, 0))
        with tempfile.TemporaryDirectory() as d:
            path = os.path.join(d, "c.png")
            wr.contact_sheet([a, a], path, width=1000)
            self.assertGreater(wr.Image.open(path).height, 200)


if __name__ == "__main__":
    unittest.main()
