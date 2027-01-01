---
public: true
mods: [iiex]
stage: "Ore"
order: 220
covers: ["iiex:orecrusher-*"]
---

# Ore crusher

A blast furnace wants its ore and its limestone in small pieces of about one size, and they come out of the ground in large lumps. For a long time the only answer was a man with a hammer. Then an American called Blake made a pair of iron jaws that did nothing but bite, and nobody after him found anything better for breaking large stones (Hunt p. 694). Ours isn't in the mod yet; it is planned for Alpha 2. This page is about how the jaws work, and what we mean to keep of them.

::shape{file="mpenergy/crusher/machine-mpenergy-megablock-crusher-proposed.json" views="iso" title="Our drawing of the coming crusher. The mouth with its two jaws is at the top on the right, and the shaft that works them goes through both sides of the frame. Behind the window below is the sheet iron hopper that catches the broken stone."}

## Before the jaws

By hand it was done in two goes. The big stones were broken with a sledge of some 5 kg, which was called ragging, and then a hammer of less than 1.5 kg brought the pieces down to the size of road stone, which was called spalling (Hunt p. 716).

There were machines as well, and each had something against it. Stamps, heavy iron feet that drop on the ore, could break the hardest kinds, but they beat too much of it to dust (Bauerman p. 104), and fine stuff packs close in a furnace and stands in the way of the blast (Bauerman p. 103). Pairs of rolls made little dust, but they wanted a soft ore, or one that had been roasted first (Bauerman p. 104).

What was missing was a machine that took hard stone just as it came and let go of it as soon as it was small enough. There is more about all of this on the page about [dressing ore](../practices/dressing-ore.md).

## A pair of nutcrackers

Blake's breaker came out in 1858 (Hunt p. 694). Bauerman compares it to "an ordinary pair of nut-crackers" (Bauerman p. 105). One jaw is fixed to the frame and the other swings, and between them is a space that is wide at the top and narrow at the bottom.

A stone drops in until it sticks. The jaw closes and cracks it, and when the jaw goes back, the pieces slip a little lower and stick again, where the next bite catches them. So it goes on until they are small enough to fall out at the bottom (Hunt p. 719). The gap down there decides the size of the pieces.

::shape{file="mpenergy/crusher/machine-mpenergy-megablock-crusher-proposed.json" views="iso" selective="SwingJawStage/*,JawPlates/*,UpperFrame/FixedJaw*" title="The two jaws of ours alone. The fixed one is at the back on the right. The swinging one hangs from the round shaft in front of it, and at its foot is the block where it is pushed."}

The faces of the jaws were furrowed from top to bottom (Bauerman p. 105). Ours are too, and the ribs of one jaw stand opposite the furrows of the other.

In Blake's own patent the swinging jaw was held at its foot and its top moved (US patent 20,542). Later breakers have it hung from the top, so that the foot moves most, and so has ours. Our books don't say why the makers changed it.

## The push behind the jaw

To crack a hard stone the jaw needs an enormous push, but it doesn't have to go far. The breaker gets that push from two iron plates, the toggles. They stand end to end behind the jaw in a very flat V, one against the jaw and the other against the back of the frame. A rod lifts the point where they meet. As the V is pulled straight, its two ends are forced apart, and since the frame can't give way, the jaw has to. The straighter the plates stand, the harder they push.

