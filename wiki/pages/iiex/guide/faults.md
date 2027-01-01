---
handbook: 23-faults
read: "14886d8536"
---

If a furnace or a machine stops, look at it first, because its block info nearly always tells you why. Then find the message on this page to see what's behind it and what you can do about it. The page goes through your workshop in order, from the blower to the rolling mill. If a part isn't finished yet, see [building in stages](/current/iiex/guide/building/) instead.

:::steps
1. **Read the block info.** Look at the machine that stopped. The line under its name tells you what it's waiting for.
2. **See what is missing.** If it's a furnace that won't light, it may not be finished yet. Hold sneak and sprint and right click its hearth, and you'll see an outline of every block that's still missing. The chat lists them too.

   :key[ctrl+shift+rightmouse]
3. **Follow the chain back.** The machine that stopped may not be the one with the problem, because a furnace often waits for its blower, and a machine for the water wheel. If you find nothing wrong with it, go back along the line and start with the first thing that isn't running.
:::

## Placing a machine

- :msg[game:placefailure-entityintersecting] You can't place a large machine while you or an animal is standing where it goes. Step aside and try again.

## Air

- :msg[blower-info-idle] The vanilla axle has stopped or isn't joined to the blower, so check the axle and what turns it. See [the air supply](/current/iiex/guide/airsupply/).
- :msg[blower-info-blocked] The machine turns, but the pipe is full and the air has nowhere to go. Open the valve to the furnace, check that the pipe reaches the tuyeres, and finish the furnace if it's incomplete. See [the air supply](/current/iiex/guide/airsupply/).
- :msg[exlib:pipe-info-leaking] One end of the pipe is open and the air escapes there. Cap it or join it to something. See [the air supply](/current/iiex/guide/airsupply/).
- :msg[exlib:pipe-info-empty] No air gets to this pipe, because there's a gap somewhere before it. To find the gap, follow the pipe back to the blower. See [the air supply](/current/iiex/guide/airsupply/).

If the machine blows but the furnace gets nothing, the air is lost on the way, so follow the pipe and look for one of the last two messages.

## The blast furnace and the cupola

The cupola stops for the same reasons as the blast furnace, and for two of its own, which come last here.

- :msg[bf-info-incomplete] The furnace won't light until all its blocks are there. Look for a missing block, or a course without a band, a hoop or a lining. See [the blast furnace](/current/iiex/guide/blastfurnace/) and [the cupola](/current/iiex/guide/cupola/).
- :msg[game:ingameerror-iiex-tapnocoke] There isn't enough fuel at the bottom of the furnace to light it, so charge more. See [the blast furnace](/current/iiex/guide/blastfurnace/).
- :msg[game:ingameerror-iiex-tapnoblast] The furnace needs air before you can light it. Start the blower, then hold the torch to the tap again. See [the blast furnace](/current/iiex/guide/blastfurnace/).
- :msg[bf-info-airstarved] The furnace is lit, but it gets too little air, because the blower turns too slowly or the pipe leaks. Speed the blower up or find the leak. See [the air supply](/current/iiex/guide/airsupply/).
- :msg[bf-info-burdenattuyeres] There's no fuel under the burden. Once you've dug the burden out, charge fuel first. See [the burden](/current/iiex/guide/orehandling/).
- :msg[bf-info-floodedtuyeres] The hearth got too full and the fire went out, so drain it before you light the furnace again. See [the blast furnace](/current/iiex/guide/blastfurnace/).
- :msg[cupola-info-nometal] You only see this on the cupola. It means there's nothing to melt yet, so charge a box of metal. See [the cupola](/current/iiex/guide/cupola/).

The other one has no message. If the cupola's iron isn't running, the ladle under the tap may be full. Put an empty one there, or the fire goes out.

## Canals, taps and ladles

If a canal is blocked, it's usually because metal has gone solid in it. To clear it, hold right click on it with a crowbar.

