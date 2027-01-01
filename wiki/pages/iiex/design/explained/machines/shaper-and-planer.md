---
public: true
mods: [iiex]
stage: "The machine shop"
order: 840
covers: ["iiex:shaper", "iiex:planer"]
---

# Shaping and planing machines

A lathe makes things round, but a machine needs flat faces, slots and teeth as well. For those the tool has to go in a straight line instead. Workshops had two machines that did it, a small one for short pieces and a large one for long pieces. In the game the small one is the [shaping machine](/current/iiex/machines/shaper/), or shaper, which cuts the teeth of your gears. The large one, the planing machine, isn't in the mod yet; it is planned for the next alpha. This page is about where the two came from and why a shop wanted both.

::shape{file="forming/shaper.json" views="iso" title="The shaper in the game. The long block on top is the ram, which carries the tool back and forth over the table in front."}

## The chisel and the file

Before there were such machines, a flat face was made by hand. A man chipped the metal down with a hammer and a chisel and then filed it until it was flat. Even in shops that already had a planing machine for the big parts, many of the small ones "still continued to be executed by hand labour, in which the chisel and the file were the chief instruments employed" (Nasmyth p. 415).

James Nasmyth, an engineer near Manchester, watched his men do that and thought about the time it cost. They had to stop, look, check and start again, and he put the loss at a sixth of the working day or more (Nasmyth pp. 415-416). In 1836 he built a small planing machine for these parts, which he called the Steam Arm. The tool went back and forth on an arm, and once the piece was set up, "any attentive lad" could look after it (Nasmyth p. 415). It is an early shaper.

