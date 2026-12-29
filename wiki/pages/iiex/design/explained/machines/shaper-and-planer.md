---
public: true
mods: [iiex]
stage: "The machine shop"
order: 320
covers: ["iiex:shaper", "iiex:planer"]
---

# Shaping and planing machines

Both machines make a flat surface the same way: a single-point tool is drawn along the metal in a straight line, moved over a
little, and drawn along again. They differ in what moves. In the shaper the tool travels and the work waits. In the planer the
work travels and the tool waits. How to run them belongs to the [shaft power guide](/preview/iiex/mechanics/shaft-power/), and
they are listed in the catalogue as the [shaper](/preview/iiex/blocks/forming/shaper/) and the
[planer](/preview/iiex/blocks/forming/planer/). This page is about the real machines and why a shop kept one of each. Their place
among the other tools is on [the machine shop](../practices/the-machine-shop.md).

![A Sellers 9 in shaping machine of 1895 (Sellers 1895 p. 175, Plate 100). Two work tables stand either side of a saddle, and the tool bar moves back and forth across them, 9 in at most. The cone pulley at the left takes the belt. On the floor lie the index head and centres for work that has to be turned to the next face.](images/explained-shaper-and-planer-shaper-sellers.jpg)
![A Sellers 36 in by 36 in planing machine (Sellers 1895 p. 189, Plate 110), to plane work 10 ft long. The bed is the long casting; the table on it carries the work under the cross-head between the two uprights. Almost the whole machine is there to keep that one table straight.](images/explained-shaper-and-planer-planer-sellers.jpg)

::shape{file="machine-tools/shaper/machine-mp-megablock-shaper-proposed.json" views="iso" title="The game's shaper: the ram across the top with its tool slide, the work table under it, and the bull wheel and rocker that drive the ram from the shaft."}

The planer is planned for Alpha 2, after first steam, and is being redrawn, so this page shows no render of it.

## What moves, and why

A straight, true surface needs a straight, true motion, and the part that makes the motion has to be guided along its whole
travel. That is the reason there are two machines.

