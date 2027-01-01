---
public: true
mods: [iiex]
stage: "The machine shop"
order: 850
covers: ["iiex:rivet", "iiex:headingrod", "iiex:bolt", "iiex:boltblank", "iiex:nailplate", "iiex:forming-riveter-*", "iiex:forming-boltcutter-*", "iiex:forming-nailcutter-*"]
---

# Nails, rivets and bolts

An ironworks needs small pieces of iron by the thousand to hold the large ones together. Nails, rivets and bolts were all made by hand once, one at a time, until machines took them over. This page is about how that happened, and about our three machines that follow it, the [heading machine](/current/iiex/machines/riveter/), the [bolt cutter](/current/iiex/machines/boltcutter/) and the [nail machine](/current/iiex/machines/nailcutter/). How to build and run them is in the [guide](/current/iiex/guide/fastenerbenches/).

::shape{file="forming/riveter.json" views="iso" title="Our heading machine, which makes rivets and the blanks for bolts. It stands between two cast frames, and the end of the driving shaft shows in the near one."}

## Nails from the chimney corner

A wrought nail began as nail rod, a thin strip slit from a flat bar at a mill. In 1789 a speech in the American Congress described country people in Massachusetts who had set up "small forges in their chimney corners", where in winter and in the evenings great quantities of nails were made, "even by children" (Swank p. 133). They took the rod from a merchant and paid him back in nails.

Every nail had to be shaped under a hammer, one after another. The base game's nails still come from the anvil, and in our mod you can go on making them there.

## A plate cut into nails

The way out was to stop forging the nail and cut it. In the 1770s Jeremiah Wilkinson of Rhode Island cut tacks out of sheet iron with a pair of shears and headed them in a vice, and later he made small nails the same way (Swank p. 134 and p. 448). Around 1790 Jacob Perkins of Massachusetts invented a machine for the cutting. Others soon followed, and nail making in the chimney corner "met with a serious check" (Swank p. 133).

The early machines were small, and some did only half of the work. In a nail factory at Brownsville, about 1795, the workman drove the machine with his foot while his hands guided the bar (Swank p. 216). A blacksmith in Pennsylvania in 1818 cut his nails from red-hot iron, let them cool, and headed them one by one with a hammer in a spring vice (Swank p. 449). The machine that lasted was Ezekiel Reed's. His patent of 1798 was for cutting and heading in one operation (Swank p. 448), and an old nail cutter who had seen several kinds at work called it the only one that had succeeded (Swank p. 449).

![A cut-nail machine of about 1850, patented by Ezra Jenks Coates and used at Christiania Spigerverk in Norway. The driving shaft is at the lower left.](images/explained-fasteners-cut-nail-machine.jpg)

::shape{file="forming/nailcutter.json" views="iso" title="Our nail machine. The hot plate goes in at the left, under the hood, the flywheel turns at the back, and the nails fall into the box in front."}

Cutting also changed the iron. A nail needs "neither strength nor the quality of welding", so its iron only had to bend in one direction and be cheap (Overman p. 391). Iron with so much foreign matter in it "that would make it useless for any other purpose" did very well for nails (Overman p. 289). The best shape for it was a long narrow plate. The strips were cut across the plate, so that each nail lay along it and had the fibres of the iron running from head to point (Overman p. 392).

So ours takes a nail plate, which is half of a plate bar cut at the shear, and it goes in hot, as it often did at the real machines (Overman p. 391). Four strokes turn it into one bundle of nails.

::shape{file="forming/nailcutter.json" views="iso" selective="ShaftGroup/*,CutterGroup/*,PieceInWork/*,NailTray/*" title="The nail machine with its frame taken away. The shaft with the flywheel is on top, and the rod at its right end works the cutters below, where the plate comes in from the left."}

## Rivets go in hot

A nail holds wood because the wood grips it. Two iron plates have nothing to grip with, so a rivet holds them with a head on each side. It is a short pin with one head already made. It goes red hot through a hole in both plates, its other end is hammered out into the second head, and as it cools it gets shorter and draws the plates together.

That is why rivets were used where a joint had to be tight as well as strong. It had its limits, though. A long rivet through thick plates was rarely tight except right under the head, and the shrinking could even crack the head (Hawkins p. 93).

In the game rivets go where plate has to hold air or liquid metal: into the riveted pipes and the shells of the [ladles](../machines/ladles.md) you carry. The shell of the [Cornish boiler](../machines/cornish-boiler.md), planned for Alpha 2, will be riveted too.

## One turn, one rivet

To make a rivet you cut a piece off a bar, hold it, and hit the end until it has a head. A heading machine does all three. The clearest description we have found is from 1914 (Hamilton). That is late for our workshop, so we took only the principle from it.

![A rivet in four steps (Hamilton p. 24, Fig. 29). A: the hot bar is pushed against a stop. B: the moving die cuts off a piece and carries it to the fixed die, which holds it. C: the heading tool comes in from the right and forms the head. D: the dies open and a pin pushes out the finished rivet.](images/explained-fasteners-rivet-cycle.jpg)

