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

The tub blast machine blows air into the blast furnace and the cupola. It has two wooden tubs with pistons in them. It needs no fuel, and it blows for as long as its axle turns.

:::before
- The tub blast machine diagram, and a vice bench to make the frame
- A vanilla axle that turns, from a water wheel or a windmill
- A hammer for the stages, and a wrench for the last one
- Riveted pipe to the furnace, with bolts and nuts for its joints

The finished machine is two blocks wide, four long and six high. The pipe joins at one short end and the axle at a long side, both one block above the ground.

Stand at the pipe end and look at the machine. The axle comes in from the right, in the third block along. You can also turn the machine so that the axle comes in from the left. When you first hold it, the axle is on the far side and the pipe end is on your right. Sprint and right click moves the pipe end to your left. See [Turning a machine in your hand](/current/iiex/guide/building/).
:::

:::build
Place the frame, then build its stages with the hammer. The wood you use in the first stage sets the wood for all the others.

The machine only blows once the last stage is built. Then join the axle to the axle end and lay the pipe from the pipe end.
:::

:::run
1. **Turn it.** Let the axle run. The block info shows how much air the machine blows and what share of full speed it's running at.

   > Tub blast machine
   >
   > :msg[blower-info-blowing]{0="418 L/s" 1=100}
2. **Set the speed.** The amount of air depends on the speed of the axle. At half the speed you get half the air, and a faster axle can take the machine past full speed.

   On charcoal, the blast furnace reaches full heat when the machine runs at about :value[TwinTubBlowerSpeedForCharcoal]{as=percent} of full speed. On coke it never does. Even at its highest pressure, :value[TwinTubBlowerCeilingKPa] kPa, the machine only gets about :value[TwinTubBlowerAirOnCoke] L/s into the furnace, and full heat takes :value[BfBlastNeedCoke]. The furnace still runs, but it's slower and cooler. Once the pipe is at that pressure, turning the machine faster or adding a second one doesn't help.
3. **Lead the air.** Run the pipe to every air port of the furnace. The blast furnace and the cupola have two each, so split the pipe with a T-junction. Cap every end that leads nowhere.
4. **Give it a strong drive.** The machine gets harder to turn as the pressure in the pipe rises. A furnace on coke holds the air back more than one on charcoal, so it needs a stronger drive. If the drive is too weak, the axle slows down.
5. **Stop.** Stop the axle or disconnect it. If a furnace is still lit, it gets no more air and cools down.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.
- :msg[blower-info-idle] The axle isn't turning, or it isn't joined to the axle end.
- :msg[blower-info-blocked] The pipe is at the machine's highest pressure and nothing uses the air. Open the valve to the furnace, or check that the pipe reaches its tuyeres.
- :msg[exlib:pipe-info-leaking] One end of the pipe is open. Join it to something or cap it.
- :msg[exlib:pipe-info-empty] No air reaches this pipe. Look for a gap between it and the machine.
- :msg[bf-info-airstarved] You see this on the furnace. Turn the machine faster and look for a leak.
- :msg[game:ingameerror-iiex-tapnoblast] The furnace won't light without air. Start the machine, and check that the pipe reaches the tuyeres.
:::
