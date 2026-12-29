import json

from vsshape.checks import cli as check

FACES = ("north", "south", "east", "west", "up", "down")


def box(name, lo, hi, **kw):
    return {"name": name, "from": lo, "to": hi, "faces": {f: {"texture": "#iron", "uv": [0, 0, 1, 1]} for f in FACES}, **kw}


def group(name, children):
    return {"name": name, "from": [0.0, 0.0, 0.0], "to": [0.0, 0.0, 0.0], "rotationOrigin": [0.0, 0.0, 0.0],
            "children": children}


def turn(deg):
    return {"rotationX": 0.0, "rotationY": 0.0, "rotationZ": deg}


def build(tmp_path, keyed, pin_b_x=3.5):
    """A 4 x 1 link with eyes at x 0.5 and 3.5 and a pin on each, all under Arm; the clip turns `keyed`."""
    parts = [box("Link", [0.0, 0.0, 0.0], [4.0, 1.0, 1.0]),
             box("PinA", [0.25, 0.25, 0.0], [0.75, 0.75, 1.0]),
             box("PinB", [pin_b_x - 0.25, 0.25, 0.0], [pin_b_x + 0.25, 0.75, 1.0])]
    shape = {"textures": {}, "elements": [group("Arm", parts)], "animations": [
        {"name": "swing", "code": "swing", "quantityframes": 10, "onAnimationEnd": "Hold", "keyframes": [
            {"frame": 0, "elements": {keyed: turn(0.0)}}, {"frame": 9, "elements": {keyed: turn(-30.0)}}]}]}
    path = tmp_path / "linkage.json"
    path.write_text(json.dumps(shape))
    return path


def run(capsys, *argv):
    code = check(["pincheck", *[str(a) for a in argv]])
    return code, capsys.readouterr().out


# pincheck: a link turning with its pins stays on them. Mutation: the final return made 1.
def test_passes_a_link_turning_with_its_pins(capsys, tmp_path):
    code, out = run(capsys, build(tmp_path, "Arm"), "Link", "PinA", "PinB")
    assert code == 0 and "0 fault(s)" in out and "swing" in out, out


# pincheck: a link turning alone comes off its pins. Mutation: the tolerance comparison removed.
def test_faults_a_link_turning_off_fixed_pins(capsys, tmp_path):
    code, out = run(capsys, build(tmp_path, "Link"), "Link", "PinA", "PinB")
    assert code == 1 and "off a pin" in out and "0 fault(s)" not in out, out


# pincheck: the pins are taken low end first. Mutation: the two pins zipped in reverse.
def test_faults_pins_given_in_the_wrong_order(capsys, tmp_path):
    code, out = run(capsys, build(tmp_path, "Arm"), "Link", "PinB", "PinA")
    assert code == 1 and "rest" in out, out


# pincheck: a pin 0.3 off its eye faults at the default tolerance and passes at 0.5. Mutation: --tol ignored.
def test_tolerance_is_the_gap_allowed(capsys, tmp_path):
    path = build(tmp_path, "Arm", pin_b_x=3.8)
    assert run(capsys, path, "Link", "PinA", "PinB")[0] == 1
    assert run(capsys, path, "Link", "PinA", "PinB", "--tol", "0.5")[0] == 0


# pincheck: a missing element exits 2. Mutation: the missing-element guard removed.
def test_exits_2_on_a_missing_pin(capsys, tmp_path):
    code, out = run(capsys, build(tmp_path, "Arm"), "Link", "PinA", "Nope")
    assert code == 2 and "lacks" in out, out
