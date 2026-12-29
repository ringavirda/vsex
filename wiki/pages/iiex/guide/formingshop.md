---
handbook: 18-formingshop
read: "ae6fc21aae"
---

At the helve you beat a bloom into an ingot or a plate. The rolling mill does better: it rolls hot blooms and piles into bar, rod and plate, pass after pass, and the shearing machine cuts that bar to length. Together they give the small stock every fastener machine needs.

:::need
- A turning line shaft
- :item[iiex:diagram-rollingmill] and :item[iiex:diagram-shear], and the castings they give
- The rolls, chocks and screws turned on the :item[iiex:forming-lathe-n]
- The :item[iiex:furnace-hollowfire-n], lit and blown
- :item[iiex:stock-bloom], shingled under a vanilla helve hammer or the :item[iiex:forming-bellyhelve-n]
- Two iron plates, two steel plates and a hammer for the shear blades
:::

:::have
- :pic{name=rollingmill.webp alt="The rolling mill"} :item[iiex:forming-rollingmill-n]
- :pic{name=shear.webp alt="The shearing machine"} :item[iiex:forming-shear-n]
:::

## Build the mill

:::steps
1. **Cast the parts.** Draw the rolling mill diagram, carve its patterns and pour the castings. The standards, the chocks and the pinion stand are worked in the leg vice before they go in.

   ::pic{name=formingshop-01.webp alt="The rolling mill castings laid out in front of the vice bench"}
2. **Lay the frame.** Put the diagram in the vice bench, lay the bed and the bolts and nuts on their shadows, and bolt it with the wrench.

   ::grid{recipe=rollingmill}

   ::pic{name=formingshop-02.webp alt="The vice bench window with the rolling mill diagram, the bed casting and the bolts and nuts laid in"}
3. **Place it.** The mill is five blocks long, three deep and two high. The line shaft joins it at either end. Stock goes in and comes out on the two long sides, so leave room to stand at both.

   ::pic{name=formingshop-03.webp alt="The bed of the rolling mill placed, with the line shaft running toward it"}
4. **Raise the standards.** Keep what a stage takes in your hotbar, hold the wrench and right click the mill.

   :key[rightmouse]

   ::takes{block=forming-rollingmill-n stage=2}

   ::takes{block=forming-rollingmill-n stage=3}

   ::pic{name=formingshop-04.webp alt="The two standards raised on the bed, with the block info listing what the next stage needs"}
5. **Fit the chocks and the drive.** The chocks, the pinion stand and the shafts that carry the drive to the rolls.

   ::takes{block=forming-rollingmill-n stage=4}

   ::takes{block=forming-rollingmill-n stage=5}

   ::takes{block=forming-rollingmill-n stage=6}

   ::takes{block=forming-rollingmill-n stage=7}

   ::pic{name=formingshop-05.webp alt="The chocks, the rolls' drive shafts and the pinion stand fitted to the standards"}
6. **Fit the screws.** The safety caps, then the screws with their nut plates and wrenches.

   ::takes{block=forming-rollingmill-n stage=8}

   ::takes{block=forming-rollingmill-n stage=9}

   ::pic{name=formingshop-06.webp alt="The screws with their wrenches on top of both standards"}
7. **Hang the aprons.** One on each side.

   ::takes{block=forming-rollingmill-n stage=10}

   ::takes{block=forming-rollingmill-n stage=11}

   ::pic{name=formingshop-07.webp alt="The finished rolling mill with its aprons hung"}
:::

The mill takes no rolls and no stock until the last stage is paid.

## Fit a roll set

:::steps
8. **Pair the rolls.** Lay an upper and a lower roll together in the hand grid. Make the :item[iiex:rollset-grooved] first, from an upper and a lower grooved roll: it gives the square bar and all the small stock. The :item[iiex:rollset-flat] takes an upper and a lower flat roll, the :item[iiex:rollset-flatwide] two wide flat rolls.

   ::grid{recipe=rollsets pick=iiex:rollset-grooved}
9. **Fit it.** Hold the set and right click the rolls. To take it off, right click the rolls with a wrench.

   :key[rightmouse]

   ::pic{name=formingshop-09.webp alt="A grooved roll set fitted in the rolling mill, with the block info naming it"}
:::

## Roll a bloom

:::steps
10. **Heat it.** Lay the bloom in the hollow fire until it stands at :value[RollingTempC] C or more.
11. **Look at the mill.** Hold the piece and look at the mill: the block info names the feed side and the next pass.

    ::pic{name=formingshop-11.webp alt="The block info naming the feed side and the next pass while a bloom is held"}
12. **Feed it.** Right click the deck on the feed side. The piece goes through once, comes out thinner and comes to rest on the far deck's table.

    :key[rightmouse]

    ::pic{name=formingshop-12.webp alt="The hot piece lying beyond the far side of the rolling mill after its pass"}
