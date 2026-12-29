---
handbook: 14-belts
read: c1b92bfbdd
---

A line of shafts runs straight, and your works will not. With gears you turn the line round a corner, with a belt or a pair of line gears you drive a second line beside the first, and by the size of the wheels you choose how fast it turns.

:::need
- A turning line from the breast wheel
- :item[iiex:shaftkey], one for each wheel
- The floor flask and the long flask with its cope
- Leather for a belt
:::

:::have
- :pic{item="iiex:bevelgear"} :item[iiex:bevelgear]
- :pic{item="iiex:pulley-1-main"} :item[iiex:pulley-1-main]
- :pic{item="iiex:pulley-2-main"} :item[iiex:pulley-2-main]
- :pic{item="iiex:linegear-16-main"} :item[iiex:linegear-16-main]
:::

## Turn a corner

:::steps
1. **Draw the gear blank diagram.** Every wheel of this page is cast from :item[iiex:diagram-item-gearblank], in cast iron only, from [the cupola](/current/iiex/guide/cupola/).

   ::pic{name=belts-01.webp alt="The drawing table window with the gear blank diagram chosen"}
2. **Cast the bevel gear blanks.** Pour them in the floor flask.

   ::pic{item=iiex:castgearblankbevel}
3. **Finish the gears.** At the vice bench bore each blank, then turn it, then cut its teeth with a chisel, a hammer in the off hand.

   ::pic{item=iiex:bevelgear}
4. **Fit the first gear on the line.** Hold a gear in your main hand and a hammer in the off hand, aim at the shaft where the line is to turn and sneak and right click. The shaft must rest on a support or stand next to one that does.

   :key[shift+rightmouse]

   ::pic{name=belts-04.webp alt="The preview of a bevel gear on the end of a supported line"}
5. **Lay the new line.** Lay it away from the side of that shaft, at right angles to it.

   ::pic{name=belts-05.webp alt="The first gear on the line and the new line laid at right angles to it"}
6. **Fit the second gear.** Aim it at the side where the new line comes in and fit it the same way. The old line may also run on straight past the corner.

   :key[shift+rightmouse]

   ::pic{name=belts-06.webp alt="Both bevel gears fitted, the line turned round the corner"}
:::

## Drive a line beside it with a belt

:::steps
7. **Cast the pulleys.** A :item[iiex:pulley-1-main] is one block across and is cast whole in the floor flask. A :item[iiex:pulley-2-main] is two blocks across: cast its halves in the long flask under the cope and bolt them together at the vice bench.

   ::pic{item=iiex:castpulley-2-half}
8. **Work the eye.** Drill and file each pulley at the vice bench.

   ::pic{item=iiex:pulley-2-main}
9. **Fit the pulleys.** Fit each on a shaft with the hammer and a key, as you fit a gear. The shaft must hang free there, away from its supports. A size 2 pulley also needs the eight blocks round its shaft clear.

   :key[shift+rightmouse]

   ::pic{name=belts-09.webp alt="A size 2 and a size 1 pulley fitted on shafts that hang free past their supports"}
10. **Cut the belt.** At the vice bench, cut two pieces of leather with a knife to make a :item[iiex:belt].

    ::grid{recipe=belt}
11. **String the belt.** With the belt in hand, right click the first pulley and then the second.

    :key[rightmouse]

    ::pic{name=belts-11a.webp alt="One end of the belt held on the first pulley and its path shown to the second"}

    ::pic{name=belts-11b.webp alt="The belt strung open between the two pulleys"}
12. **Or string it crossed.** Sneak and right click on the second pulley crosses the belt, and the second line then turns the other way. A belt is for benches, machine tools and the shear; it is too weak for a belly helve, which wants line gears.

    :key[shift+rightmouse]

    ::pic{name=belts-12.webp alt="The belt strung crossed between the two pulleys"}
:::

## Join two lines with line gears

:::steps
13. **Cast and cut the line gears.** Cast them in the floor flask, then drill them and cut their teeth at the vice bench.

    ::pic{item=iiex:castlinegearblank-16}
14. **Choose the pair.** Two :item[iiex:linegear-16-main] gears turn both lines at the same speed. An :item[iiex:linegear-21-main] that drives an :item[iiex:linegear-11-main] nearly doubles the speed, and the other way round nearly halves it.

    ::pic{item=iiex:linegear-21-main}
15. **Fit them.** Fit them with the hammer and a key on a shaft with a support at it or beside it. Fit the L11 before its L21. The second line always turns against the first.

    :key[shift+rightmouse]

    ::pic{name=belts-15.webp alt="A size L21 and a size L11 line gear meshing on two lines side by side"}
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where the large wheel or pulley would turn. Step aside.
- :msg[game:placefailure-iiex-bevel-unsupported] Build a support at the corner shaft or beside it.
- :msg[game:placefailure-iiex-pulley-on-support] Move the pulley to a cell of the run that hangs free.
- :msg[game:ingameerror-exlib-belt-notparallel] The two lines must be parallel.
- :msg[game:ingameerror-exlib-belt-reach] The pulleys stand more than eight blocks apart.
- :msg[game:ingameerror-exlib-belt-blocked] The pulleys must face each other with nothing between them.
- :msg[iiex:stroke-held-belt] Shown on a machine: take a machine off the line or fit larger pulleys.
- :msg[game:placefailure-iiex-linegear-unsupported] A line gear sits only on a shaft with a support at it or beside it.
:::

:::good
- A small pulley that drives a large one gives half the speed and twice the pull. A large one driving a small one gives twice the speed and half the pull.
- Two size 2 pulleys hold far more than a pair with a size 1 in it. A slipping belt wears until it snaps, and the pulley's block info shows whether it holds and how worn it is.
- Line gears do not slip.
- Sneak and right click a pulley with an empty hand to take the belt off. A crowbar in the main hand, with sneak and right click, takes any of these wheels off its shaft.
:::
