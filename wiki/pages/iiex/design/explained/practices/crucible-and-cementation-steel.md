---
public: true
mods: [iiex]
stage: "Steel"
order: 1110
covers: ["iiex:steelcrucible-*", "iiex:ingot-cruciblesteel", "iiex:furnace-cruciblecore-*", "iiex:furnace-cruciblehearth-*"]
---

# Cementation and crucible steel

Wrought iron is tough, but a knife made of it goes blunt quickly, because there is almost no carbon in it. To make steel, a little carbon had to be put back, about one part in a hundred. Sheffield did this in two steps. First the bars were baked in charcoal for more than a week, which is called cementation. Later a second step was added, and the baked bars were melted in a clay pot, the crucible. The base game already has the first step, its stone coffin. The crucible furnace isn't in the mod yet; it is planned for alpha 2. This page is about why one step wasn't enough, and what our furnace will keep of the second.

![A converting furnace that still stands on Doncaster Street in Sheffield. The brick cone is a hollow chimney, and the bars were baked in chests inside its foot.](images/explained-crucible-and-cementation-steel-furnace-photo.jpg)

## Iron baked in charcoal

Iron takes up carbon without melting, if it lies in charcoal at a red heat and no air gets to it. This was an old trade. Reaumur described it well in 1722, and the furnaces he drew were much like the ones Sheffield still used in Percy's time (Percy p. 768).

The bars lay in a long chest of fire brick, in layers with charcoal between them, and the top was sealed (Percy pp. 769-770). The fire was outside. It burned under the chests, and its flues led the heat round them on all sides (Percy p. 768).