The die does two jobs here. A die is the block of steel that gives the iron its shape, and one half of it moves. As it closes it shears the piece off, and once closed it grips the piece for the blow. All of this took "one revolution of the flywheel" (Hamilton p. 5), and such a machine threw out forty to seventy pieces a minute (Hamilton p. 25).

::shape{file="forming/riveter.json" views="iso" selective="Base/Bed,RiviterBottom/*,RiviterTop/*,Levers/*,DieRivet/*,ShaftGroup/*,PieceInWork/*" title="Our heading machine without its frames. At the left is the block with the dies, and the ram with the heading tool stands over it. The long lever on top works the ram, and the lower one closes the grip."}

Ours has the same three parts, only the blow comes from above and not from the side. The cutting is left to the shear, which cuts the iron into heading rods beforehand. One hot rod gives a bundle of four rivets in four strokes.

You can also make rivets at the anvil, so you don't need the machine for your first pipes. What you notice is the iron: one ingot forged by hand gives 64 rivets, and the same weight of iron, rolled and cut for the machine, gives 128.

## Bolts for what is cast

Cast iron is brittle, and the blows that close a rivet could break it. So castings were joined with bolts. One coupling for two shafts, for example, was a disc on the end of each, held together by four bolts (Fairbairn Mills II p. 80). We made this a rule: the cast frames of our machines are held by bolts, never by rivets.

A bolt starts like a rivet, with a head pressed on the end of a hot bar. The head is harder to make, though, because it has flat sides for a wrench. In 1818 Micah Rugg, a country blacksmith in Connecticut, held the bar in a block worked by a treadle, drove the end down with a hammer, and sold his bolts at sixteen cents each (Hamilton p. 3). Later machines used dies with two hollows, where the bolt got one blow in the lower and usually two more in the upper (Hamilton p. 11).

The same kind of machine headed both bolts and rivets, and so does ours. With the rivet die it makes rivets, and with the bolt die it makes blanks, which are bolts with a head but no thread. We didn't follow the three blows: a blank takes one stroke, like a rivet.

## The thread

By hand a thread was cut with a screw plate, a hardened steel plate with threaded holes, which was pressed on the end of the bolt and slowly turned (Rose p. 96). In the game you start with one too.

A bolt cutter turns a set of steel cutters, the thread die, and the bolt is held still in a vice that slides up to it. If the bolt turned instead, the machine had to be stopped for every new one. With the bolt standing still, the die could open by itself at the end of the thread and let it go at once. All the bolts then came out threaded to the same length "without care on the part of the operator" (Rose p. 464).

![A power bolt cutter (Rose p. 466, Fig. 1820). Hand wheel M closes the vice L on the bolt, and hand wheel Q moves it along the toothed rack up to the head D, where the die turns.](images/explained-fasteners-bolt-cutter.jpg)

::shape{file="forming/boltcutter.json" views="iso" title="Our bolt cutter, from the other end. The drive and its big gears are at the left, and the two vices with their hand wheels are at the right. A toothed rack for them runs along the edge of the bed."}

Ours has the same vice, the same two hand wheels and the same rack, but twice over. A bolt is no use without a nut, and a nut is threaded from the inside by a tap, a tool that looks like a screw with cutting edges. One spindle therefore carries the die and the one beside it a tap, and each stroke makes one bolt and one nut. In the game a nut always comes in the bundle with its bolt.

What mattered most with such a machine was "to keep the dies sharp and to well lubricate them with oil" (Rose p. 464). Dies that worked all day were sharpened once or twice in that time. We kept this as wear: a thread die of steel lasts for 250 bundles, and an iron screw plate for 25.

## Why does only one of them run by itself?

You load the heading machine and can walk away, but the other two stop as soon as you let go of the button. We took this from the real ones. A header with a heated bar in it fed, cut and headed on its own once it was started (Hamilton p. 25). At the bolt cutter a man had to grip every bolt and run it up to the die. The nail machine needed somebody to feed it, and in 1879 the same old nail cutter still called a reliable self-feeder the only thing it lacked (Swank p. 449).

## What it leaves out

The dies of a real header were kept cold by a constant stream of water (Hamilton p. 10). Ours need no water, and the bolt cutter needs no oil. The rivet die, the bolt die and the nail cutters never wear out. Rivets, bolts and nails also come in one size each.

| | Real | Ours |
|---|---|---|
| **Nail machine, fed with** | narrow plate, often red hot | half a plate bar, hot |
| **Rivet** | one blow, one turn of the flywheel | one stroke |
| **Bolt head** | three blows in double dies | one stroke |
| **Thread die** | sharpened once or twice a day | replaced after 250 bundles |

## Picture credits

- [Coates cut nail machine](https://commons.wikimedia.org/wiki/File:Coates_cut_nail_machine.jpg): Mahlum, public domain.
- Fig. 29: Hamilton, Bolt, Nut and Rivet Forging, p. 24, [Library page](/library/boltnutrivetforg00hamirich/).
- Fig. 1820: Rose, Modern Machine-Shop Practice, p. 466, [Library page](/library/modernmachinesho01roseuoft/).
- The heading machine, the bolt cutter and the nail machine: the shapes the mod ships.
