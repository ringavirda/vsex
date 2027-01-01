---
handbook: 21-castironstructure
read: "0f9d6bb582"
---

Once your furnaces are running, pig iron is cheap, and you can cast a good part of your workshop from it: the casing the puddling furnace needs, floors that let you recover spilled iron, and columns, beams and railings for the building itself.

:::need
- A floor flask, and a pit flask for the columns and beams
- Iron from the :item[iiex:furnace-cupolahearth-n], or pig iron straight from the blast furnace, since these are big plain pieces
- :item[iiex:diagram-item-plate], :item[iiex:diagram-item-structural] and :item[iiex:diagram-item-column]
- Bolts and nuts, cut by hand or on the :item[iiex:forming-boltcutter-s], a wrench and a hammer
- Bricks and mortar for floors and wall boxes, iron rods for railings
:::

:::have
- :pic{name=castcolumn.webp alt="Two cast iron columns with a beam between them"} :item[iiex:castiron-column-round-shaft]
- :pic{item="iiex:castplate-casing"} :item[iiex:castplate-casing]
- :pic{block="iiex:castiron-floor-fire"} :item[iiex:castiron-floor-fire]
- :pic{block="iiex:castiron-beam-n"} :item[iiex:castiron-beam-n]
:::

## Casing the puddling furnace

The casing is worth doing first, because you can't light [the puddling furnace](/current/iiex/guide/puddlingfurnace/) without it.

:::steps
1. **Cast the plates.** The casing is made up of two kinds of castings, and the plates are the first. Cut the casing plates pattern from the cast plate diagram and pour :item[iiex:castplate-casing] in the floor flask. You get two from each pour.

   ::pic{item=iiex:castplate-casing}
2. **Cast the buckstays.** The second kind are buckstays, iron bars that go over the plates. The pattern for :item[iiex:castbuckstay] is on the structural casting diagram.

   ::pic{item=iiex:castbuckstay}
3. **Finish the brickwork.** You bolt the casing to the bricks, so before you can fit it on a part of the furnace, you need to lay all the bricks of that part.

   ::pic{name=castironstructure-03.webp alt="The puddling furnace with all its brickwork laid and no iron on it yet"}
4. **Fit the casing.** Hold the plates in your main hand and a wrench in your off hand, and keep bolts and nuts in your inventory. Right click the bricks you want to cover. When the plates are on, do the same with the buckstays.

   :key[rightmouse]

   ::pic{name=castironstructure-04.webp alt="The furnace wall with the plates in hand: the bricks that take the casing are tinted green"}

   ::pic{name=castironstructure-04b.webp alt="The puddling furnace in its plates and buckstays"}
:::

## Floors that save spilled iron

Sooner or later some iron spills next to a tap or a canal. When you break it out of a brick floor, you lose a quarter of it, but from an iron floor you get all of it back. That's why it's worth laying one wherever iron is likely to spill.

:::steps
5. **Cast floor plates.** An iron floor is covered with :item[iiex:castplate-chequer]. Their pattern is on the cast plate diagram, like the one for the casing.

   ::pic{item=iiex:castplate-chequer}
6. **Make the floor.** In the hand grid, put two floor plates over bricks and mortar, with bolts and nuts and a hammer. Then lay the floor around your taps and canals.

   ::grid{recipe=castironfloor pick=2}

   ::pic{name=castironstructure-06.webp alt="An iron floor on both sides of a brick canal, up to the sand bed"}
7. **Or cast an open floor.** There's also an open floor, the :item[iiex:castiron-grating]. You don't have to put it together, because you can use it just as it comes out of the flask. Its pattern is on the structural casting diagram.
:::

## Stairs

You can make stairs from either floor.

:::steps
8. **Tread the stairs.** With floor plates, you can give a brick stair iron treads. Put two of them on the stair in the hand grid, with bolts and nuts and a hammer, and you get :item[iiex:castiron-stairs-fire-up-north-free].

   ::grid{recipe=castironstairs pick=iiex:castiron-stairs-fire-up-north-free}

   ::pic{name=castironstructure-07.webp alt="A brick stair with iron treads leading up to a floor on columns"}
9. **Or make open stairs.** If you'd rather have open stairs, use a floor grating and two buckstay castings instead. In the hand grid, with bolts and nuts and a hammer, they give you :item[iiex:castiron-gratestairs-north].

   ::grid{recipe=castirongratestairs}

   ::pic{name=castironstructure-08.webp alt="An open stair of gratings between two buckstays, up to the same floor"}
:::

## Railings

To keep yourself from walking off a high floor or stairs, you can put up a railing along the edge.

:::steps
10. **Cast the stanchions.** The stanchions are the uprights of a railing, and their pattern is on the structural casting diagram. You can pour :item[iiex:caststanchion] in the floor flask, three to a pour.

    ::pic{item=iiex:caststanchion}
