---
handbook: 06-airsupply
read: 6b41baaebe
---

A bloomery draws its own air, or you pump the bellows by hand. A blast furnace melts only while air is blown into it, more than any arm can give. Here you build the tub blast machine, turn it with a vanilla axle and lead its air to the furnace in riveted iron pipe.

:::need
- The vice bench and a vanilla axle that turns, from a water wheel or a windmill
- 24 planks, 13 iron rods, 8 resin, 4 leather, 1 brass ingot, 2 stones, 2 wooden axles and 1 iron nails and strips for the machine
- 5 iron plates, 37 bundles of 4 rivets and 2 bolts and nuts for its air box
- 3 iron plates and 8 bundles of 4 rivets for each 4 straights of pipe
- Bolts and nuts for the joints, a hammer and a wrench
:::

:::have
- :pic{name=twintubblower.webp alt="The tub blast machine"} :item[iiex:furnace-twintubblower-n]
- :pic{name=rivetedpipe.webp alt="Riveted pipe"} :item[iiex:pipe-riveted-straight-ns]
:::

## Build the machine

:::steps
1. **Make the frame.** Draw the tub blast machine diagram and make the frame at the vice bench.
2. **Place it.** Put it where your axle can reach its side. The finished machine is two blocks wide, four long and six high, so leave it the room.

   ::pic{name=twintubblower-1.webp alt="The frame, placed"}
3. **Build it up.** Each stage takes planks, rods and the rest, and a hammer; the last one takes a wrench. Look at the machine to see what the next stage wants.

   ::pic{name=twintubblower-7.webp alt="The machine half built"}
4. **Join the axle.** Run the vanilla axle to the axle end in the side of the frame.

   ::pic{name=twintubblower.webp alt="The finished machine"}
:::

## Make the pipe

:::steps
5. **Make the pieces.** Draw the riveted pipe diagram and make straights, bends and junctions at the vice bench from iron plates and rivets.
6. **Make two passthroughs.** A passthrough carries the pipe through the furnace wall. It is on the fittings diagram and takes one straight and two bricks. Where the run turns inside a wall, take the passthrough bend instead: one riveted bend and two bricks, on the same diagram.
7. **Make a T-junction.** The blast furnace has a tuyere on each side, so one machine feeds both through a T-junction.
:::

## Lay the pipe

Lay the pipe last, when the furnace stands.

:::steps
8. **Hold the pipe and the wrench.** Pipe in your main hand, a wrench in the off hand, and bolts and nuts in your inventory.
9. **Aim at an open end.** Look at the pipe end of the machine or at the end of your run. The line at the bottom of the screen names the placement and what it joins.
10. **Pick the placement.** Right click to step to the next one.

    :key[rightmouse]
11. **Fix it.** Sneak and right click. Each joint spends one :item[iiex:bolt].

    :key[shift+rightmouse]
12. **Cap the open ends.** An end that leads nowhere takes a :item[iiex:pipecap-riveted], fitted the same way.
:::

## Read the machine

:::steps
13. **Look at the machine.** Its block info gives the air it blows and the share of its full speed. At full speed, 10 turns a minute, it gives :value[TwinTubBlowerOutputPerSecond] L/s, at half that speed half as much. One machine is enough for a blast furnace. On charcoal about :value[TwinTubBlowerSpeedForCharcoal]{as=percent} of full speed gives it full heat. On coke it never gets full heat: the furnace runs slower and cooler on about :value[TwinTubBlowerAirOnCoke] L/s of the :value[BfBlastNeedCoke] it needs, and turning faster adds nothing once the pipe is at the machine's highest pressure.
14. **Look at the pipe.** It shows its pressure. The machine raises it by at most :value[TwinTubBlowerCeilingKPa] kPa over the air around it, and no further.
:::

A whole works with its pipe laid, from the waterwheel to the furnace, is on the page of [the blast furnace plant](/current/iiex/Blast-furnace-plant/).

:::wrong
- :msg[blower-info-idle] The axle has stopped or is not joined to the machine.
- :msg[exlib:pipe-info-leaking] An end is open. Cap it or join it.
- :msg[exlib:pipe-info-empty] The machine blows, but the run is broken before this pipe.
- :msg[game:placefailure-exlib-handassembly-nofit] Aim at an open pipe end or at the pipe end of the machine.
:::

:::good
- The machine grows heavier to turn as the pressure in the pipe rises. Give it a strong drive.
- When one machine blows several furnaces, a :item[iiex:pipe-riveted-valve-sn-u] in the branch to a cold one shuts it off, and the air goes to the furnaces in blast. It is a gate made on the fittings diagram from a riveted straight and two sand castings, a :item[iiex:cast-valve-frame] and a :item[iiex:cast-valve-gate]. A new one is shut: right click the gate with an empty hand to open or shut it.
- To take a pipe off, hold the wrench in your main hand and sneak and right click it. The pipe and its bolts come back.
- Later you can turn the machine from the iron line through a wooden axle drive.
:::
