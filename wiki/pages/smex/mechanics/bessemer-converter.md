---
title: Bessemer process
covers:
  - "smex:convertercontrol*"
  - "smex:converterbessemer*"
  - "smex:converter-intake*"
  - "smex:convertertransmission*"
order: 6
version: 0.10.2
---

The Bessemer converter blows air through a bath of molten iron, burns the carbon out of it and
leaves mild steel. It is the last stage of the line and the most demanding machine in the mod: it
needs molten iron delivered by canal, mechanical power to tilt the vessel, and blast at 1.5 atm, which only a steam-driven Air Blower reaches.

From smex 0.10.2 pressures are read above the outside air; 0.10.1 shows every reading one atmosphere higher.

The build is on the [[Bessemer converter]] page.

## What it needs running

| service | requirement |
|---|---|
| blast | Air medium at 1.5 atm or more at the Bessemer Gas Intake |
| mechanical power | an axle on the Bessemer Transmission, turning above 0.1 geared speed; the vessel loads the shaft by 0.25 |
| metal in | a canal delivering molten iron to the input tap above the vessel |
| metal out | a canal start under the vessel to take the finished steel |

The converter needs 1.5 atm to start a blow. Once blowing, it goes on until the main is fed to less than
that by the converter's own draw, because its own air lowers the main a little.

The gas intake and the transmission must face the same way as the control block. Any other
orientation leaves the multiblock incomplete, and the build outline marks the part in red.

The intake is a fixed port, not a pipe: a pipe has to sit in the cell in front of it, presenting a
connector back at it. A blower bolted straight onto the intake feeds nothing, which is the single
most common reason a converter sits at 0.0 kPa with the boilers roaring.

## Pressure is the throttle

Everything the blow does scales off the pressure above the 1.5 atm gate: how fast it runs, how much
air it eats, and how hot the bath sits. A charge takes 300 seconds of blast at a conversion rate of
1.0.

| blast at the intake | rate | a full blow takes | air drawn | bath | cold scrap it can carry |
|---|---|---|---|---|---|
| 1.5 atm | 0.50x | 10 min | 12 L/s | 1800 C | 375 units, 75 bits |
| 2.0 atm | 0.71x | 7 min | 17 L/s | 2042 C | 677 units, 135 bits |
| 3.0 atm | 1.14x | 4 min 22 s | 27 L/s | 2196 C | 869 units, 173 bits |
| 5.0 atm | 2.00x | 2 min 30 s | 48 L/s | 2283 C | 979 units, 195 bits |

5 atm is where the gains stop, and it is also as hard as a Cornish engine driving an Air Blower can
blow: its 7 atm break pressure through the engine's efficiency. Air short of the demand slows
the blow in proportion, exactly as it does at the furnace.

## The charge

The vessel holds 2400 units, counting molten metal and cold scrap together.

Molten iron arrives through the input tap while the converter is set to Filling. It takes one metal
at a time; a second metal is refused with "Metal type mismatch!". Iron run onto iron mixes with it
by weight: the charge takes the mean of the two temperatures, weighted by the units at each.

Iron or scrap that joins a charge part way through a blow lowers the progress by its share of the
vessel: 200 units on 1,000 at 90% leaves 75%.

Cold scrap is charged by hand: hold iron or steel bits and right-click the vessel's upper hatch,
not the control block. The click takes everything in the active hand, limited only by the room
left in the vessel, and nothing from the rest of the hotbar; to put in less, split the stack
first. A bit is worth 5 units. Scrap goes into an empty vessel or a raw iron charge; it will not go
into finished steel.

Scrap is cold mass on the heat balance: every unit of it costs the bath 0.8 C, and the bath has to
stay at 1500 C or the blow stalls. While the blast is on, a stalled bath stays liquid at its melting
point, over a save too, so a harder blast can still finish it; it sets once the air stops. That is the whole of the limit, which is why the table above
gives the allowance per pressure rather than a fixed cap. The panel prints what the scrap in the
vessel is costing. Until the blow ends the scrap is heat load and not metal; at the end it joins
the heat unit for unit and pours with it.

## A run

1. Set the converter to Filling: sneak and right-click the control. Open the canal tap feeding the
   input.
2. Charge scrap on the vessel hatch if you are remelting any.
3. Set the converter back to Normal: a plain right-click on the control. With power and blast both
   present it starts refining, and the panel counts "Refining... 34%".
4. Watch for "Steel ready! Pour it out." That is how you know the steel is done; the vessel stops
   drawing air and holds the heat.
5. Set it to Pouring: sprint and right-click the control, held for one second. The steel drains
   into the output canal start and travels the molten network exactly like iron.

## What goes wrong

**"Refining paused! Needs air".** No blast is reaching the intake. Check the pipe in front of the
intake, the medium (air, not exhaust), and the pressure.

**The pressure sags mid-blow.** The converter's draw climbs with the rate, up to 48 L/s at 5 atm,
and the blow does not ease off when the line cannot keep up. Size the supply for the rate you mean
to run, and watch the reading through the blow, not only before it.

**"Bath too cold to refine, needs 1500 C."** Too much cold scrap for the pressure behind it. The
charge stays liquid while the blast is on: blow harder, or charge less next time, and check the
table above.

**Nothing happens when you click the control.** No mechanical power. The control's own panel prints
"Power: stopped" when the transmission's axle is not turning.

**"To much solidified residue! Break the converter to clear it".** The charge froze. Under 480
units, a fifth of the vessel, it can be chiselled out of the upper hatch once it is hardened;
above that the vessel has to be broken. In a world with Iron Industry Expanded, where a broken
vessel cannot be put up again, any amount can be chiselled out once it is hard. Breaking returns all of its construction materials, the
metal as bits less a few units mangled in the process, and any unmelted scrap in kind; set metal
under 5 units gives nothing. Breaking the [[Bessemer Control]], by hand or in an explosion, drops a
solid charge and unmelted scrap the same way. A charge that is still molten when either breaks is
lost, so let it harden first.

**The vessel will not go up.** It needs one large gear and eight iron or steel rods in your hotbar,
and a clear 3x3x3 volume: "The converter cannot be placed! Clear the 3x3x3 space for it first."

**A mechanical blower will not do it.** The Twin-Tub Blower seals at 1.0 atm, under the gate. That
gap is deliberate: mechanical power makes iron, steam makes steel.

## Throughput

A blow takes the same time whatever the vessel holds, so the way to get throughput out of a
converter is to fill it before blowing it. A full 2400-unit vessel blown at 5 atm is 16 units of
steel per second while it runs, and less once filling and pouring are counted, against the
20.4 units of iron per second a blast furnace on hot blast makes. A furnace driven hard therefore
outruns one converter; two converters keep pace with one furnace.
