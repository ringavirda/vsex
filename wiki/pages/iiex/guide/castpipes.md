---
handbook: 22-castpipes
read: dd10bfef7b
---

Your first air main was riveted: iron plates and rivets, the same pipe for every run. Cast pipe does the same work, carries as much air and joins riveted pipe in one run, but it costs pig iron or cast iron and more work in sand instead of plates. Change to it when a second furnace or a long run is to be built and your plates are wanted elsewhere.

:::need
- Iron from the :item[iiex:furnace-cupolahearth-n] to pour, and a pit flask; pig iron straight from the blast furnace also serves
- :item[iiex:diagram-pipe-cast]
- Pattern boards, a knife, green sand and a hammer
- Bolts and nuts and a wrench
- For a passthrough: a cast straight piping, bricks and a hammer, in the hand grid
:::

:::have
- :pic{item="iiex:castpipe-straight"} :item[iiex:castpipe-straight]
- :pic{block="iiex:pipe-cast-straight-ns"} :item[iiex:pipe-cast-straight-ns]
- :pic{block="iiex:pipe-cast-passthrough-fire-ns"} :item[iiex:pipe-cast-passthrough-fire-ns]
- :pic{item="iiex:pipecap-cast"} :item[iiex:pipecap-cast]
:::

## Make the pattern and the cores

:::steps
1. **Draw the diagram.** It gives every pattern and every core box. Begin with the straight, because a run is mostly straights.

   ::pic{name=castpipes-01.webp alt="The drawing table with the cast pipe diagram picked"}
2. **Cut the pattern and the core box.** At the vice bench, from pattern boards with a knife. The pattern shapes the outside of the pipe, and the core keeps the bore open.

   ::pic{name=castpipes-02.webp alt="Two pattern boards laid in the vice bench, the straight pipe pattern as the result and the knife work shown"}
3. **Ram the cores.** Put the core box and green sand in the hand grid. Make one core for each piece you will pour.

   ::grid{recipe=greensandcore pick=iiex:greensandcore-castpipestraight}

   ::pic{name=castpipes-03.webp alt="The straight pipe core box, green sand and a green core on the ground"}
4. **Let them dry.** A green core takes a day.

   ::pic{name=castpipes-04.webp alt="A green pipe core and a dry one on the ground"}
:::

## Pour the castings

:::steps
5. **Bed the pattern.** Press it in the pit flask, as for any casting.

   ::pic{name=castpipes-05.webp alt="The pit flask with four straight pipes pressed, the block info showing no core set yet"}
6. **Set the cores.** Right click the flask with a dry core for every piece. The block info counts them.

   :key[rightmouse]

   ::pic{name=castpipes-06.webp alt="The pit flask with a core in each of its four moulds, the block info counting all four"}
7. **Pour.** Only when every piece has its core. A straight pour gives four :item[iiex:castpipe-straight]; a bend, a tee or a cross two; a corner or a junction box one.

   ::pic{name=castpipes-07.webp alt="The pit flask full of hardened iron, the block info giving the units and the pouring heat"}
:::

## Finish them at the bench

:::steps
8. **Lay the castings.** Put the cast pipe diagram in the vice bench, choose the pipe and lay a casting on each shadow.

   ::pic{name=castpipes-08.webp alt="One casting laid in the vice bench and the shadow of the second beside it"}
9. **Knock the joints clean.** Take a hammer and hold right click on the bench. You get as many pipes as you laid castings. They go into your inventory, and what does not fit waits in Finished work. A corner takes three castings and a junction box six, so pour those only when the run needs one.

   :key[rightmouse]

   ::grid{recipe=pipes-cast pick=1}

   ::pic{name=castpipes-09.webp alt="A hammer held to the vice bench"}
:::

## Lay the run

:::steps
10. **Aim at the open end.** Hold the pipe in your main hand and a wrench in the off hand, with bolts and nuts in your inventory. Right click moves to the next placement.

    :key[rightmouse]

    ::pic{name=castpipes-10.webp alt="A pipe and a wrench in hand, with the next piece shown ghosted at the open end of the run"}
11. **Fix it.** Sneak and right click. Each joint takes two bolts and nuts.

    :key[shift+rightmouse]

    ::pic{name=castpipes-11.webp alt="The new piece bolted to the end of the run"}
12. **Go through a wall.** A :item[iiex:pipe-cast-passthrough-fire-ns] carries the run through a furnace wall. Make it in the hand grid from a straight, bricks and a hammer.

    ::grid{recipe=pipes-cast pick=7}

    ::pic{name=castpipes-12.webp alt="A cast pipe passthrough carrying the run through a brick wall"}
13. **Cap a dead end.** :item[iiex:pipecap-cast] is poured in the small flask and needs no core. Hold it and the wrench, and fix it on the open end as you fix a pipe.

    :key[shift+rightmouse]

    ::pic{name=castpipes-13.webp alt="The end of a pipe run closed with a cap"}
:::

## Make a stop valve

The :item[iiex:pipe-cast-valve-sn-u] stops a run. The :item[iiex:diagram-pipe-fittings] gives the pattern and the core box of its body. Pour the body in the pit flask with its dry core, then cut the seat on the lathe. At the vice bench, finish the turned body with a handwheel, a brass bush, a turned rod and bolts, using a hammer and a wrench. Fix it in the run as a pipe, and right click its wheel with an empty hand to shut or open it.

:::wrong
- :msg[game:ingameerror-iiex-flask-greencore]
- :msg[exlib:pipe-info-leaking] An end of the run is open. Join it or cap it.
:::

:::good
- A piece poured without its core comes out as scrap, and the block info counts the pieces still without one.
- If the flask names another core, you hold the core of another part.
- To take a pipe off, hold the wrench in your main hand, then sneak and right click it. The pipe and its bolts come back.
:::
