---
handbook: 05-orehandling
read: "9e7bc6cd85"
---

In vanilla you feed ore straight into a bloomery. A blast furnace is fussier: it wants its ore crushed, mixed with a little lime and brought to the top in measured boxes, with the fuel in boxes of its own. Get this right once and every charge after it is the same easy routine.

:::need
- A pulverizer and the vice bench
- Iron ore, and limestone, chalk or marble. A furnace eats a lot of ore: [Ore seams](/current/iiex/mechanics/ore-seams/) shows where to find plenty
- 3 bricks and 1 mortar, or 6 planks and 2 iron nails and strips, for the floor; 4 more bricks and 1 mortar, or 4 more planks, for its walls
- 2 iron plates, 1 iron rod and a hammer for each charging box
- Plenty of charcoal or coke
:::

:::have
- :pic{block="iiex:ore-beddingfloor-black-n"} :item[iiex:ore-beddingfloor-black-n]
- :pic{item="iiex:chargingbox"} :item[iiex:chargingbox]
- :pic{item="iiex:burden"} :item[iiex:burden]
:::

## Find the ore

A blast furnace eats far more ore than vanilla's small discs can give, so find a seam before you build one. Walk low ground in claystone, shale, sandstone or conglomerate and look for loose ironstone on the grass: a sheet of ore lies under it. [Ore seams](/current/iiex/mechanics/ore-seams/) shows how to find a seam and dig it.

::pic{name=ore-seam-cutaway.webp alt="A block of ground cut open: loose ironstone on the grass, and under it the ironstone seam sloping down into the rock"}

## Crush the ore and the lime

:::steps
1. **Crush the iron ore.** Put it through the vanilla pulverizer.

   ::pic{name=orehandling-01.webp alt="The vanilla pulverizer with its two capped pounders, joined to a wooden axle"}
2. **Crush the lime.** Limestone, chalk and marble all come out of the pulverizer as one item, :item[iiex:crushed-limestone]. It makes no difference which rock you use.

   ::pic{item=iiex:crushed-limestone}
3. **Store fuel.** The furnace burns charcoal or coke. Coke comes from coal in the vanilla coke oven.
:::

## Build the bedding floor

:::steps
4. **Make the floor.** Draw the bedding floor diagram and make the floor at the vice bench, in brick or in planks. If you made the one in planks as your first part, use that.

   ::pic{name=orehandling-04.webp alt="The vice bench with the bedding floor diagram, 3 bricks and mortar laid in, and the brick floor as the result"}
5. **Place it.** It is open at the front, and the burden is thrown out there, so leave that side clear.

   ::pic{name=orehandling-05.webp alt="The brick bedding floor placed, still without walls"}
6. **Build the walls.** Hold the bricks and the mortar and use a trowel, or hold the planks and use a hammer. The floor is ready.

   ::pic{name=orehandling-06.webp alt="The bedding floor with its walls, open at the front"}
:::

## Lay a bed

:::steps
7. **Lay the ore.** Hold crushed iron ore, then sneak and right click on the floor to lay one. Hold sprint as well to lay the whole stack.

   :key[shift+rightmouse] :key[ctrl+shift+rightmouse]

   ::pic{name=orehandling-07.webp alt="Crushed iron ore laid on the bedding floor, more of it in the hand"}
8. **Lay the lime on top.** Do the same with the crushed limestone.

   ::pic{name=orehandling-08.webp alt="A layer of crushed limestone on top of the ore, more of it in the hand"}
9. **Check the mix.** Look at the floor. Its block info shows how much ore and lime lie there and the flux the bed will dig at. Aim for about 5%, 3 lime to 57 ore: anything over 3% and up to 8% is *standard*. Less is *under-fluxed*, more is *over-fluxed*. A blast furnace on coke takes 4.5% to 20%, and one fed outside its band runs colder; short of lime it also loses iron to the slag, and over it makes more slag.

   ::pic{name=orehandling-09.webp alt="The bed with its block info: ore 57, lime 3, digs as burden at 5% flux, standard"}
10. **Take some back, if you laid too much.** Right click the floor with an empty hand to take one item off the top. With sprint held you take a stack.

    :key[rightmouse] :key[ctrl+rightmouse]
:::

## Dig the burden

:::steps
11. **Dig with a shovel.** Hold left click on the floor. Each dig cuts through every layer at once and throws out up to :value[BeddingFloorDigItems] :item[iiex:burden].

    :key[leftmouse]

    ::pic{name=orehandling-11.webp alt="The bed cut at the front, the ore under the lime laid open"}
12. **Dig the bed empty.** Six laid items give one burden, so a bed of 60 digs out as 10. Once you have cut it, the floor takes nothing new until the last of it is out.

    ::pic{name=orehandling-12.webp alt="The bed nearly dug out, its block info showing 20 of 100 burden left"}
:::

## Fill the charging boxes

:::steps
13. **Make a charging box.** Put the bedding floor diagram in the vice bench's diagram slot, lay 2 iron plates and 1 iron rod on it, and work them with a hammer.

    ::pic{name=orehandling-13.webp alt="The vice bench with the bedding floor diagram, 2 iron plates and an iron rod laid in, and the charging box as the result"}
14. **Fill it with burden.** Hold the box and right click the bed. The box fills straight from the cut, and nothing falls on the floor.

    :key[rightmouse]

    ::pic{name=orehandling-14.webp alt="A charging box filled with burden in front of the bed"}
15. **Fill it with fuel.** Hold the box, put charcoal or coke in your off hand and right click. You can also right click a vanilla coal pile with the box.

    :key[rightmouse]

    ::pic{name=orehandling-15.webp alt="A charging box filled with charcoal in the hand"}
16. **Fill each box to the top.** A furnace door takes a box only when it is full; the cupola's door also takes metal and fuel by hand, a piece a click. A box holds one load at a time: burden, charcoal, coke or metal. Only metals may be mixed in it. To empty a wrong load, set the box down with sneak and right click, then sneak and right click it with an empty hand.

    :key[shift+rightmouse]

    ::pic{name=orehandling-16.webp alt="Three charging boxes on the ground, filled with burden, charcoal and coke"}
:::

:::wrong
- :msg[game:ingameerror-iiex-beddingfloor-shovel] You right clicked with the shovel. Digging is a held left click.
- :msg[game:ingameerror-iiex-beddingfloor-cut] The bed has been dug into. Dig it out to the end, then lay the next one.
- :msg[game:ingameerror-iiex-beddingfloor-full] Dig this bed before you lay more.
- :msg[game:ingameerror-iiex-beddingfloor-takes-burden] Only crushed iron ore, crushed limestone and burden go on a burden bed.
- :msg[game:ingameerror-iiex-chargingbox-notstock] A charging box is for furnace loads only.
- :msg[game:ingameerror-iiex-chargingbox-full] The box holds its full measure. Take it to the furnace.
:::

:::good
- A shovel never breaks the floor. Any other tool does: the bed lying on it spills out, and the floor gives back what it was built from.
- A box takes 12 items of burden or fuel, or 750 units of metal, and a dig throws out up to :value[BeddingFloorDigItems]. Whatever the box leaves stays in the bed for the next one.
:::
