A directional overflow: it watches the network on its input face, marked by the copper-trimmed
ring, and once that side tops the gate pressure it spills everything above it into the output side.
Right-click with an empty hand to raise the gate in 0.25 atm steps, sneak and right-click to lower
it, from 0 atm up to one step under its own material's burst rating, 3.75 atm iron and 8.75 steel,
whatever the run it sits on is rated for. One more step below 0 atm reads `Gate: open` and lets
everything through. It starts at a gate of 0 atm when placed. With nothing piped to the output it vents the
overflow to air instead, at up to 8 L/s of gas or 10 L/s of water.

From ppex 0.7.2 pressures are read above the outside air; 0.7.1 shows every reading one atmosphere higher. In 0.7.1 the gate runs up to the burst rating itself, where it never opens.

It only flows downhill, from the higher side to the lower, so it is not a backflow preventer and an
overflow wired back into a line already at or above its source moves nothing. Do not set one
in-line between a boiler and its engine: a pressure valve is a network endpoint, so it would split
the run in two and then feed the engine's half until both sides match, which is the pressure it was
meant to stop. Hang it off a junction on the engine's own run instead, with the output side left to
vent.