11. **Make a railing.** A stanchion isn't a railing yet, because it needs its rails. Combine it with iron rods and a hammer in the hand grid.

    ::grid{recipe=castironrailing pick=iiex:castiron-railing-straight}
12. **Set it.** When you place the railing on a floor, it stands on the edge you aim at. For stairs, you need a :item[iiex:castrailing-raking] instead, which you also make from a stanchion, iron rods and a hammer. It fits stairs of any kind and goes on the side you aim at.

    :key[rightmouse]

    ::pic{name=castironstructure-11b.webp alt="The floor from outside, railings round its edge and raking railings on the stairs"}
13. **Close the corners.** Where two railings on a floor meet at a corner, you can join them with a newel post. The pattern for :item[iiex:castnewel] is on the structural casting diagram too, but you need to pour them in the pit flask, where you get six from each pour.

    ::pic{name=castironstructure-11.webp alt="Two railings that meet at a newel post on the corner of an iron floor"}
:::

## Taking spare blocks apart

If you've made too many floors, iron-tread stairs or railings, you can take a spare one apart: put it in the hand grid with a hammer. You get back the casting and the brick, brick stair or rod, but you lose the mortar and the bolts, so it's best not to make more than you need.

## Casting columns and beams

Columns and beams are only for looks. They don't hold anything up in the game, and your building won't come down without them. So it's best to cast them once you have iron to spare, and you can put them wherever you like.

:::steps
14. **Cast the column.** A column has three parts: a base at the bottom, a shaft, which is the post itself, and a head on top. The column casting diagram has all three for a round column and for a square one. They're hollow, so you need to pour them in the pit flask with a dry sand core inside. You can make the core box from the same diagram.

    ::pic{item=iiex:castcolumn-round-shaft}
15. **Cast the beam.** You can pour the :item[iiex:castiron-beam-n] in the pit flask as well, or in the long flask with its cope closed.
16. **Cast the fittings.** To join the parts of a column, you also need flange rings, and for a beam you need end plates. Both are flat castings from the structural casting diagram.

    ::pic{item=iiex:castflange-round}
:::

## Putting the castings together

:::steps
17. **Bolt them up.** Before you can set a part up, you have to put it together at the vice bench. You don't need a diagram for this, so leave the diagram slot empty. Lay out one of these: a column casting with its flange rings, a beam casting with two end plates, or a bracket casting alone. Then hold the wrench in your main hand and a hammer in your off hand, and hold right click on the bench until it's done.

    :key[rightmouse]

    ::grid{recipe=castironcolumn pick=1}

    ::pic{name=castironstructure-14.webp alt="The vice bench without a diagram: a column shaft and two flange rings"}
:::

## Setting up the building

:::steps
18. **Find the place.** You bolt these parts in place in the same way as pipe. Hold the part in your main hand and a wrench in your off hand, keep bolts and nuts in your inventory, and look at the place where you want it. Each right click shows the next position it can go in.

    :key[rightmouse]

    ::pic{name=castironstructure-15.webp alt="A column shaft in hand over a base, its place shown as a clear shaft on top"}
19. **Fix it.** When you see the position you want, sneak and right click to fix the part in place. You need to build a column from the bottom up: a base can stand on any solid top, a shaft goes on a base or another shaft, and a head goes on either. After that you can lay beams on the column heads or on other beams.

    :key[shift+rightmouse]

    ::pic{name=castironstructure-16.webp alt="Four columns, round and square, with beams across their heads"}
:::

## Where a beam meets a wall

:::steps
20. **Put a bracket under it.** You don't need a column where a beam comes up to a wall. You can put a :item[iiex:castiron-bracket-n] under the end of the beam instead, and bolt it straight to the wall.

    ::pic{name=castironstructure-16b.webp alt="Two brackets bolted to a brick wall"}
21. **Or run it into the wall.** If you want the beam to look as if it's fixed in the wall itself, use a :item[iiex:castiron-wallbox-fire-n] there. It's a brick block with a cast iron frame that goes into the wall in place of an ordinary brick. You make one in the hand grid from its casting, bricks and mortar, with a hammer and a chisel. If you have one too many, you can take it apart with a hammer, just like a floor.
:::

:::wrong
- :msg[game:placefailure-iiex-casingwrench]
- :msg[game:placefailure-iiex-casingunbuilt]
- :msg[game:placefailure-iiex-casingnone]
- :msg[game:placefailure-iiex-casingdone]
- :msg[game:ingameerror-iiex-ignitecasing]
- :msg[game:placefailure-iiex-railnotstair]
- :msg[game:placefailure-iiex-stairrailtaken]
- :msg[game:placefailure-iiex-railingneedsnewel]
- :msg[game:placefailure-iiex-bracket-needwall]
:::

:::good
- If you've put a railing, a newel post, a column part, a beam or a bracket in the wrong place, you can take it down again. Hold the wrench in your main hand, then sneak and right click it, and you get the part and its bolts back.
:::
