---
handbook: 05-orehandling
read: "9e7bc6cd85"
---

In vanilla you feed ore straight into a bloomery. A blast furnace is fussier: it wants its ore crushed, mixed with a little lime and brought to the top in measured boxes, with the fuel in boxes of its own. Get this right once and every charge after it is the same easy routine.

:::need
- A pulverizer and the vice bench
- Iron ore, and limestone, chalk or marble
- 3 bricks and 1 mortar, or 6 planks and 2 iron nails and strips, for the floor; 4 more bricks and 1 mortar, or 4 more planks, for its walls
- 2 iron plates, 1 iron rod and a hammer for each charging box
- Plenty of charcoal or coke
:::

:::have
- :pic{block="iiex:ore-beddingfloor-black-n"} :item[iiex:ore-beddingfloor-black-n]
- :pic{item="iiex:chargingbox"} :item[iiex:chargingbox]
- :pic{item="iiex:burden"} :item[iiex:burden]
:::

## Crush the ore and the lime

:::steps
1. **Crush the iron ore.** Put it through the vanilla pulverizer.
2. **Crush the lime.** Limestone, chalk and marble all come out of the pulverizer as one item, :item[iiex:crushed-limestone]. It makes no difference which rock you use.

   ::pic{item=iiex:crushed-limestone}
3. **Store fuel.** The furnace burns charcoal or coke. Coke comes from coal in the vanilla coke oven.
:::

## Build the bedding floor

:::steps
4. **Make the floor.** Draw the bedding floor diagram and make the floor at the vice bench, in brick or in planks. If you made the one in planks as your first part, use that.
5. **Place it.** It is open at the front, and the burden is thrown out there, so leave that side clear.

   ::pic{name=beddingfloor-1.webp alt="The bedding floor, placed"}
6. **Build the walls.** Hold the bricks and the mortar and use a trowel, or hold the planks and use a hammer. The floor is ready.

   ::pic{name=beddingfloor.webp alt="The bedding floor with its walls"}
:::

## Lay a bed

:::steps
7. **Lay the ore.** Hold crushed iron ore, then sneak and right click on the floor to lay one. Hold sprint as well to lay the whole stack.

   :key[shift+rightmouse] :key[ctrl+shift+rightmouse]
8. **Lay the lime on top.** Do the same with the crushed limestone.
9. **Check the mix.** Look at the floor. Its block info shows how much ore and lime lie there and the flux the bed will dig at. Aim for about 5%, 3 lime to 57 ore: anything over 3% and up to 8% is *standard*. Less is *under-fluxed*, more is *over-fluxed*. A blast furnace on coke takes 4.5% to 20%, and one fed outside its band runs colder; short of lime it also loses iron to the slag, and over it makes more slag.
10. **Take some back, if you laid too much.** Right click the floor with an empty hand to take one item off the top. With sprint held you take a stack.

    :key[rightmouse] :key[ctrl+rightmouse]
:::

## Dig the burden

:::steps
11. **Dig with a shovel.** Hold left click on the floor. Each dig cuts through every layer at once and throws out up to :value[BeddingFloorDigItems] :item[iiex:burden].

    :key[leftmouse]
12. **Dig the bed empty.** Six laid items give one burden, so a bed of 60 digs out as 10. Once you have cut it, the floor takes nothing new until the last of it is out.
:::

## Fill the charging boxes

:::steps
13. **Make a charging box.** Put the bedding floor diagram in the vice bench's diagram slot, lay 2 iron plates and 1 iron rod on it, and work them with a hammer.
14. **Fill it with burden.** Hold the box and right click the bed. The box fills straight from the cut, and nothing falls on the floor.

    :key[rightmouse]
15. **Fill it with fuel.** Hold the box, put charcoal or coke in your off hand and right click. You can also right click a vanilla coal pile with the box.

    :key[rightmouse]
16. **Fill each box to the top.** A furnace door takes a box only when it is full; the cupola's door also takes metal and fuel by hand, a piece a click. A box holds one load at a time: burden, charcoal, coke or metal. Only metals may be mixed in it. To empty a wrong load, set the box down with sneak and right click, then sneak and right click it with an empty hand.

    :key[shift+rightmouse]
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
