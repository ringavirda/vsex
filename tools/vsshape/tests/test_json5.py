import json
from pathlib import Path

import pytest

from vsshape.json5 import read_json5

FIXTURE = Path(__file__).parent / "data" / "schematic" / "kiln.json"
BLOCKTYPES = Path(__file__).resolve().parents[3] / ".game" / "1.22" / "assets" / "survival" / "blocktypes"
GAME_BLOCKTYPE = BLOCKTYPES / "coalpile.json"
GAME_BLOCKTYPE_SINGLE_QUOTED = BLOCKTYPES / "clay" / "fired" / "crucible.json"


def test_vanilla_blocktype_fails_plain_json_load():
    with pytest.raises(json.JSONDecodeError):
        json.loads(GAME_BLOCKTYPE.read_text(encoding="utf-8"))


def test_read_json5_parses_the_vanilla_blocktype():
    data = read_json5(GAME_BLOCKTYPE)
    assert data["code"] == "coalpile"


def test_read_json5_parses_every_vanilla_blocktype():
    paths = list(BLOCKTYPES.glob("**/*.json"))
    assert paths, "the vanilla install should carry hundreds of blocktypes"
    failures = []
    for p in paths:
        try:
            read_json5(p)
        except Exception as e:
            failures.append(f"{p}: {e}")
    assert failures == []


def test_fixture_fails_plain_json_load():
    with pytest.raises(json.JSONDecodeError):
        json.loads(FIXTURE.read_text(encoding="utf-8"))


def test_read_json5_parses_a_comment_and_bare_keys():
    data = read_json5(FIXTURE)
    assert data["code"] == "kiln"
    assert data["attributes"]["multiblockConnectors"]["n"] == [{"x": 0, "y": 0, "z": -2}]


def test_read_json5_parses_single_quoted_strings():
    data = read_json5(GAME_BLOCKTYPE_SINGLE_QUOTED)
    assert data["code"] == "crucible"
    assert data["behaviors"][0]["properties"]["layout"] == "Quadrants"


def test_read_json5_single_quoted_string_may_contain_a_double_quote(tmp_path):
    p = tmp_path / "quoted.json"
    p.write_text('{code: \'a "quoted" word\'}', encoding="utf-8")
    assert read_json5(p)["code"] == 'a "quoted" word'


def test_read_json5_a_comments_own_apostrophe_is_not_a_string(tmp_path):
    p = tmp_path / "apostrophe.json"
    p.write_text("{\n// There's no reason this needs a comment\ncode: \"a\",\n}", encoding="utf-8")
    assert read_json5(p)["code"] == "a"


def test_read_json5_block_comment_and_leading_dot_numbers(tmp_path):
    p = tmp_path / "dots.json"
    p.write_text('{code: "a", /*"bullets"*/ x1: .25, y1: -.5,}', encoding="utf-8")
    data = read_json5(p)
    assert data["x1"] == 0.25
    assert data["y1"] == -0.5