![A pillar shaper, labelled from Rose's letters (Rose Plate LXIX, Fig. 1496, described p. 389). The ram carries the tool across the work held in the vise; at the end of each back stroke the table moves over a little, so the next forward stroke takes a new strip. Everything that cuts is overhung from the frame, which is what limits it.](images/explained-shaper-and-planer-shaper-labelled.jpg)

Rose gives the shaper's office as dressing "such surfaces as can be most conveniently cut by a tool moving across the work in a
straight line" (Rose p. 389). Its limit is in its own construction. The slide leaves its guides on each stroke, so the longer
the stroke, the less the tool is held, and its use stops at "about 18 inches, and in small machines not to exceed 12 inches"
(Rose p. 397). Sellers's shapers of 1895 have strokes of 9, 12 and 16 in (Sellers 1895 pp. 175-177). Niles sold one with 24 in
and called it the heaviest and most powerful built in the country (Niles p. 113).

![The planer the other way about, labelled over Rose's own printed names (Rose Fig. 1558, p. 403). The work bolts to the table, and the table runs on the bed under a tool held still on the cross slide; the tool moves over between strokes. The stops on the edge of the table throw the belts at each end, so the length of stroke is set by where the stops are clamped.](images/explained-shaper-and-planer-planer-labelled.jpg)

A planer's table is guided along the whole of its bed, so length costs only more casting. Nothing hangs out. Sellers listed
machines to plane 36 in by 36 in with a table of 5 ft at the shortest (Sellers 1895 p. 188), and sizes went on up to 120 in. The
price is the setting up, and the time: a heavy table has to be started and stopped at each end, and all of it has to go back
again before the next cut.

For a short piece the shaper is the better machine. Sellers calls it "more economical than the planing machine on pieces for
which it is adapted", for the ease of setting the work and the quickness of the machine (Sellers 1895 p. 174). Rose adds that it
can be faster on the same piece, because a stepped pulley lets its speed suit the work, "whereas in a planing machine the
cutting speed of the tool is the same for all sizes of work, and all kinds of metal" (Rose p. 398). For a long piece nothing
replaces the planer. And for work too heavy even for its table the idea was turned around: Sellers built planers for stationary
work, "to move the planing machine instead of the work" (Sellers 1895 p. 200).

## The stroke that does nothing

A single-point tool cuts one way only. Half the machine's travel is spent coming back, and much of the design of both machines
goes into shortening that half.

![Rose's vibrating link, labelled (Rose Fig. 1550, p. 400). A pin on the gear wheel slides in a slot in the link. While the pin is above the wheel's centre the link swings slowly, and the slide makes its cutting stroke. While it is below, the pin is nearer the link's pivot, the top of the link swings faster, and the slide comes back quickly. Moving the pin along its slot changes the length of the stroke. The game's shaper draws a rocker and link of this kind.](images/explained-shaper-and-planer-quick-return.jpg)

On a shaper the quick return usually came from linkage, and Whitworth's quick-return motion was "the most general" form (Rose
p. 399). A belt could return it faster still (Rose p. 389): one rack-driven shaper Rose describes came back 40% quicker than it
cut (Rose p. 398). On a planer the return came from the belts: an
open belt and a crossed belt from the overhead shaft, and the countershaft pulley for the back traverse made larger than the one
for the cutting stroke (Rose p. 403). Sellers rated one machine at 18 ft a minute cutting and 72 ft a minute returning
(Sellers 1895 p. 187). The makers would not go much past that. Sellers limited their reverse to three or four times the cutting
speed, on belt-shifted machines (Sellers 1895 p. 188), since time is needed at each end to shift the belt and start the table.

The tool has to be kept off the work on the way back. On one shaper Rose moves the feed to the end of the return stroke, "so as
to preserve the edge of the tool" (Rose p. 398), and on the planer the feed waits for the reversal so that the tool does not
rub the side of the cut (Rose p. 403). The judges' report that Sellers reprints praises "the arrangement which raises the cutting instrument
from the work during the return of the planing table" (Sellers 1895 p. 186).

## Where the shaper came from

![Nasmyth's shaping machine (Gilbert, The Machine Tool Collection, 1966, Plate 24). A handle turns the large wheel, the slide above works the tool, and the small table in front holds the work.](images/explained-shaper-and-planer-nasmyth-photo.jpg)
![Nasmyth's own drawing of 1836 (Nasmyth p. 416). A crank on the large wheel drives the slide at A; the table T carries the flat work. The small sketch at the right is his apparatus for curved work.](images/explained-shaper-and-planer-nasmyth-drawing.jpg)

In Nasmyth's account the planer came first. He writes that the "first child" of his great lathe was a planing machine 3 ft long by 1 ft 8 in wide
(Nasmyth p. 179), and that the planer was chiefly for the larger parts: a great many of the small ones "still continued to be
executed by hand labour, in which the chisel and the file were the chief instruments employed" (Nasmyth p. 415). He put the time
lost to the workman stopping, checking and starting again at not less than one-sixth of the working hours (Nasmyth pp. 415-416).
His answer in 1836 was the machine he called the Steam Arm, a small "modification" of the planer for detail parts, which would "rival the hand work of the most skilful mechanic" and could be left to "any attentive lad" (Nasmyth p. 415).

So the shaper grew out of the planer, for work the planer was too clumsy to set up for, and it took over the small flats, the
keyways in shafts, and work indexed round by a worm and division plate (Rose p. 397; Sellers 1895 p. 174). Sellers warns that it
was "a difficult machine to build correctly", since the tool's path must be a perfect plane made out of two separate motions
(Sellers 1895 p. 174). And Rose, writing later, says it had lost ground: its position was "not as important as was the case a
few years ago, because of the advent of the milling machine" (Rose p. 389).

## Period basis, and what is the game's own

- Period: the shaper took short flats and keyways, the planer the long and heavy faces (Rose pp. 389, 397; Sellers 1895 p. 174).
  The game keeps the split: small flats, keyways and teeth at the shaper, and long slides and seating faces at
  the planned planer. The planer's first work is the slide bar, planed from an iron rod, that the crosshead of a horizontal engine runs on.
- Period: both machines cut on one stroke and returned faster (Rose pp. 398, 403; Sellers 1895 p. 187). The game drives its
  shaper through a bull wheel, a crank pin and a rocker, and plans its planer through an open and a crossed belt, with two
  fast pulleys between two loose ones. A lever shifts the belts to start and stop the table, and stops on the table's edge throw it at
  each end of the stroke. The shaper's ram comes back 1.4 times as fast as it cuts, and the planned table 2.3 times.
- Period: the hand route was the chisel and the file (Nasmyth p. 415). The game keeps it. Each part but the slide bar has a route at the bench that
  stays open as the early route, and the machine is meant to be quicker and cheaper in cutter wear. The first machine tools have to
  be built by hand, since a gear needs the shaper and the shaper needs gears.
- Period: teeth were cut on gear-cutting engines with revolving or rack-form cutters (Rose pp. 34, 36). The game's own: the shaper cuts every
  gear's teeth, one machine instead of another, with the worm index Rose gives it for dividing work (Rose p. 397).
- Period: a separate slotting machine, planing vertically (Sellers 1895 p. 200), was sold beside the shaper (Niles p. 115). The game's own: the shaper stands in for it and cuts the keyway in an eye.
- The game's own: what a planer takes off comes away as cuttings for remelting. The books at hand give the machines' speeds but not what became of the swarf.
- The game's own: no job models the tool lifting on the return (Sellers 1895 p. 186) or the wear of the bed's ways (Rose
  p. 415). The planer and its jobs are planned for Alpha 2.

## The numbers

Drawn at true size at a metre to the block ([scale and units](../../foundations/scale-and-units.md)). Their speeds and power do not use the
furnaces' fuel factor ([the scaling page](../../foundations/how-we-scale.md)). "Planned" marks a value that is not yet in the game.

| In the game | Period figure | How it was scaled | Game value |
|---|---|---|---|
| Shaper stroke | 9, 12, 16 in (Sellers 1895 pp. 175-177); 18 in limit (Rose p. 397); 24 in, the heaviest (Niles p. 113) | Whole voxels at true size, the largest of the catalogues | 10 voxels, 0.62 m (24.6 in) |
| Shaper table rise | 21 in (Niles p. 113) | Whole voxels at true size | Planned about 8.5 voxels, 0.53 m (21 in) |
| Shaper table | None printed by Rose; 11 in table to bar on the Sellers 9 in (Sellers 1895 p. 175) | The game's own | 10 x 10 x 10 voxels, 0.62 m a side |
| Shaper return | 40% quicker than the cut (Rose p. 398) | Read as 1.4 x the cutting speed, 0.583 of the time cutting | 1.4 times the cutting speed |
| Shaper power | Derived from the planer's cut and the return above | Energy to cut over time cutting | 570 W |
| Planer height under the tool | 36 in (Sellers 1895 p. 188) | Whole voxels at true size | Planned 14.6 voxels, 0.91 m (36 in); drawn 5.7 |
| Planer table length | 5 ft shortest for a 36 in machine (Sellers 1895 p. 188); 6 to 16 ft in the 26 to 38 in class (Niles p. 91) | The game's own choice of 10 ft | Planned 48.7 voxels, 3.04 m; drawn 41.1 |
| Planer stroke | 10 ft of work on the 36 in (Sellers 1895 p. 189) | Whole voxels, short of the table | Planned 41 voxels, 2.56 m; drawn 34.4 |
| Planer width | 36 in (Sellers 1895 p. 188) | The machine's frame at true size | 16 voxels between the housings, 1.0 m |
| Planer return | 18 ft a minute cut, 72 return (Sellers 1895 p. 187) | The size of the two belt drums | Planned 2.3 times the cutting speed |
| Planer power | Feed and depth of cut not printed | Energy to cut over time cutting, feed and depth the game's own | Planned 780 W |
| Energy to cut wrought iron, reciprocating | .0520 hp (Rose p. 273) | Converted to joules a kilogram | 307,800 J/kg |

## Open, and what you can tell us

The books at hand name no inventor of the planer, and they give no date for the first one: Nasmyth's account is one workshop's. It is also open how far the shaper's
history is one line from Nasmyth, since Rose describes the machine only as he found it. And the
game's shaper cuts gear teeth, where the books have a separate machine for it. If you know a source on who first planed iron by
machine, or on any shop that really did cut its teeth at a shaper before gear engines were common, we would like to read it.

## Picture credits

- 9 in shaping machine, Plate 100: Sellers 1895 p. 175, [Library page](/library/WilliamSellersAndCoMachineToolsCatalogue1895/), cropped, its plate number masked.
- 36 in by 36 in planing machine, Plate 110: Sellers 1895 p. 189, [Library page](/library/WilliamSellersAndCoMachineToolsCatalogue1895/), cropped.
- Fig. 1496, Plate LXIX, labelled for this page: Rose, Modern Machine-Shop Practice, [Library page](/library/modernmachinesho01roseuoft/).
- Fig. 1558 and Fig. 1550, labelled for this page: Rose p. 403 and Rose p. 400, [Library page](/library/modernmachinesho01roseuoft/).
- [Nasmyth's shaping machine, Plate 24](https://commons.wikimedia.org/wiki/File:Machine_Tool_Collection_Gilbert_1966_Plate_24.jpg): K. R. Gilbert, The Machine Tool Collection (1966), public domain, cropped.
- Nasmyth's drawing, 1836: James Nasmyth, Engineer: An Autobiography, Nasmyth p. 416, [Library page](/library/jamesnasmythengi00nasmiala/).
- The game's shaper: the mod's own drawing.