- :msg[tap-err-nocanal] The tap is open, but the metal has nowhere to go. Check that the canal start or the ladle support is in the right place, and that the support is finished. See [molten canals](/current/iiex/guide/moltencanals/).
- :msg[game:ingameerror-iiex-ladlewet] A new ladle can't take metal while it's wet, so put it in a firepit until it's dry. See [molten canals](/current/iiex/guide/moltencanals/).
- :msg[iiex:ladle-info-too-cold] The metal has cooled in the ladle. While the rest is still liquid, you can save it by running fresh hot metal in. Once it has gone solid, you have to break it out with the crowbar. See [molten canals](/current/iiex/guide/moltencanals/).

## Sand casting

If the whole cast is spoiled, the iron was colder than the pattern needs when it reached the flask. Make the canal shorter, so the iron cools less on the way.

- :msg[exlib:sandstation-coldshut] You ran out of iron before the mould was full, so collect more before the next pour. See [sand casting](/current/iiex/guide/sandcasting/).
- :msg[exlib:sandstation-wrongmetal] You can't cast this pattern in that metal. Shake the casting out to get the bits back, then pour a metal that the pattern's tooltip names. See [sand casting](/current/iiex/guide/sandcasting/).
- :msg[exlib:sandstation-core]{0="Dry shaper ram core" 1=0 2=1} Some pieces still have no core, and those would come out as scrap. Set a dry core for every piece before you pour. See [sand casting](/current/iiex/guide/sandcasting/).
- :msg[game:ingameerror-iiex-flask-wrongcore]{0="the core of its own part"} You're holding the core of another part, so take the one that belongs to the pattern in the flask. See [sand casting](/current/iiex/guide/sandcasting/).
- :msg[game:ingameerror-iiex-flask-greencore] A new core needs a day to dry before you can set it. See [sand casting](/current/iiex/guide/sandcasting/).

## The puddling furnace

- :msg[game:ingameerror-iiex-ignitecasing] You can't light the furnace until its whole casing is on. Look for a face that's still bare and fit the iron it needs. See [the iron casing](/current/iiex/guide/castironstructure/).
- :msg[game:ingameerror-iiex-ignitefootbrick] A brick in the foot of the stack is missing or of the wrong kind, so check the foot against the outline. See [the puddling furnace](/current/iiex/guide/puddlingfurnace/).
- :msg[game:ingameerror-iiex-ignitefootuncased] The casing is on everywhere except the foot of the stack. Go round behind the hearth and finish it there. See [the puddling furnace](/current/iiex/guide/puddlingfurnace/).
- :msg[game:ingameerror-iiex-ignitefootunlined] The foot of the stack still needs its lining, which you add with a trowel. See [the puddling furnace](/current/iiex/guide/puddlingfurnace/).
- :msg[game:ingameerror-iiex-ignitepartsunlined] The hearth and the firebox need a lining too, and you add it the same way. See [the puddling furnace](/current/iiex/guide/puddlingfurnace/).
- :msg[game:ingameerror-iiex-ignitefoottwobricks] You've used two kinds of brick in the foot of the stack, so rebuild it with only one of them. See [the puddling furnace](/current/iiex/guide/puddlingfurnace/).
- :msg[game:ingameerror-iiex-hearth-colddamped] The bath is too cold because the damper holds back the fire. Open it, and gather the iron once it's hotter. See [the puddling furnace](/current/iiex/guide/puddlingfurnace/).
- :msg[game:ingameerror-iiex-hearth-coldvented] The bath is too cold because the main door is open. Shut it, and gather the iron once it's hotter. See [the puddling furnace](/current/iiex/guide/puddlingfurnace/).
- :msg[game:ingameerror-iiex-hearth-coldfire] The damper and the door are fine, so the fire just needs time. If it's burning low, add coal. See [the puddling furnace](/current/iiex/guide/puddlingfurnace/).
- :msg[puddling-frozen] You can still save what's in there. Take out the balls that are ready, then break the iron out through the main door with a chisel, with the hammer in your off hand. See [the puddling furnace](/current/iiex/guide/puddlingfurnace/).

## The wheel and the line

If the whole line stands still, start at the breast wheel. When a new wheel doesn't turn, its sluice is probably still shut, so right click the handwheel over the trough to open it.