![A converting furnace cut across, from Percy's Fig. 211 (Percy p. 771), with our labels. The orange line is the way of the fire gas. It goes round the two chests a and out at the short chimneys e, and it never touches the bars.](images/explained-crucible-and-cementation-steel-converting-section.jpg)

It took so long because the carbon creeps in from the surface, only about 3 mm in a day (Campbell p. 94). Steel for springs needed 7 days at a red heat, and steel that was going to be melted needed 9 to 10. Then the furnace cooled for several days more before a man could go in (Percy p. 771).

The stone coffin of the base game works in the same way. Iron and coke or charcoal lie in it in layers, under a lid, with the fire outside. It holds 16 ingots, and they need 160 hours of heat, which is between six and seven days.

## Blisters, and the slag inside

The bars came out covered with hollow blisters, some as small as peas and some more than 2 cm across. That's where the name blister steel comes from. A bar that had been tough before was now "brittle, and may be easily broken across" (Percy p. 772). So the men broke every bar and sorted the pieces by how the break looked, because no two bars had taken up quite the same carbon (Percy pp. 771-772).

Sorting didn't help against the other fault. Wrought iron always has threads of slag in it, left from the [puddling](puddling.md), and baking doesn't remove them. In a rail or a bolt they do little harm. In a thin cutting edge they are weak places, and Campbell calls them "of fatal moment in the manufacture of edged tools" (Campbell p. 94).

One cure was the hammer. Pieces of blister steel were drawn out, piled on each other, welded together and drawn out again. That spread the slag and evened out the carbon. It was called shear steel, because the blades of the big shears for cutting woollen cloth were made of it (Percy p. 859). You can do this in the base game: a hot blister steel ingot is forged into shear steel on the anvil.

But the slag was still in there, only finer. To get rid of it, the steel had to be melted.

## Huntsman's pot

The man who managed it was Benjamin Huntsman, a clockmaker from Doncaster (Percy p. 829). He began to melt steel near Sheffield "about the year 1740" (Bauerman p. 356). Melting freed the steel from its slag (Campbell p. 94) and evened out the carbon, so the ingots had a "perfectly uniform composition throughout" (Percy p. 828).

He kept his process "rigidly secret as long as possible". The story in Sheffield was that a rival came to his door dressed as a beggar on a snowy night, asked to warm himself, and saw how it was done. Percy tells it too, and says it may be a myth (Percy p. 829).

## Why a pot, and not a cupola?

A [cupola](../machines/cupola.md) melts far more metal with less trouble, but in it the metal drips through the burning coke. Cast iron can bear that. Steel can't, because it would take up carbon from the fuel and turn into something else. Percy says that cupolas "cannot be employed for the purpose", even with the purest charcoal (Percy p. 838).

In a pot with a lid the steel never touches the fuel. The pot was made of fire clay, and it stood in a small square pit full of burning coke. The top of the pit was level with the floor of the shop, and a loose cover of fire brick lay over it (Percy p. 830). A chimney about 12 m high pulled the air through (Bauerman p. 356), so no blower was needed. From a cellar underneath, people could reach the grate and the ashes.

![A shop for melting steel, from Percy's Fig. 215 (Percy p. 831), with our labels. The melting pits are along both walls, and their tops are level with the floor. The cellars are below, and the chimneys go up in the walls.](images/explained-crucible-and-cementation-steel-melting-section.jpg)

The pits were in the floor because of the pots. A man stood over the hole with wet sacking round his legs, took hold of the pot with tongs and lifted it out with "one good hoist" (Percy p. 836).

::shape{file="furnaces/crucible-furnace/furnace-cruciblehearth-proposed.json" views="iso" selective="Stage0/*,Stage1/*,Stage3/*,Stage4/*,Pots/*,Coke/*" title="Our drawing of the coming furnace, one side taken away: two holes, two pots in each with coke round them, the ash pits below."}

Our furnace will be built like this. It will have two holes sunk in the floor with two pots in each, as in the Sheffield of Percy's day. Huntsman himself had put only one pot in a hole (Percy p. 830). Sheffield built its holes in rows of six, and if you want more steel in the game, you'll be able to build more furnaces.

The cellar will be there too, for the air and the ashes. The chimney isn't in the drawing. We plan it 10 blocks high, so this furnace won't need steam or a water wheel either.

## Waiting until the steel is quiet

Just after it has melted, the steel is still working in the pot, because rust, slag and a little air have gone in with it. The melters wanted ingots without blowholes, so they left the pot in the fire until the metal "lies quiet and 'dead'" (Campbell p. 95). Our steel will have to stand a little after it has melted, too.

The only control will be the brick cover. While it is off, cold air gets in over the fire and the pots only warm up. With the cover on, the chimney pulls through the coke and the steel melts. You'll lift out each pot with tongs and pour it by hand.

Clay doesn't last long in such heat. "A pot will last three meltings, but each time with a diminished charge" (Percy p. 836). The empty pot went straight back into the fire while it was still hot. We plan to keep both. Our pot will be made of fireclay and will be used up after three meltings, with a bit less steel in it each time.

## What it is worth

This was dear steel. It had gone through two furnaces and more than a week of fire, and each melting gave only about 20 kg from a pot. Bauerman counts three to three and a half tons of coke for a ton of ingots (Bauerman p. 359). So it was used where the edge mattered, and other work was done with cheaper steel.

We want the same choice in the game. An ingot of blister steel makes a whole ingot of shear steel on the anvil. In the pot about a tenth of it will be lost, and you'll spend coke and pots as well. For that, axes, knives and other tools with an edge will last about a third longer than ones of ordinary steel. Hammers and spears will gain so little that shear steel stays the better use for them.

Nothing else will depend on it. Where a machine needs a steel tool, the steel of the base game will do as well. The pot will also take steel scrap, so worn cutters can become good steel again.

## The real furnace and ours in figures

| | Real crucible furnaces | Ours, planned |
|---|---|---|
| **Pots in one hole** | two, Huntsman one (Percy p. 830) | two |
| **Height of the chimney** | about 12 m (Bauerman p. 356) | 10 m |
| **Meltings from one pot** | three (Percy p. 836) | three |
| **Steel in the pot, each time** | 20, 18 and 16 kg (Percy p. 836) | 110, 100 and 90 units |
| **Time for the first melting** | 4 to 6 hours (Bauerman p. 359) | 5 hours |
| **Time for the next two** | 2 to 2.5 hours each (Bauerman p. 359) | 2.5 hours each |

## What came after it

A pot can only be as big as a man can lift. For rails and plates people needed steel by the ton, and that came with the [Bessemer converter](../machines/bessemer-converter.md) and the [open-hearth furnace](../machines/open-hearth-furnace.md). The crucible kept its place for cutlery and tools. How the other kinds of iron and steel stand beside it is told in the [metal ladder](../materials/metal-ladder.md).

## Picture credits

- [Converting furnace, Doncaster Street, Sheffield](https://commons.wikimedia.org/wiki/File:Cementation_furnace,_Sheffield.jpg): Mick Knapton, CC BY-SA 3.0.
- Figs. 211 and 215: Percy, Metallurgy: Iron and Steel, pp. 771 and 831, [Library page](/library/metallurgyartex02percgoog/). The labels are ours.
- The coming furnace: our own drawing.
