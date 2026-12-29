---
handbook: 23-faults
read: 9e5e53af18
---

Sooner or later something in your works stands still. When a machine stands still, look at it: its block info nearly always names the cause. This page goes through the works from the blower to the rolling mill, in the words the game uses.

:::steps
1. **Read the block info.** Look at the machine. The line under its name tells what it waits for.
2. **See what is missing.** For a furnace that will not light, hold sneak and sprint and right click its hearth. Every block still missing is outlined, and the chat lists them.

   :key[ctrl+shift+rightmouse]
3. **Follow the chain back.** A furnace that gets nothing often waits on the blower, and a machine on the wheel. Start at the first one that stands.
:::

## Air

- :msg[blower-info-idle] The vanilla axle has stopped or is not joined. See [the air supply](/current/iiex/guide/airsupply/).
- :msg[exlib:pipe-info-leaking] An end of the pipe is open. Cap it or join it. See [the air supply](/current/iiex/guide/airsupply/).
- :msg[exlib:pipe-info-empty] This pipe lies beyond a break. Follow it back to the blower. See [the air supply](/current/iiex/guide/airsupply/).

## The blast furnace and the cupola

- :msg[bf-info-incomplete] Look for a missing block, or a course without its hoop or band. See [the blast furnace](/current/iiex/guide/blastfurnace/) and [the cupola](/current/iiex/guide/cupola/).
- :msg[game:ingameerror-iiex-tapnocoke] Charge more fuel. See [the blast furnace](/current/iiex/guide/blastfurnace/).
- :msg[game:ingameerror-iiex-tapnoblast] Start the blower, then hold the torch to the tap again. See [the blast furnace](/current/iiex/guide/blastfurnace/).
- :msg[bf-info-airstarved] The blower turns too slowly, or the pipe leaks. See [the air supply](/current/iiex/guide/airsupply/).
- :msg[bf-info-burdenattuyeres] No fuel lies under the burden. Dig, then charge fuel first. See [the burden](/current/iiex/guide/orehandling/).
- :msg[bf-info-floodedtuyeres] Drain the hearth before you light it again. See [the blast furnace](/current/iiex/guide/blastfurnace/).
- :msg[cupola-info-nometal] The cupola's own: charge a metal box. See [the cupola](/current/iiex/guide/cupola/).

If the cupola's iron waits because the ladle under the tap is full, set an empty one there, or the fire goes out.

## Canals, taps and ladles

- :msg[tap-err-nocanal] The tap is open over nothing. The canal start or ladle support is in the wrong place, or the support is unfinished. See [molten canals](/current/iiex/guide/moltencanals/).
- :msg[game:ingameerror-iiex-ladlewet] See [molten canals](/current/iiex/guide/moltencanals/).
- :msg[iiex:ladle-info-too-cold] Run fresh hot metal in while the bath is still liquid. Once it has set, break it out with the crowbar. See [molten canals](/current/iiex/guide/moltencanals/).

The usual stop in a canal is metal that has set in it. Hold right click on it with a crowbar.

## Sand casting

- :msg[exlib:sandstation-coldshut] The iron gave out. Gather more before the next pour. See [sand casting](/current/iiex/guide/sandcasting/).
- :msg[exlib:sandstation-wrongmetal] Shake it out for the bits, and pour a metal the pattern's tooltip names. See [sand casting](/current/iiex/guide/sandcasting/).
- :msg[exlib:sandstation-core]{0="Dry shaper ram core" 1=0 2=1} Set a dry core for every piece before you pour. See [sand casting](/current/iiex/guide/sandcasting/).
- :msg[game:ingameerror-iiex-flask-wrongcore]{0="the core of its own part"} See [sand casting](/current/iiex/guide/sandcasting/).
- :msg[game:ingameerror-iiex-flask-greencore] See [sand casting](/current/iiex/guide/sandcasting/).

