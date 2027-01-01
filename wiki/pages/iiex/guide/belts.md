---
handbook: 14-belts
read: "13d22386ce"
---

Taking shafts to every machine can get very expensive, especially when the machines stand away from the line and on different levels. You have to cast and finish every shaft, and each one takes a little of the line's pull through friction. That's why it's often easier to connect a machine with a belt, which runs between two parallel pulleys. It reaches eight blocks to the side, up or down without any shafts in between, and it takes nothing from the line itself.

This page shows how to drive a machine with a belt, and what to do for the few machines that are too heavy for one.

:::need
- A turning line from the breast wheel
- :item[iiex:shaftkey], one for each wheel
- The floor flask and the long flask with its cope
- Leather for a belt
:::

:::have
- :pic{item="iiex:pulley-1-main"} :item[iiex:pulley-1-main]
- :pic{item="iiex:pulley-2-main"} :item[iiex:pulley-2-main]
- :pic{item="iiex:linegear-16-main"} :item[iiex:linegear-16-main]
:::

## Driving a machine with a belt

:::steps
1. **Draw the shaft and gear blank diagram.** You'll need the :item[iiex:diagram-item-gearblank] for every wheel on this page, because it has the patterns for all of them. Whichever wheel you cast, use cast iron from [the cupola](/current/iiex/guide/cupola/), because they can't be made from any other metal.

   ::pic{name=belts-01.webp alt="The drawing table window with the shaft and gear blank diagram chosen"}
2. **Cast the pulleys.** You need two pulleys, the wheels that a belt runs on: one for the line that already turns, and one for the shaft that will drive the machine. That shaft is your second line, even if it's only a couple of shafts long, and it has to run parallel to the first. There are two sizes to choose from, so read about speed and pull at the end of this page before you cast them. The :item[iiex:pulley-1-main] is one block across, and you can cast it whole in the floor flask. The :item[iiex:pulley-2-main] is two blocks across, so you have to cast it as two halves in the long flask under the cope and bolt them together at the vice bench.

   ::pic{item=iiex:castpulley-2-half}
3. **Work the eye.** Before you can put a pulley on a shaft, you have to work its eye, which is the hole for the shaft. Drill and file it at the vice bench on every pulley.

   ::pic{item=iiex:pulley-2-main}
4. **Fit the pulleys.** Put one pulley on each line. Hold it in your main hand and a hammer in your off hand, aim at the shaft, and sneak and right click. That uses up one shaft key. You need a shaft that hangs free, away from its supports. For a size 2 pulley, check that the eight blocks around its shaft are clear as well.

   :key[shift+rightmouse]

   ::pic{name=belts-09.webp alt="A size 2 and a size 1 pulley fitted on shafts that hang free past their supports"}
5. **Cut the belt.** Now you need the :item[iiex:belt] itself. To make one, cut two pieces of leather with a knife at the vice bench.

   ::grid{recipe=belt}
6. **String the belt.** To put the belt on, hold it and right click the first pulley, then the second. After the first click you'll see the path the belt is going to take.

   :key[rightmouse]

   ::pic{name=belts-11a.webp alt="One end of the belt held on the first pulley and its path shown to the second"}

   ::pic{name=belts-11b.webp alt="The belt strung open between the two pulleys"}
7. **Or string it crossed.** If you want the second line to turn the other way, sneak while you right click the second pulley, and the belt will cross over.

   :key[shift+rightmouse]

   ::pic{name=belts-12.webp alt="The belt strung crossed between the two pulleys"}
:::

## When a belt isn't enough

A belt is strong enough for benches and machine tools, but the shear makes it slip on most cuts, and a belly helve is too heavy for it. The simplest way out is to put the shear right on the main line, because then you don't have to join anything.

If a heavy machine needs a second line, you can use line gears, which don't slip. They cost more, though: a pair of the same size takes three times as much iron as a pair of small pulleys, you have to cut teeth on each gear, and you lose 2% of the pull where they mesh.

:::steps
8. **Cast and cut the line gears.** Lay the two lines right next to each other. Then cast the gears in the floor flask, drill them and cut their teeth at the vice bench.

   ::pic{item=iiex:castlinegearblank-16}
9. **Choose the pair.** Which gears you need depends on how fast you want the second line. With two :item[iiex:linegear-16-main] gears, both lines turn at the same speed. If a :item[iiex:linegear-21-main] drives a :item[iiex:linegear-11-main], the second line turns nearly twice as fast, and the other way round, it turns at about half the speed.

   ::pic{item=iiex:linegear-21-main}
10. **Fit them.** Use the hammer and a key again, but unlike a pulley, a line gear needs a shaft that has a support at it or next to it. If you're using an L11 and an L21, fit the L11 first, and clear the blocks around the shaft of the L21. Once both are on, you'll see the second line turn the opposite way to the first. It always does that with line gears, so keep it in mind if your machine has to turn a certain way.

    :key[shift+rightmouse]

    ::pic{name=belts-15.webp alt="A size L21 and a size L11 line gear meshing on two lines side by side"}
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing where the large wheel or pulley would turn. Step aside, or lead the animal away, and try again.
- :msg[game:placefailure-iiex-pulley-on-support] There's no room for a pulley where the shaft rests on its support, so move it to a shaft that hangs free.
- :msg[game:ingameerror-exlib-belt-notparallel] You can only string a belt between two parallel lines.
- :msg[game:ingameerror-exlib-belt-reach] The pulleys are more than eight blocks apart, so you have to bring the lines closer together.
- :msg[game:ingameerror-exlib-belt-blocked] The pulleys must face each other with nothing between them.
- :msg[iiex:stroke-held-belt] You'll see this on a machine that needs more than the belt can carry. Take a machine off the line or fit larger pulleys.
- :msg[game:placefailure-iiex-linegear-unsupported] Move the line gear to a shaft with a support at it or next to it, or build a support there.
:::

:::good
- You can trade speed for pull with two pulleys of different sizes. If a small pulley drives a large one, the second line gets half the speed and twice the pull. If a large one drives a small one, it gets twice the speed and half the pull.
- If your belt slips, don't leave it like that, because it wears out until it snaps. The pulley's block info shows whether the belt is holding and how worn it is. Two size 2 pulleys can carry far more than a pair with a size 1 in it, so larger pulleys often help.
- To take the belt off, sneak and right click a pulley with an empty hand. To take any of these wheels off its shaft, do the same with a crowbar in your main hand.
:::
