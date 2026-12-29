---
handbook: 21-castironstructure
read: 7a2d673c9d
---

Once the furnaces run, pig iron is the cheapest metal you have, and much of a works can be cast from it. The puddling furnace needs its casing before it lights. Floors of iron plate save the iron you spill, and columns, beams and railings make the works a building.

:::need
- A floor flask, and a pit flask for the columns and beams
- Iron from the :item[iiex:furnace-cupolahearth-n], or pig iron straight from the blast furnace: these are big plain pieces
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

## Case the puddling furnace

:::steps
1. **Cast the plates.** Carve the casing plates pattern from the cast plate diagram and pour :item[iiex:castplate-casing] in the floor flask, two at a time.

   ::pic{item=iiex:castplate-casing}
2. **Cast the buckstays.** :item[iiex:castbuckstay] comes from the structural casting diagram, and goes on over the plates.

   ::pic{item=iiex:castbuckstay}
3. **Finish the brickwork.** A part takes its casing only when all its bricks are laid.

   ::pic{name=castironstructure-03.webp alt="The puddling furnace with all its brickwork laid and no iron on it yet"}
4. **Fit the casing.** Hold a wrench in the off hand and the plates in the main hand, keep bolts and nuts in your inventory, and right click the bricks to be cased. Then do the same with the buckstays.

   :key[rightmouse]

   ::pic{name=castironstructure-04.webp alt="The furnace wall with the plates in hand: the bricks that take the casing are tinted green"}

   ::pic{name=castironstructure-04b.webp alt="The puddling furnace in its plates and buckstays"}
:::

## Lay floors and stairs

:::steps
5. **Cast floor plates.** The cast plate diagram has the pattern of :item[iiex:castplate-chequer] as well.

   ::pic{item=iiex:castplate-chequer}
6. **Make the floor.** In the hand grid, two floor plates over bricks and mortar, with bolts and nuts and a hammer. Lay it round the taps and the canals.

   ::grid{recipe=castironfloor pick=2}

   ::pic{name=castironstructure-06.webp alt="An iron floor on both sides of a brick canal, up to the sand bed"}
7. **Tread the stairs.** Floor plates on a brick stair make :item[iiex:castiron-stairs-fire-up-north-free].

   ::grid{recipe=castironstairs pick=iiex:castiron-stairs-fire-up-north-free}

   ::pic{name=castironstructure-07.webp alt="A brick stair with iron treads leading up to a floor on columns"}
8. **Or open stairs.** A floor grating and two buckstay castings make :item[iiex:castiron-gratestairs-north].

   ::grid{recipe=castirongratestairs}

   ::pic{name=castironstructure-08.webp alt="An open stair of gratings between two buckstays, up to the same floor"}
:::

Iron that spills on an iron floor can be broken out whole. A brick floor loses a quarter of it.

## Put up railings

:::steps
9. **Cast stanchions and newels.** :item[iiex:caststanchion] comes from the structural casting diagram, three to a pour. So does the floor grating, which is ready as it is cast. The newel pattern is on the same diagram, and :item[iiex:castnewel] is poured from it in the pit flask, six to a pour.

   ::pic{item=iiex:caststanchion}
10. **Make a railing.** In the hand grid, a stanchion and iron rods with a hammer.

    ::grid{recipe=castironrailing pick=iiex:castiron-railing-straight}
11. **Set it.** Place it on a floor, and it stands at the edge you aim at. Where two railings meet at a corner, set a newel post on the corner. :item[iiex:castrailing-raking] goes on stairs of any kind, on the side you aim at.

    :key[rightmouse]

    ::pic{name=castironstructure-11.webp alt="Two railings that meet at a newel post on the corner of an iron floor"}

    ::pic{name=castironstructure-11b.webp alt="The floor from outside, railings round its edge and raking railings on the stairs"}
:::

## Raise columns and beams

:::steps
12. **Cast the parts.** The column casting diagram gives a round and a square column, each in a base, a shaft and a head. They are hollow, so each is poured in the pit flask round a dry core; make the core box from the same diagram.

    ::pic{item=iiex:castcolumn-round-shaft}
13. **Cast the fittings.** The flange rings that join the parts and the end plates of a beam are flat castings from the structural casting diagram. The beam itself is poured in the pit flask, or in the long flask with its cope closed.

    ::pic{item=iiex:castflange-round}
14. **Bolt them up.** At the vice bench with no diagram in the slot, lay a column casting with its flange rings, a beam casting with two end plates, or a bracket casting alone. Take the wrench in your main hand and a hammer in the off hand, and hold right click on the bench until it is done.

    :key[rightmouse]

    ::grid{recipe=castironcolumn pick=1}

    ::pic{name=castironstructure-14.webp alt="The vice bench without a diagram: a column shaft and two flange rings"}
15. **Find the place.** Hold the part in your main hand and a wrench in the off hand, with bolts and nuts in your inventory, and look at the place. Right click moves to the next placement that fits.

    :key[rightmouse]

    ::pic{name=castironstructure-15.webp alt="A column shaft in hand over a base, its place shown as a clear shaft on top"}
16. **Fix it.** Sneak and right click fixes the part. A base stands on any solid top, a shaft on a base or another shaft, and a head on either. A beam lies on column heads or on other beams. A :item[iiex:castiron-bracket-n] bolts to a wall.

    :key[shift+rightmouse]

    ::pic{name=castironstructure-16.webp alt="Four columns, round and square, with beams across their heads"}

    ::pic{name=castironstructure-16b.webp alt="Two brackets bolted to a brick wall"}
:::

Columns and beams carry no load, so the building stands without them. Set them where you like.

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
- To take a railing, a newel post, a column part, a beam or a bracket off, hold the wrench in your main hand, then sneak and right click it. A part comes back with its bolts.
- A wall box is made in the hand grid from its casting, bricks and mortar, with a hammer and a chisel.
- Laid too many floors, stairs, wall boxes or railings? Put the block in the hand grid with a hammer to get its parts back.
:::