![Nasmyth's shaping machine. The slide at the top carries the tool over the small table in front, and this one is turned by hand.](images/explained-shaper-and-planer-nasmyth-photo.jpg)

The same thing happens to you in the game. You can cut a gear's teeth with the chisel and the file at the [vice bench](vice-bench.md), and you have to for your first ones, because a shaper has gears in it itself. But you stand there for every tooth.

## A machine that works alone

That is what you gain from the shaper: you don't have to stay. When the machine was listed in the catalogue of the Great Exhibition in 1851, it was called "self-acting", and this is what the word meant. The ram strokes for as long as the belt runs, and after each stroke the machine moves the work over a little, so that the tool finds fresh metal.

![A shaper with its parts named (Rose Plate LXIX, Fig. 1496, described p. 389). After each back stroke the table moves over a little.](images/explained-shaper-and-planer-shaper-labelled.jpg)

::shape{file="forming/shaper.json" views="iso" selective="ItemBed/*,WorkPart/*" title="The ram and the table of ours, with the frame between them taken away. The tool hangs at the front of the ram."}

Ours works in the same way. You fit a cutter, put a piece on the table and go. The [drilling machine](drilling-and-boring.md) and the [lathe](lathe.md) stop when you let go of them, but the shaper goes on until the piece is done, as long as the shaft turns. We made it so because the real one did.

It isn't quicker than you are with the file. The iron cut away is the same, and at its proper speed the machine needs about as long for a gear as you do. It just doesn't need you.

## The stroke that does nothing

The tool cuts only on its way forward. On the way back it does nothing, so half of the machine's time would be lost. Nobody could get rid of the back stroke, but it could be made shorter.

Rose shows how. A gear wheel carries a pin, and the pin slides in a slot in a swinging arm, the rocker. While the pin is far from the arm's lower end, the arm swings slowly and strongly, and that is the cut. Half a turn later the pin is close to that end, and the same turning wheel throws the arm back fast (Rose p. 400).

![The swinging arm in Rose (Rose p. 400, Fig. 1550). The pin A goes round with the wheel, and the arm carries the slide S at its top.](images/explained-shaper-and-planer-quick-return.jpg)

::shape{file="forming/shaper.json" views="west" selective="Base/Standard/Cube4/BullWheel/*,Base/Standard/Cube4/Shaft2/*,Base/Standard/Cube4/CrankBoss/*,Base/Standard/Cube4/FulcrumPin/*,Base/Standard/Cube4/Rocker/*,WorkPart/*" title="The same parts in ours, which stand inside the frame. The arm swings on the pin at the bottom and pushes the ram at its top, and the big wheel moves it."}

If you watch the ram in the game, you'll see it: it goes out slowly and comes back quicker, 1.4 times as fast. We took that from Rose, who describes a real one whose way back was 40% quicker than its cut (Rose p. 398).

## One tooth at a time

Real shapers cut flat faces and slots for keys, and with a plate that turned the work by exact steps they could also go round a piece side by side (Rose p. 397). The teeth of gears were cut on machines of their own, with a turning cutter (Rose pp. 34, 36).

We gave the teeth to the shaper. This is a choice made for play, because it means one machine less to build before you have your gears. But the shaper does it with a real part, the plate that turns the work. Each stroke cuts one gap, and then the gear turns by one tooth. A spur gear has 24 teeth and takes 24 strokes, and you can count them as they appear.

## Why not one machine for everything?

The shaper has a weakness in its shape. The ram sticks out of the frame further and further as it goes, with nothing under it, and the further it reaches, the less firmly the tool is held. Rose drew the line at about 46 cm (Rose p. 397).

The planing machine turns the idea round. The tool stands still on a heavy bridge, and the work is bolted to a table that runs under it. The table lies on its bed along the whole way, so nothing sticks out, and a longer machine only needs a longer bed. Sellers says which is for what. On the pieces that suit it, the shaper is "more economical than the planing machine" (Sellers 1895 p. 174), because the work is quickly set up. For a long face nothing replaced the planer.

![A planing machine with its parts named (Rose p. 403, Fig. 1558). The table carries the work under the tool, which hangs from the cross slide between two uprights.](images/explained-shaper-and-planer-planer-labelled.jpg)

::shape{file="machine-tools/planer/machine-mp-megablock-planer-proposed.json" views="iso" title="Our drawing of the coming machine. The table on the long bed runs under the tool, and the drums for the belts stand at its side."}

## A table that turns back by itself

A planer's table is heavy, and so is the work on it, but it has to stop and turn back at both ends of every stroke. The usual way was with two belts, one of them crossed so that it runs the other way. Stops on the edge of the table push a lever at each end, and the lever shifts the belts over: one lets go and the other takes hold (Rose p. 403). The belt for the way back runs on a larger pulley, so the empty stroke is the quicker one here too. Sellers gave one machine a table that went back four times as fast as it cut (Sellers 1895 p. 187).

::shape{file="machine-tools/planer/machine-mp-megablock-planer-proposed.json" views="iso" selective="Root/MovingBed/*,Root/Wheel/*,Root/PulleyTrain/*,Root/ToolSupport/*,Root/Shifter/*" title="The table and its drive in our drawing, with the bed and the bridge taken away. The drums for the two belts are at the left, and gears under the table push it along. The belts aren't drawn."}

Ours will do it with two belts and stops as well, so once it is started you will see the table turn round by itself. In front of it stands the bridge with the tool, which can be set higher or lower for the piece on the table.

::shape{file="machine-tools/planer/machine-mp-megablock-planer-proposed.json" views="iso" selective="Root/CrossHead/*,Root/MovableTurret/*,Root/UprightN/*,Root/UprightS/*" title="The bridge in our drawing. The beam across it carries the tool, and the two screws in the uprights raise and lower the beam."}

The planer's first work will be the slide bar, the straight rail that guides the end of an engine's piston rod. You will also be able to make one by hand in the vice, so no engine will have to wait until you have a planer. It will only spare you the filing.

## What ours asks and leaves out

The shaper takes its power from a line of iron shafts, and it needs a steel cutter, the same one the lathe uses. The cutter wears a little with each piece. A gear has to be drilled before it comes here, and that is why the guide puts [both machines](/current/iiex/guide/machinetools/) in one chapter.

We left out the setting up. On a real shaper you'd choose how long the stroke is, how deep the cut and how far the table moves over. In the game the machine knows all that from the piece. You can't break a tool on a hard spot either.

## The real shapers and ours in figures

| | Real shapers | Ours |
|---|---|---|
| **Length of the stroke** | 23, 30 and 41 cm (Sellers 1895 pp. 175-177), 61 cm on the heaviest (Niles p. 113) | 62 cm |
| **Speed of the back stroke** | 1.4 times the cutting speed (Rose p. 398) | 1.4 times |
| **Teeth of gears** | cut on another machine (Rose pp. 34, 36) | cut here, one at each stroke |

Ours is as large as the largest, although Rose would have called that stroke too long.

## After the shaper

With drilled and toothed gears you can build the [lathe](lathe.md), the third of the machine tools. The planer will come later, once the first steam engine runs. The shaper itself lost much of its place in real workshops when the milling machine came, which cuts with a turning cutter and wastes no stroke (Rose p. 389).

## Picture credits

- [Nasmyth's shaping machine, Plate 24](https://commons.wikimedia.org/wiki/File:Machine_Tool_Collection_Gilbert_1966_Plate_24.jpg): K. R. Gilbert, The Machine Tool Collection (1966), public domain, cropped.
- Figs. 1496, 1550 and 1558: Rose, Modern Machine-Shop Practice, pp. 400 and 403 and Plate LXIX, [Library page](/library/modernmachinesho01roseuoft/). Labelled for this site.
- The game's shaper: the shape the mod ships. The planing machine: our drawing.