![A stone-breaker in section (Hunt p. 719, Fig. 193, Marsden of Leeds). On the left are the two jaws, the fixed one and the swinging one. On the right is the flywheel on its shaft, with the rod hanging from it and the two toggles spreading from the rod's foot.](images/explained-ore-crusher-marsden.jpg)

::shape{file="mpenergy/crusher/machine-mpenergy-megablock-crusher-proposed.json" views="west" selective="SwingJawStage/*,Shafting/*,Linkage/*,SpringGear/*,JawPlates/*,UpperFrame/FixedJaw*,UpperFrame/ToggleSeat,UpperFrame/RearFrame*,UpperFrame/CheekE*,UpperFrame/WindowE*,UpperFrame/PivotCapE*,UpperFrame/BearingCapE*,UpperFrame/FrontE*,UpperFrame/FlangeE*,LowerFrame/PlateE*,LowerFrame/WindowE*,LowerFrame/RibE*,LowerFrame/FlangeE*,LowerFrame/FootE*" title="Ours the same way round, with the near side of the frame left out. The fixed jaw is on the left and the swinging jaw beside it. On the right is the shaft with its rod, and the long bar below it belongs to the springs that pull the jaw back."}

The rod is moved by the shaft above it. The shaft carries a disc that is set off its centre, an eccentric, and the rod's ring sits round the disc, so with every turn the rod goes up and down once and the jaw bites once.

::shape{file="mpenergy/crusher/machine-mpenergy-megablock-crusher-proposed.json" views="west" selective="SwingJawStage/*,Shafting/*,Linkage/*,JawPlates/*,UpperFrame/FixedJaw*,UpperFrame/ToggleSeat" title="Only the parts that do the work. From the foot of the rod the long toggle goes left to the swinging jaw, and the short one goes right to its seat on the frame. The rod is at its highest and the jaws are closed."}

The toggles can only push. Something else has to bring the jaw back, and in Marsden's breaker it is a bar with a rubber disc on its end, which is squeezed when the jaw goes forward (Hunt p. 719). Ours has two bars with a steel spring on each.

We left one of Marsden's parts out. Behind the rear toggle he had a wedge that could be moved up or down to make the gap wider or narrower (Hunt p. 719). In ours the gap stays as it is, and there is only one size of crushed ore.

## Why does it need a flywheel?

The jaw works for only half of each turn. While it closes, everything the shaft has goes into the stone, and while it opens, there is almost nothing to do. So Blake put a flywheel on the shaft, 1.2 m across and 340 kg in weight (US patent 20,542). It gathers speed while the jaw goes back and gives it up again at the bite.

A breaker in a works was driven by a belt from the engine (Hunt p. 718). Ours will be driven by your [line shafting](line-shafting.md) without a belt, because the shaft with the eccentric is a piece of the line. We could have given it a steam engine of its own, but then it would have been the one machine that can't share its power with the others.

It also has no flywheel of its own. A [flywheel](/current/iiex/machines/flywheel/) on the same line will do the work for it, and without one the crusher will still run, only less smoothly. We don't mean to forbid any ore to a weak line, either. Hard stone will take more out of the shaft at each bite, and if that is more than the line has to give, the line will slow down and stop with the stone between the jaws.

Hard stone wore the real machine out as well. The red hematite of Marquette, near Lake Superior, often broke the lower corners off the swinging jaw (Bauerman p. 106). The jaws were faced with chilled iron, which is cast against cold metal so that its skin comes out very hard, and a good pair broke 2,000 to 3,000 tonnes before it was worn out (Hunt p. 718). The jaws of ours won't wear.

## In at the top, out at the bottom

At ten tonnes an hour nobody wants to lift the stone twice, so a breaker was put where the ground could help. The stone came in above and fell out below.

![A Blake stone crusher at a quarry, about 1875. A cart tips stone on the upper staging, a belt comes to the crusher from the engine house, and another cart waits below.](images/explained-ore-crusher-demonstration.jpg)

In some mines of Australia and America nobody even shovelled. The large stones slid into the breaker by themselves, and the broken ones went down a chute to the next machine. Hunt thought this the chief thing to aim at, that the work should become "one of an automatic character" (Hunt p. 717).

We are after the same thing. The crusher is meant to stand in the middle of a line that you fill at one end: a bin for the raw ore, the crusher under it, a bucket elevator that lifts the crushed ore again, and another bin, with iron chutes between them.

The lower half of the crusher will stand in a pit one block deep. That brings its shaft to the height of the other shafts on the floor, and the mouth to about a block above the ground, where you can still feed it by hand.

## What it will be for

You will never have to build it. The pulverizer of the base game breaks the same ores and the same limestone, and it will go on doing so, only more slowly. The crusher is for the time when you have power to spare on your shafts and are tired of standing by. The ore that comes out will be the same crushed ore as before. Getting more iron from it is a matter of roasting, and for that the [calcining kiln](calcining-kiln.md) is planned.

## The real breaker and ours in figures

The sizes of ours are measured on its drawing.

| | Real breakers | Ours, planned |
|---|---|---|
| **Mouth** | 51 x 25 cm, a large one for limestone (Bauerman p. 105) | 69 x 26 cm |
| **Gap at the bottom** | 5 to 6 cm (Hunt p. 717) | 5.3 cm |
| **Angle between the jaws** | 18 degrees at most (US patent 20,542) | 16 degrees |
| **Movement of the jaw's foot** | 1.3 cm (Hunt p. 719) | 7.4 cm |
| **Turns a minute** | 200 to 250 (Hunt p. 717) | about 21 on a breast wheel's line |
| **Stone broken in an hour** | 10 to 12 t at Kirkless Hall near Wigan (Bauerman p. 105) | not settled yet |

Two of these differ a lot, and they belong together. Our line turns about ten times slower than a real breaker, but the jaw moves much further at each turn, so in a minute it still covers about half the way of Marsden's.

## Picture credits

- [Demonstration of Blake Stone Crusher, about 1875](https://commons.wikimedia.org/wiki/File:Demonstration_of_Blake_Stone_Crusher_-_DPLA_-_f6d96e2368ccd1ddaf2b5d3caf45b806.jpg): Department of Commerce, Bureau of Public Roads, copied from the November 1938 issue of Civil Engineering, page 786, public domain, cropped.
- Marsden's stone-breaker, Fig. 193: Hunt, British Mining, p. 719, [Library page](/library/in.ernet.dli.2015.222627/).
- The coming crusher: the mod's own drawing.
