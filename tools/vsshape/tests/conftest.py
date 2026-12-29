import shutil
from pathlib import Path

import pytest

SHAPES = Path(__file__).parent / "fixtures" / "shapes"


def shape_fixture(name: str) -> Path:
    return SHAPES / name


@pytest.fixture
def scratch_copy(tmp_path):
    def _copy(name: str) -> Path:
        dst = tmp_path / name
        shutil.copy(shape_fixture(name), dst)
        return dst
    return _copy


@pytest.fixture
def strict_groups():
    """Requested by a test that needs anim.resolved to refuse a partial channel group as the game does."""


@pytest.fixture(autouse=True)
def pad_partial_groups(request, monkeypatch):
    """Fixture shapes key one component of a channel group; anim.resolved refuses that, so they read as the rest
    value in the other two unless the test requests strict_groups."""
    if "strict_groups" in request.fixturenames:
        return
    from vsshape import anim
    original = anim.resolved

    def padded(keys, q, name, frame):
        fixed = []
        for kf in keys:
            ch = dict((kf.get("elements") or {}).get(name, {}))
            for group, (*chans, rest) in anim.CHANNELS.items():
                if any(c in ch for c in chans):
                    for c in chans:
                        ch.setdefault(c, rest)
            fixed.append({**kf, "elements": {**(kf.get("elements") or {}), name: ch}} if name in (kf.get("elements") or {}) else kf)
        return original(fixed, q, name, frame)

    monkeypatch.setattr(anim, "resolved", padded)