- :msg[breastwheel-nowater] The channel that feeds the wheel is dry, or it misses the trough. Check that the water gets all the way to it. See [the power line](/current/iiex/guide/powerline/).
- :msg[breastwheel-tailblocked] The water can't get away from the wheel, so dig out the channel where it leaves. See [the power line](/current/iiex/guide/powerline/).
- :msg[breastwheel-against] You have two wheels on one line, and they push against each other. You need to take one down and lay it again as the mirror image. See [the breast wheel](/current/iiex/machines/breastwheel/).
- :msg[castshaft-sheared] The shaft carried more than its rating for too long. Break it out and put in a new one, and lighten the load, or the new one goes the same way. See [the power line](/current/iiex/guide/powerline/).

If the wheel is overloaded, look at the sluice first. If it's less than half open, open it to half or more. If that doesn't help, take a machine off the line.

If a belt slips, it carries too much. Take a machine off it or fit larger pulleys. See [belts and gears](/current/iiex/guide/belts/).

## Machines

- :msg[exlib:machine-tool-info-nodrive] You see this on the lathe, the drilling machine or the shaper. The shaft isn't turning, so follow the line back to see where it stops. See [the power line](/current/iiex/guide/powerline/) for the shafts and corners, and [belts and gears](/current/iiex/guide/belts/) for the rest.
- :msg[exlib:machine-tool-info-overload] You see this on the lathe, the drilling machine or the shaper. The wheel does drive the shaft, but the machines on the line need more than it gives, so everything on it stands still. Stop one of the other machines, or add another wheel.
- :msg[exlib:machine-tool-info-notool] There's nothing in the machine to cut with, so fit a cutter or a bit. See [the machine tools](/current/iiex/guide/machinetools/).
- :msg[iiex:lathe-info-bedfull] The lathe has no more room for cuttings. To take them out, right click its bed with an empty hand. See [the lathe](/current/iiex/guide/lathe/).
- :msg[iiex:lathe-info-bedother]{0="Iron cuttings"} There's room left, but the bed keeps the cuttings of one metal at a time. Right click it with an empty hand to clear them out, and then you can cut the new metal.
- :msg[bellyhelve-info-propped] The prop still holds the belly helve up, so knock it out and the helve starts to strike. See [the belly helve](/current/iiex/guide/bellyhelve/).
- :msg[bellyhelve-info-riding] The shaft turns too fast for the hammer to fall. If a breast wheel drives it directly, just wait, because the wheel slows down by itself within a few turns. If the line is geared up, gear it down. See [the belly helve](/current/iiex/guide/bellyhelve/).
- :msg[iiex:stroke-held-cold] The piece in the heading machine has got too cold to work. Free it with a wrench and heat it again. See [the fastener benches](/current/iiex/guide/fastenerbenches/).

If the heading machine stops without a piece stuck in it, its bin is probably full, so empty it. See [the fastener benches](/current/iiex/guide/fastenerbenches/).

## The hollow fire

If a hollow fire stays too cold, it needs more air. The block info tells you what stops it:

- :msg[hollowfire-cock-main] The pipe is joined, but the blast valve is shut. Right click the valve to open it. See [the hollow fire](/current/iiex/guide/hollowfire/).
- :msg[hollowfire-source-none] No air is coming in at all, so pump the bellows or check the pipe. See [the hollow fire](/current/iiex/guide/hollowfire/).

## The rolling mill and the shear

- :msg[rollingmill-info-stalled] Hold sprint and right click the screw to get the piece back. Then heat it again, because hot iron is easier to roll. See [the forming shop](/current/iiex/guide/formingshop/).
- :msg[rollingmill-info-raised] The top roll doesn't touch the piece, so right click the screw to bring it down. See [the forming shop](/current/iiex/guide/formingshop/).

If a piece gets stuck in the shear, right click the shear with a wrench to free it. See [the forming shop](/current/iiex/guide/formingshop/).

:::good
- If a part isn't finished, its block info shows what the next stage needs, and you can build it like any other stage.
:::