13. **Feed it again.** Pick it up, carry it round to the feed side and feed it again, until the game says it is finished. When it cools between passes, heat it again: cold iron rolls much harder.
:::

Each set makes its own goods from a bloom: the grooved set :item[iiex:squarebar], the flat set :item[iiex:merchantbar], the wide flat set :item[iiex:platebar].

## Pile and weld

:::steps
14. **Lay a pile.** In the hand grid, four merchant bars make an :item[iiex:stock-pile4]. Four merchant bar halves from the shear make an :item[iiex:stock-rodpile]. A square bar rolled from a bloom is No. 1 iron and joins no pile.

   ::grid{recipe=piles pick=4}

   ::grid{recipe=piles pick=6}
15. **Weld it hot.** The wide flat set welds and rolls a four-bar pile into an iron plate. The grooved set welds a rod pile into an iron rod in one pass.

    ::pic{name=formingshop-15.webp alt="The welded rod lying hot behind the rolling mill"}
:::

## Set the gap

Only the wide flat set is screwed down. Before each pass, set the gap the block info gives.

:::steps
16. **Lower the top roll.** Hold right click on the screw at either end of the mill.

    :key[rightmouse]

    ::pic{name=formingshop-16.webp alt="The screw on the wide flat set, with the block info giving the roll gap and the gap of the next pass"}
17. **Raise it.** Hold sneak as well. If the gap is too small, the mill refuses the piece and names the gap it wants.
:::

## Build the shear

:::steps
18. **Lay the frame.** Draw the shearing machine diagram and pour its castings. At the vice bench lay the castings, the iron rods, a turned iron rod and bolts and nuts, and work them with the file and the wrench.

    ::grid{recipe=shear}

    ::pic{name=formingshop-18.webp alt="The vice bench window with the shearing machine diagram, its parts laid in and the file and wrench work listed"}
19. **Place it and pay its stages.** Both stages take the wrench. After the first, the line shaft joins it.

    ::takes{block=forming-shear-n stage=2}

    ::takes{block=forming-shear-n stage=3}

    ::pic{name=formingshop-19.webp alt="The finished shearing machine joined to the line shaft"}
20. **Make the blades.** Two iron plates over two steel plates, and a hammer, in the hand grid.

    ::grid{recipe=shearblade pick=iiex:shearblade-steel}
21. **Fit them.** Hold the blades and right click the nest, where the stock is fed. Sneak and right click it with an empty hand to take them back.

    :key[rightmouse]

    ::pic{name=formingshop-21.webp alt="The shearing machine with its blades fitted"}
22. **Cut.** Hold the stock and right click the nest. Each stroke cuts one piece. Some cuts take two strokes: after the first, let the line pick up speed and right click the nest again. When the block info says the cut waits for the next stroke, click again.

    :key[rightmouse]

    ::pic{name=formingshop-22.webp alt="A hot square bar on the nest of the shearing machine while the blade comes down"}
:::

The shear halves a square bar or a merchant bar, cuts a plate bar into two :item[iiex:nailplate] and a small square into two shaft keys. The small stock is rolled on first, down the grooved set: a square bar rolled on is cut into four :item[iiex:smallsquare], a small square rolled on into four :item[iiex:headingrod], and a four-bar pile into four square bars. While a piece is rolled, the block info says how many passes are left and what the shear cuts from it.

:::wrong
- :msg[rollingmill-info-stalled] The piece is stuck in the rolls. Hold sprint and right click the screw: the top roll lifts and the piece comes back. Heat it well before you try again. Right click the screw to bring the roll down again.
- :msg[rollingmill-info-stalled-nodrive] Go back along the line to the wheel.
- :msg[game:ingameerror-iiex-rollingmill-raised] Right click the screw to lower it.
- :msg[game:ingameerror-iiex-rollingmill-norollset]
- :msg[game:ingameerror-iiex-rollingmill-locked]
- :msg[game:ingameerror-iiex-rollingmill-wontbite]{0="the figure the block info gives"} Lower the top roll again.
- :msg[game:ingameerror-iiex-rollingmill-noreduction] Lower the top roll to the gap the block info gives.
- :msg[game:ingameerror-iiex-rollingmill-wontweld]
- :msg[game:ingameerror-iiex-rollingmill-busy]
- :msg[game:ingameerror-iiex-shear-nobladeset]
- :msg[game:ingameerror-iiex-shear-needsblades]{0="Steel drill bit"} The shear takes blade sets only.
- :msg[iiex:shear-waiting]{0=1 1=2} Right click the nest again for the next stroke.
- :msg[iiex:shear-held-cold] Right click the shear with a wrench to free the piece, and heat it.
:::

:::good
- Sprint and right click on the screw lifts the top roll of every set, not only the wide flat one.
- A piece stuck in the shear comes free when you right click the machine with a wrench.
- A piece that is too cold goes back to rolling heat, or another machine comes off the line. Where no heater takes it, add a flywheel to the line or cut a thinner piece.
:::