A flask spoils the whole cast if the iron comes in colder than the pattern asks. Shorten the canal.

## The puddling furnace

- :msg[game:ingameerror-iiex-ignitecasing] See [the iron casing](/current/iiex/guide/castironstructure/).
- :msg[game:ingameerror-iiex-ignitefootunlined] See [the puddling furnace](/current/iiex/guide/puddlingfurnace/).
- :msg[game:ingameerror-iiex-ignitepartsunlined] See [the puddling furnace](/current/iiex/guide/puddlingfurnace/).
- :msg[game:ingameerror-iiex-ignitefoottwobricks] See [the puddling furnace](/current/iiex/guide/puddlingfurnace/).
- :msg[game:ingameerror-iiex-hearth-colddamped] See [the puddling furnace](/current/iiex/guide/puddlingfurnace/).
- :msg[game:ingameerror-iiex-hearth-coldvented] See [the puddling furnace](/current/iiex/guide/puddlingfurnace/).
- :msg[game:ingameerror-iiex-hearth-coldfire] See [the puddling furnace](/current/iiex/guide/puddlingfurnace/).
- :msg[puddling-frozen] Draw the balls that are ready, then break the bath out through the main door with a chisel, the hammer in your off hand. See [the puddling furnace](/current/iiex/guide/puddlingfurnace/).

## The wheel and the line

- :msg[breastwheel-nowater] The head race is dry, or misses the trough. See [the power line](/current/iiex/guide/powerline/).
- :msg[breastwheel-tailblocked] Dig the outflow free. See [the power line](/current/iiex/guide/powerline/).
- :msg[castshaft-sheared] It carried more than its rating for too long. Break it out, set a new one and lighten the load. See [the power line](/current/iiex/guide/powerline/).

The sluice of a new wheel is shut: right click its handwheel to open it. If the wheel is overloaded with its sluice under half, open it to half or more; past that, take a machine off the line. A belt that slips carries too much: take a machine off it or fit larger pulleys.

## Machines

- :msg[game:placefailure-entityintersecting] A large machine is not placed while you or an animal stand in the space it takes. Step aside.
- :msg[exlib:machine-tool-info-nodrive] On the lathe, the drilling machine or the shaper: go back along the line. See [belts and gears](/current/iiex/guide/belts/).
- :msg[exlib:machine-tool-info-notool] Fit a cutter or a bit. See [the machine tools](/current/iiex/guide/machinetools/).
- :msg[iiex:lathe-info-bedfull] Right click the lathe's bed with an empty hand. See [the lathe](/current/iiex/guide/lathe/).
- :msg[bellyhelve-info-propped] The belly helve strikes only with its prop knocked out. See [the belly helve](/current/iiex/guide/bellyhelve/).
- :msg[bellyhelve-info-riding] Close the sluice a quarter. See [the belly helve](/current/iiex/guide/bellyhelve/).
- :msg[iiex:stroke-held-cold] The heading machine's piece is too cold. Free it with a wrench and heat it again. See [the fastener benches](/current/iiex/guide/fastenerbenches/).

If the heading machine stops, empty its bin.

## The hollow fire

- :msg[hollowfire-cock-main] Right click the blast valve to open it. See [the hollow fire](/current/iiex/guide/hollowfire/).
- :msg[hollowfire-source-none] Pump the bellows, or look at the pipe. See [the hollow fire](/current/iiex/guide/hollowfire/).

A hollow fire that stays too cold lacks air.

## The rolling mill and the shear

- :msg[rollingmill-info-stalled] Hold sprint and right click the screw to get the piece back, and heat it again. See [the forming shop](/current/iiex/guide/formingshop/).
- :msg[rollingmill-info-raised] Right click the screw to bring the roll down. See [the forming shop](/current/iiex/guide/formingshop/).

A wrench frees a piece stuck in the shear.

:::good
- A part that is not finished reads its next stage in the block info. Pay it, as every stage is paid.
:::
