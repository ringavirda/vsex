---
handbook: 22-castpipes
read: "4d4c6f93c7"
---

Riveted pipe uses up iron plates and rivets, and when you build a second furnace or a long pipe, you often need those plates for something else. That's when it's worth switching to cast pipe. It costs you pig iron or cast iron instead, and more work with sand. Otherwise it does the same job as riveted pipe: it carries the same amount of air, and you can join the two kinds in one run.

:::need
- Iron from the :item[iiex:furnace-cupolahearth-n] to pour, or pig iron straight from the blast furnace, and a pit flask
- :item[iiex:diagram-pipe-cast]
- Pattern boards, a knife, green sand and a hammer
- Bolts and nuts and a wrench
- For a passthrough: a finished :item[iiex:pipe-cast-straight-ns], bricks, mortar and a hammer, in the hand grid
:::

:::have
- :pic{item="iiex:castpipe-straight"} :item[iiex:castpipe-straight]
- :pic{block="iiex:pipe-cast-straight-ns"} :item[iiex:pipe-cast-straight-ns]
- :pic{block="iiex:pipe-cast-passthrough-fire-ns"} :item[iiex:pipe-cast-passthrough-fire-ns]
- :pic{item="iiex:pipecap-cast"} :item[iiex:pipecap-cast]
:::

## Making the pattern and the cores

A pipe has to be hollow, so a pattern alone isn't enough to cast it. The pattern shapes the outside, and a sand core, which you make in a core box, keeps the inside open.

:::steps
1. **Draw the diagram.** You only need this one diagram, because it has the patterns and the core boxes for all the cast pipes. Each kind of pipe has a pattern and a core box of its own. It's best to start with the straight pipe, since that's what you'll use most.

   ::pic{name=castpipes-01.webp alt="The drawing table with the cast pipe diagram picked"}
2. **Cut the pattern and the core box.** With the diagram ready, you can cut both of them at the vice bench from pattern boards, using a knife.

   ::pic{name=castpipes-02.webp alt="Two pattern boards laid in the vice bench, the straight pipe pattern as the result and the knife work shown"}
3. **Ram the cores.** To get a core, put the core box and green sand in the hand grid. You'll need a separate core for each pipe you're going to pour, so it saves time to make them all in one go.

   ::grid{recipe=greensandcore pick=iiex:greensandcore-castpipestraight}

   ::pic{name=castpipes-03.webp alt="The straight pipe core box, green sand and a green core on the ground"}
4. **Let them dry.** What you have now are green cores, which are still damp, and the flask won't take them like that. After a day they'll be dry and ready to use.

   ::pic{name=castpipes-04.webp alt="A green pipe core and a dry one on the ground"}
:::

## Pouring the castings

:::steps
5. **Press the pattern.** Once the cores are dry, you can get the mould ready. Press the pattern into the pit flask, as you would for any casting.

   ::pic{name=castpipes-05.webp alt="The pit flask with four straight pipes pressed, the block info showing no core set yet"}
6. **Set the cores.** Right click the flask with a dry core, once for every piece. The block info counts them, so you can see when they're all in.

   :key[rightmouse]

   ::pic{name=castpipes-06.webp alt="The pit flask with a core in each of its four moulds, the block info counting all four"}
7. **Pour.** Wait with this until every piece has its core, because a piece without one comes out as scrap. How many pieces you get is different for each kind: one pour gives you four :item[iiex:castpipe-straight], or two bends, tees or crosses, but only one corner or junction box.

   ::pic{name=castpipes-07.webp alt="The pit flask full of hardened iron, the block info giving the units and the pouring heat"}
:::

Before you plan your pipe, you also need to know how many castings the bench takes. You finish pipes there a set at a time, not one by one, and you need enough castings for the whole set:

| Pipe | Castings in a set | Pours for a set |
|---|---|---|
| Straight pipe | 2 | 1 |
| Bend | 2 | 1 |
| Tee | 3 | 2 |
| Cross | 4 | 2 |
| Corner | 3 | 3 |
| Junction box | 6 | 6 |

You get as many pipes from a set as you put castings in, so nothing is lost on the bigger ones. A set of corners or junction boxes is still a lot of pouring, so it's better to start one only when you need them.

