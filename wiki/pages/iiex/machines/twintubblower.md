---
stages:
  furnace-twintubblower:
    - Beam
    - Axle and drive
    - Lower staging
    - Upper staging
    - Tubs, lower half
    - Pistons
    - Tubs, upper half
    - Receiver, lower half
    - Receiver, upper half
    - Regulator
    - Air box
    - Head box
    - Pipe end
numbers:
  - label: Air at full speed, 10 turns a minute
    value: TwinTubBlowerOutputPerSecond
    unit: L/s
  - label: Most it raises the pressure in the pipe
    value: TwinTubBlowerCeilingKPa
    unit: kPa
  - label: The blast furnace, full heat on charcoal
    value: BfBlastNeedCharcoal
    unit: L/s
  - label: The blast furnace, full heat on coke
    value: BfBlastNeedCoke
    unit: L/s
  - label: Most a coke blast furnace takes from it
    value: TwinTubBlowerAirOnCoke
    unit: L/s
---

Two wooden tubs blow the air for the blast furnace and the cupola. The machine needs no fuel and no hand on it: while its axle turns, it blows.

:::before
- The tub blast machine diagram, and a vice bench to make the frame.
- A vanilla axle that turns, from a water wheel or a windmill.
- A hammer for the stages, and a wrench for the last one.
- Riveted pipe to the furnace, with bolts and nuts for its joints.

The finished machine is two blocks wide, four long and six high. The pipe joins at one short end and the axle at a long side, both one block above the ground. When you stand at the pipe end and look at the machine, the axle comes in from the right, in the third block along; on the other hand it comes in from the left. As you first hold the machine, it stands across your view with the axle on the far side and the pipe end to your right. Sprint and right click puts the pipe end to your left. See [Turning a machine in your hand](/current/iiex/guide/building/).
:::

:::build
Place the frame, then pay its stages with the hammer. All the planks after the first stage are of the same wood as in the first, so choose the wood there.

The machine blows only when the last stage is built. Then join the axle to the axle end and lay the pipe from the pipe end.
:::

:::run
1. **Turn it.** Let the axle run. Look at the machine: it shows the air it blows and its share of full speed.

   > Tub blast machine
   >
   > :msg[blower-info-blowing]{0="418 L/s" 1=100}
2. **Set the speed.** The air follows the axle. At half the speed you get half the air, and a faster axle gives more than full speed. The blast furnace has its full heat on charcoal at about :value[TwinTubBlowerSpeedForCharcoal]{as=percent} of full speed. On coke it never does: at its highest pressure, :value[TwinTubBlowerCeilingKPa] kPa, the machine gets about :value[TwinTubBlowerAirOnCoke] L/s of the :value[BfBlastNeedCoke] that full heat takes. The furnace runs, but slower and cooler. Once the pipe is at that pressure, turning faster adds nothing, and neither does a second machine.
3. **Lead the air.** Run the pipe to every air port of the furnace. The blast furnace and the cupola each have two, so split the run with a T-junction. Cap every end that leads nowhere.
4. **Mind the load.** The higher the pressure in the pipe, the heavier the machine is to turn. A furnace on coke holds back the air more than one on charcoal, and the axle slows if its drive is weak.
5. **Stop.** Stop the axle or uncouple it. A furnace that is still lit then stands without air and cools.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.
- :msg[blower-info-idle] The axle stands still, or it is not joined to the axle end.
- :msg[exlib:pipe-info-leaking] An end of the pipe is open. Join it or cap it.
- :msg[exlib:pipe-info-empty] No air reaches this pipe. Look for a gap between it and the machine.
- :msg[bf-info-airstarved] The furnace shows this. Turn the machine faster and look for a leak.
- :msg[game:ingameerror-iiex-tapnoblast] The furnace refuses the torch. Start the machine, and check that the pipe reaches the tuyeres.
:::