## Finishing the pipes

What comes out of the flask isn't a pipe yet, because its joints still have to be knocked clean. You do that at the vice bench.

:::steps
8. **Lay the castings.** Put the cast pipe diagram in the vice bench and choose the pipe you want. The bench then shows a shadow for each casting of the set, so lay one on each of them.

   ::pic{name=castpipes-08.webp alt="One casting laid in the vice bench and the shadow of the second beside it"}
9. **Knock the joints clean.** Now take a hammer and hold right click on the bench. You get as many pipes as you laid castings, so two castings give you two lengths of :item[iiex:pipe-cast-straight-ns]. They go into your inventory, and if you have no room for some of them, you'll find those in Finished work.

   :key[rightmouse]

   ::grid{recipe=pipes-cast pick=1}

   ::pic{name=castpipes-09.webp alt="A hammer held to the vice bench"}
:::

## Laying the run

:::steps
10. **Aim at the open end.** You lay cast pipe the same way as riveted pipe. Hold the pipe in your main hand and a wrench in your off hand, keep bolts and nuts in your inventory, and look at the open end of the run. Each right click shows the next position the pipe can go in.

    :key[rightmouse]

    ::pic{name=castpipes-10.webp alt="A pipe and a wrench in hand, with the next piece shown ghosted at the open end of the run"}
11. **Fix it.** When you see the position you want, sneak and right click to fix the pipe in place. You'll use up two bolts and nuts on each joint, so take enough of them with you.

    :key[shift+rightmouse]

    ::pic{name=castpipes-11.webp alt="The new piece bolted to the end of the run"}
:::

If you've laid a pipe in the wrong place, you can take it off again without losing anything. Hold the wrench in your main hand, then sneak and right click the pipe, and you get it back together with its bolts.

## Going through walls and closing dead ends

:::steps
12. **Go through a wall.** Sooner or later the run reaches the wall of a furnace. To get through it, you need a :item[iiex:pipe-cast-passthrough-fire-ns]. You can make it in the hand grid from a straight pipe, bricks, mortar and a hammer. The pipe has to be a finished one, because the rough casting doesn't work here. If you want a passthrough bend, you also make it from a straight pipe, so you don't have to cast a bend for it.

    ::grid{recipe=pipes-cast pick=7}

    ::pic{name=castpipes-12.webp alt="A cast pipe passthrough carrying the run through a brick wall"}
13. **Cap a dead end.** If an end of the run leads nowhere, you have to close it, or the air leaks out of it. For that, pour a :item[iiex:pipecap-cast] in the small flask, which you can do without a core. Then hold the cap and the wrench, and fix it on the open end in the same way as a pipe.

    :key[shift+rightmouse]

    ::pic{name=castpipes-13.webp alt="The end of a pipe run closed with a cap"}
:::

## Adding a stop valve

If you want to be able to shut off a pipe, you need a :item[iiex:pipe-cast-valve-sn-u]. You cast its body like a pipe, but it takes a little more work before it's finished:

1. The body has its own pattern and core box, so first cut both from the :item[iiex:diagram-pipe-fittings].
2. Pour the body in the pit flask with its dry core.
3. Next you need to cut its seat, which is the face the valve shuts against. You do that on [the lathe](/current/iiex/guide/lathe/).
4. To finish the valve, add a :item[iiex:handwheel], a brass bush, a turned rod and bolts to the body at the vice bench, using a hammer and a wrench. If you don't have a handwheel yet, you can cast one yourself, and you'll find its pattern on the :item[iiex:diagram-pipe-fittings] too.

After that you can fix the valve in the run like any other pipe. To shut or open it, right click its wheel with an empty hand.

:::wrong
- :msg[game:ingameerror-iiex-flask-greencore] A green core needs a day to dry, so come back with it then.
- :msg[exlib:pipe-info-leaking] One end of the pipe is open, so the air escapes there. Join it to something or cap it.
:::

:::good
- If you're not sure whether you've set all the cores, look at the flask before you pour. The block info counts the pieces that still need one.
- If the flask says it needs a different core, you're holding the core of another part.
:::
