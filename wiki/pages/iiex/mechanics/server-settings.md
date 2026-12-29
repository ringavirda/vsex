---
title: Settings for server owners
covers: []
order: 11
---

The mod runs with its own settings and needs none of these changed. This page is for a server that wants another balance or runs other
mods beside this one.

## Where they are

All numbers stand in `ModConfig/ex_values.json`: the machines under `iiex`, pipes, molten metal and shafts under
`exlib.industry`, the library's own under `exlib`. You can also read and change them on a running server:

- `/exmod config iiex` lists the settings.
- `/exmod config iiex EnhanceVanillaMolds true` changes one.

## The three switches

| Setting | Section | Default | What it does |
|---|---|---|---|
| `EnhanceVanillaMolds` | `iiex` | off | A vanilla clay mold can be lifted full. It then burns bare hands and spills like an iron mold. |
| `FlowPipes` | `iiex` | off | New pipes join a network still in the making, in which each pipe has its own pressure. Leave it off. |
| `MpShaftFailure` | `exlib.industry` | on | Overloaded shafts, gears, belts and flywheels break. Off, they never do. |

## How a value is kept

The command needs the `controlserver` privilege. What it changes is saved and sent to the players who are connected, with no
restart. A block that is already placed may keep the old value until its chunk is loaded again. A value you never changed
follows the mod's new default after an update; a value you changed stays. A value outside its range goes back to the default
when the server starts, with a warning in the log.

## All settings

The heading of each table names the code to type: `/exmod config exlib.industry MpShaftFailure false`.
The command also lists values of machines that cannot be built in this version; they are not on this page.

### Pipes - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `RivetedPipeBurstPressure` | 2.5 | 0 or more | atm over ambient | A riveted pipe bursts above this pressure. |
| `RivetedPipeThroughput` | 50 | 0 or more | L/s | Water or gas a riveted pipe passes. The weakest pipe limits the run. |
| `RivetedPipeAirThroughput` | 944 | 0 or more | L/s | Air a riveted pipe passes. |
| `CastPipeBurstPressure` | 4.5 | 0 or more | atm over ambient | A cast pipe bursts above this pressure. |
| `CastPipeThroughput` | 120 | 0 or more | L/s | Water or gas a cast pipe passes. |
| `CastPipeAirThroughput` | 944 | 0 or more | L/s | Air a cast pipe passes. |
| `FlowPipes` | off | on, off | on/off | New pipes join a network still in the making, in which each pipe has its own pressure. Leave it off. |
| `ChimneyGasDrawRate` | 16 | 0 or more | L/s | Gas a vanilla chimney draws out of a pipe fitting it caps. |

### Pipe network - `exlib.industry`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `LitresPerPipe` | 30 | 1 to 1000000 | L | What one pipe holds at 1 atm. |
| `GasLeakRate` | 8 | 0 or more | L/s | Gas each open end of a run loses at 1 atm, more at higher pressure. |
| `LiquidLeakRate` | 10 | 0 or more | L/s | Liquid each open end of a water run drains. |
| `EvaporationLitresPerDay` | 50 | 0 or more | L a game day | Water lost to evaporation. |
| `PipeOverpressureSeconds` | 30 | 0 or more | s | How long a run may stand at its burst pressure with nowhere to vent before a pipe bursts. |
| `PipeGasCoolPerSecond` | 2 | 0 or more | C a second | How fast the gas in a pipe cools. |
| `PipeAmbientTemperature` | 20 | 0 or more | C | The temperature pipe gas cools toward. |

### Ladles, canals and moulds - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `ShankLadleMaxUnits` | 600 | 0 or more | units | What a shank ladle holds. |
| `ShankLadlePourRate` | 50 | 0 or more | units/s | How fast a carried ladle pours. |
| `ShankLadleCoverItems` | 1 | 0 or more | pieces | Charcoal or coke a shank ladle's cover takes. |
| `LadleCapacity` | 28400 | 0 or more | units | What the standing ladle holds. |
| `LadlePourRate` | 44 | 0 or more | units/s | How fast the standing ladle pours into the canal. |
| `LadleCoverItems` | 2 | 0 or more | pieces | Charcoal or coke the standing ladle's cover takes. |
| `LadleCoverCooldownFactor` | 0.5 | 0 or more | factor | Cooling of a covered ladle. 0.5 is half as fast. |
| `CanalDefaultUnitCapacity` | 110 | 0 or more | units | What a canal cell holds. The start cell holds twice this, a tap half. |
| `CanalDefaultDrainSpeed` | 20 | 0 or more | units/s | How fast a canal tap drains its canal. |
| `MoldDefaultUnits` | 100 | 0 or more | units | What a large mould holds when its own file says nothing. |
| `TapPlugClayCost` | 4 | 0 or more | fire clay | Clay it takes to plug a furnace tap. |
| `TapUnplugClayRefund` | 0 | 0 or more | fire clay | Clay given back for breaking a plug out with the rabble. |
| `MoltenCooldownSpeed` | 24 | 0 or more | C a game hour | How fast metal cools in a cast iron mould. |
| `TapMoldCooldownCoefficient` | 1 | 0 or more | factor | Cooling in a mould under a canal tap, against a mould poured by hand. Below 1 is slower. |
| `MoltenAmbientTemperature` | 20 | 0 or more | C | The temperature a cast iron mould and its metal cool toward. |
| `CastMoldHeatSinkFraction` | 0.7 | 0 or more | share | Share of the metal's temperature a cast iron mould soaks up and glows with. |
| `CastMoldBodyCooldownPerHour` | 3000 | 0 or more | C a game hour | How fast a cast iron mould loses that heat. |
| `ClayMoldHeatCeiling` | 1340 | 0 or more | C | A small fired clay tool mould takes no pour hotter than this. |
| `EnhanceVanillaMolds` | off | on, off | on/off | A vanilla clay mould can be lifted full. It then burns bare hands and spills like an iron mould. |
| `MoldBurnMinTemperature` | 200 | 0 or more | C | A full mould at or over this burns bare hands. |
| `MetalRecoveryFallback` | :item[iiex:slag] | text | item code | The item given back for metal that has no solid form of its own. Read when the world loads. |

### Molten metal - `exlib.industry`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `MoltenFlowRate` | 100 | 0 or more | units/s | Most metal that passes from one canal cell to the next. |
| `MoltenMinFlowAmount` | 10 | 0 or more | units | Metal a level canal cell keeps when it passes the rest on. |
| `MoltenMoldDrawRadius` | 3 | 0 or more | canal cells | How far an open mould draws metal toward itself. 0 draws nothing. |
| `MoltenCooldownDefault` | 24 | 0 or more | C a game hour | Cooling of molten metal that states no rate of its own. |
| `MoltenCoolingConstant` | 6.67 | 0.01 to 1000 | C a game hour | Cooling of metal in canals and ladles. The more surface a charge has for its bulk, the faster it cools. |
| `MoltenSandContact` | 9 | 1 to 100 | factor | How much faster metal cools in cold sand or on the ground. |
| `SandShakeoutTemperature` | 700 | 0 to 2000 | C | Cast iron can be shaken out of the sand at or under this. |
| `MoltenSpillYield` | 0.75 | 0 to 1 | share | Metal got back from a spill on stone or brick. |
| `MoltenSpillYieldCast` | 1 | 0 to 1 | share | The same on a cast iron floor. |
| `MoltenSpillYieldSand` | 1 | 0 to 1 | share | The same on sand. |
| `MoltenSpillYieldGravel` | 0.25 | 0 to 1 | share | The same on gravel. |
| `MoltenSpillYieldSoil` | 0.25 | 0 to 1 | share | The same on soil and other floors. |
| `MoltenSpillYieldBurnt` | 0.25 | 0 to 1 | share | The same on a floor that burns. |
| `MoltenBurnMinTemperature` | 200 | 0 or more | C | Standing on metal at or over this burns. |
| `MoltenBurnDamage` | 1 | 0 or more | damage a second | What that burn does. |
| `MoltenBarCells` | 3 | 1 to 64 | cells | Most set cells one crowbar use breaks out. Over 7 changes nothing. |
| `MetalLiquidThreshold` | 0.8 | 0 or more | share of melting point | Above this the metal flows. |
| `MetalHardenedThreshold` | 0.3 | 0 or more | share of melting point | Below this the metal is hard and can be chiselled. |
| `MetalGlowMinTemp` | 500 | 0 or more | C | Below this hot metal gives no light. |

### Blast: the blower and the furnaces it blows - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `TwinTubBlowerOutputPerSecond` | 418 | 0 or more | L/s | Air the blower pushes at 10 turns a minute of its crank. It follows the crank from there. |
| `TwinTubBlowerCeilingKPa` | 5.2 | 0 or more | kPa | Highest pressure the blower can reach. |
| `TwinTubBlowerShaftEfficiency` | 0.525 | 0.05 to 1 | share | Share of the shaft's work that becomes air. Lower makes the blower heavier to turn. |
| `BfBlastDemandKCharcoal` | 10.3 | 0 or more | kPa per (m3/s)^2 | How hard the charcoal furnace is to blow. |
| `BfBlastDemandKCoke` | 26.9 | 0 or more | kPa per (m3/s)^2 | How hard the coke furnace is to blow. |
| `BfBlastNeedCharcoal` | 472 | 0 or more | L/s | Air at which a charcoal furnace runs at full heat. |
| `BfBlastNeedCoke` | 620 | 0 or more | L/s | Air at which a coke furnace runs at full heat. |
| `CupolaBlastDemandK` | 3.2 | 0 or more | kPa per (m3/s)^2 | How hard the cupola is to blow. |
| `CupolaBlastNeedPerCell` | 259.4 | 0 or more | L/s | Air the cupola needs for each cell of charge. |
| `BfTightMarginC` | 267 | 0 or more | C | Heat over the melting point at which the charge starts to choke the blast. |
| `BfTightSpanC` | 100 | 0 or more | C | Each further step of this much heat chokes it more. |

### Blast furnace and cupola: heat - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `BfIronMeltingPoint` | 1482 | 0 or more | C | The hearth must reach this to melt iron. |
| `BfCombustionBaseTemp` | 950 | 0 or more | C | Heat of a lit charge before coke and blast. |
| `BfCombustionCokeGain` | 900 | 0 or more | C | Heat the fuel adds at the right fuel share and full blast. |
| `BfReferenceFuelFracCoke` | 0.0573 | 0 or more | share | Coke share of the charge the furnace's heat is reckoned at. |
| `BfReferenceFuelFracCharcoal` | 0.0261 | 0 or more | share | Charcoal share of the charge the furnace's heat is reckoned at. |
| `BfCokeSensitivity` | 0.35 | 0 or more | factor | How much more or less fuel than that changes the heat. |
| `BfMinFuelFactor` | 0.35 | 0 or more | factor | Least the fuel share can lower the heat to. |
| `BfMaxFuelFactor` | 1.25 | 0 or more | factor | Most the fuel share can raise it to. |
| `BfDefaultFuelFrac` | 0.2 | 0 or more | share | Fuel share assumed for a charge with no burden mix. |
| `BfFuelCarbonReference` | 2 | 0 or more | fuel value | The fuel value that counts as one unit of carbon. |
| `BfPreheatCoefficient` | 0.35 | 0 or more | C per C | Heat gained for each degree the blast is warmed. |
| `BfNaturalDraughtFactor` | 0.5 | 0 to 1 | share | Air a furnace gets with neither blast nor stack. |
| `BfStarvationSupplyFrac` | 0.1 | 0 or more | share | A lit furnace getting less than this share of its air counts as starved. 0 never puts it out. |
| `BfRadiationLossBase` | 120 | 0 or more | C | Heat lost through the walls. |
| `BfChargeLossFull` | 310 | 0 or more | C | Heat a full furnace spends on its cold charge. |
| `BfLetDownLossShare` | 0.1 | 0 or more | share | Part of that added when the furnace is let down to empty. |
| `BfOpenDoorTopLoss` | 10 | 0 or more | C | Heat lost while the charging door stands open. |
| `BfAmbientReferenceTemp` | 20 | 0 or more | C | Weather colder than this costs heat. |
| `BfAmbientLossPerDegree` | 1 | 0 or more | C per C | Heat lost for each degree colder. |
| `BfAmbientFallbackTemp` | 20 | 0 or more | C | Outdoor temperature used when the climate cannot be read. |
| `ShaftCoolRatePerHour` | 150 | 1 to 10000 | C a game hour | How fast a shaft furnace's standing metal cools to its hearth, and a broken one with no blast cools. |
| `ShaftBankTauHours` | 18.3 | 1 to 10000 | game hours | How slowly a banked furnace cools, or a blown blast furnace under a cooler flame. It closes about two thirds of the way in this time. |
| `BankLeakFrac` | 0.005 | 0 to 1 | share | Air that leaks into a banked furnace and burns its fuel. |
| `BankLeakLiftC` | 88 | 0 to 1000 | C | Heat over the weather a banked furnace holds while it has carbon left. |
| `BankOutTemp` | 500 | 0 to 1500 | C | A banked furnace colder than this, with no air for a game hour, is out. |
| `BreachDraughtFrac` | 0.12 | 0 to 1 | share | Air a broken, lit furnace draws through the hole. |
| `BankTopTauFrac` | 0.25 | 0.01 to 1 | share | How much sooner the top of the charge cools than the bottom. |
| `BfRacewayGasPerSecond` | 7 | 0 or more | heat units/s | Heat the gas carries up the shaft at full blast; more air than the furnace needs carries more in proportion. |
| `BfShaftGasTransferFrac` | 0.035 | 0 or more | share | Share of the gas's spare heat each unit of charge takes. |
| `BfTopHeatSinkFrac` | 0.8 | 0 or more | share | Share of the gas's heat the fresh charge at the top takes. |

### Blast furnace: iron, slag and flux - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `BfIronPerOreUnit` | 8.5 | 0 or more | units | Iron from one item of ore in the burden. |
| `BfIronPerRoastedOreUnit` | 9.2 | 1 to 20 | units | Iron from one item of roasted ore. |
| `BurdenLaidItemsPerItem` | 6 | 0 or more | items | Ore and lime items laid for one item of burden. |
| `BfSlagPerOreUnit` | 4.72222 | 0 or more | units | Slag from one unit of ore on coke. |
| `BfSlagPerOreUnitCharcoal` | 1.88889 | 0 or more | units | Slag from one unit of ore on charcoal. |
| `BfDefaultFluxFrac` | 0.05 | 0 or more | share | Flux share assumed for a charge with no burden mix. |
| `BfFluxHeatCost` | 300 | 0 to 10000 | C | Heat a charge with no flux costs. |
| `BfFluxIronLost` | 0.3 | 0 to 1 | share | Iron a charge with no flux loses to the slag. |
| `BfSlagPerExcessFlux` | 3 | 0 to 100 | items | Extra slag for each item of limestone too many. |
| `BfMeltMarginReference` | 200 | 0 or more | C | Heat over the melting point that counts as one step of faster melting. |
| `BfMeltMarginGain` | 0.75 | 0 or more | factor | Speed gained per step. 0 melts at one speed. |
| `BfMeltSpeedMin` | 0.5 | 0 or more | factor | Slowest melting, against the normal rate. |
| `BfMeltSpeedMax` | 2 | 0 or more | factor | Fastest melting. |
| `BfMakePerAirCharcoal` | 0.2183 | 0 or more | units per m3 | Iron made for each cubic metre of air on charcoal. |
| `BfMakePerAirCoke` | 0.1767 | 0 or more | units per m3 | The same on coke. |
| `BfFuelPerUnitCharcoal` | 0.006 | 0 or more | items per unit | Charcoal burnt for each unit of iron. |
| `BfFuelPerUnitCoke` | 0.00388 | 0 or more | items per unit | Coke burnt for each unit of iron. |
| `BfBurnoutFuelRetainedBottom` | 0 | 0 or more | share | Fuel left at the bottom of the shaft after the fire goes out. |
| `BfBurnoutFuelRetainedTop` | 0.4 | 0 or more | share | Fuel left at the top. Heights between are in proportion. |
| `TapDrainPerTick` | 100 | 0 or more | units | Metal a furnace tap moves each tick. |
| `TapIronStackFactor` | 1 | 0 or more | share | Part of that which leaves the iron tap. |
| `TapSlagStackFactor` | 0.8 | 0 or more | share | Part of that which leaves a tap as slag. |
| `HearthUnitsPerBand` | 640 | 0 or more | units | Metal in one layer of a hearth cell. |
| `HearthIronNotchBand` | 2 | 0 or more | layers | Height over the crucible floor where the pool of iron starts. |
| `HearthSlagSpoutBand` | 10 | 0 or more | layers | Height of the slag spout, where the crucible overflows while it is open. |

### Cupola - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `CupolaCastIronMeltingPoint` | 1200 | 0 or more | C | The cupola must reach this to melt cast iron. |
| `CupolaBlastMixPerMeltCycle` | 100 | 0 or more | units | The amount of metal the next two rows are reckoned on. |
| `CupolaCastIronPerMeltCycle` | 96 | 0 or more | units | Cast iron got from that much metal charged. |
| `CupolaSlagPerMeltCycle` | 3.2 | 0 or more | units | Slag got from that much metal charged. |
| `CupolaMetalPerCarbonUnit` | 62.4 | 0 or more | units | Metal melted for each unit of carbon burnt. |
| `CupolaRacewayGasPerCarbonUnit` | 100 | 0 or more | heat units | Heat each unit of carbon sends up the shaft. |
| `CupolaShaftGasTransferFrac` | 0.02 | 0 or more | share | Share of the gas's spare heat each unit of charge takes. |

### Charging - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `ChargeItemsPerBand` | 2 | 0 or more | items | Items in one layer of a shaft furnace's charge. |
| `CupolaChargeMetalUnitsPerBlock` | 3000 | 0 or more | units | Metal one block of cupola charge takes, besides its coke. |
| `BeddingFloorDigItems` | 16 | 0 or more | items | Burden one shovel dig takes from the bedding floor. |
| `ChargeDropPerSecond` | 8 | 0 or more | drip units/s | How fast the charging door works through its tank. |
| `ChargeBurdenBoxSeconds` | 1.5 | 0 or more | s | Time a full box of burden takes to run into a blast furnace. |
| `ChargeFuelBoxSeconds` | 4.5 | 0 or more | s | Time a full box of fuel takes. |
| `CupolaDoorDropUnitsPerSecond` | 500 | 0 or more | units/s | How fast the cupola's charging door drips. |
| `TunnelDoorCapacity` | 150 | 0 or more | units | Burden the blast furnace's charging door holds. |

### Stacks and fuel beds - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `StackDamperShutFactor` | 0.35 | 0 or more | share | Draught left with the damper shut. |
| `StackVentingFactor` | 0.6 | 0 or more | share | Draught left with a charging door open. |
| `StackGasDensityRatio` | 0.96 | 0.5 to 1 | factor | Weight of the flue gas against air. Lower draws harder. |
| `ChimneyAirPerFuelKg` | 18.73 | 5 to 50 | m3 per kg | Air a kilogram of fuel burns. |
| `GrateResistance` | 12 | 0 to 200 | velocity heads | How much a grate and its fire resist the draught. |
| `FlueFriction` | 0.012 | 0.001 to 0.1 | factor | Friction in a sooty flue. |
| `FireboxTopAirFactor` | 0.74738 | 0.1 to 1 | factor | Air a stack gives when it draws all the furnace needs. |
| `FuelItemMassCharcoalKg` | 19.2 | 1 to 1000 | kg | Weight of one charcoal item on a grate. |
| `FuelItemMassCokeKg` | 53.9 | 1 to 1000 | kg | Weight of one coke item. |
| `FuelItemMassCoalKg` | 95.9 | 1 to 1000 | kg | Weight of one black coal or anthracite item. |
| `FireboxMixPerCell` | 12 | 0 or more | fuel units | Fuel one firebox cell holds. Keep at or under the next two rows multiplied. |
| `FireboxUnitsPerLayer` | 2 | 0 or more | fuel units | Fuel in one layer of a firebox. |
| `FireboxLayersPerCell` | 6 | 0 or more | layers | Layers in one firebox cell. The model draws six. |
| `FireboxChargeLossFull` | 100 | 0 or more | C | Heat a full furnace's work takes out of the fire. |
| `ReverberatoryTransferLoss` | 100 | 0 or more | C | Heat lost carrying the flame over to the work. |
| `FireboxHeatRatePerHour` | 480 | 0 or more | C a game hour | How fast a hearth heats up. |
| `FireboxCoolRatePerHour` | 480 | 0 or more | C a game hour | How fast a hearth cools. |
| `FireboxMeltIntervalHours` | 0.08333 | 0.00833 to 24 | game hours | Time between melting steps in a firebox furnace. |
| `BoilerFuelMinTemp` | 1000 | 0 or more | C | Lowest burn temperature an item needs to be firebox fuel. |

### Puddling furnace - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `PuddlingProcessTempC` | 1400 | 0 or more | C | Heat the furnace works at. |
| `PuddlingGatherTempC` | 1380 | 0 or more | C | Below this the iron can be gathered into balls. Keep it under the row above. |
| `PuddlingFlueAreaM2` | 0.372 | 0.05 to 4 | m2 | Bore of its stack. |
| `PuddlingFiringKgPerHour` | 89 | 1 to 1000 | kg a game hour | Fuel it must burn to reach its heat. |
| `PuddlingMeltHours` | 0.25 | 0 or more | game hours | Time a full charge takes to melt. |
| `PuddlingBoilHours` | 0.6 | 0 or more | game hours | Time the boil takes while the bath is worked. |
| `PuddlingBoilHoursUnworked` | 0.8 | 0 or more | game hours | Time it takes left alone. Keep it over the row above. |
| `PuddlingStirHoldHours` | 0.08 | 0 or more | game hours | How long one stroke keeps the bath worked. |
| `PuddlingStirSettleHours` | 0.02 | 0 or more | game hours | How long the bath then takes to work fully. |
| `PuddlingBoilWastePerHour` | 2.5 | 0 or more | share a game hour | Iron a boiling bath loses to the cinder. |
| `PuddlingNatureWastePerHour` | 0.5 | 0 or more | share a game hour | Iron lost once it has come to nature and is not yet gathered. |
| `PuddlingPace` | 1 | 0 or more | factor | Speeds every puddling time. 0.5 is half speed. |
| `PuddlingCinderPerHeat` | 1 | 0 or more | items | Tap cinder a set bath leaves in the puddling hearth; set cinder in any molten holder gives this many for every 75 units, rounded down. |
| `PuddlingBreakLumpChance` | 0.75 | 0 or more | chance | Highest chance that a hit on a set bath takes a lump of 75 units. |
| `PuddlingBreakLumpUnits` | 3000 | 0 or more | units | Metal in the bath over which that chance is reckoned. |
| `PuddlingBreakChunkChance` | 0.5 | 0 or more | chance | Chance that a hit with no lump takes 25 units rather than 5. |
| `PuddlingBreakHitSec` | 0.5 | 0 or more | s | Time between hits of the chisel. |
| `PuddlingStrokeCooldownSec` | 3 | 0 or more | s | Time between strokes of the rabble. |

### Flywheel, shafts and gears - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `FlywheelInertiaNormal` | 10300 | 0.01 to 1000000 | kg m2 | How much motion the flywheel stores. |
| `FlywheelStandingNormalNm` | 749 | 0 to 10000000 | N m | Torque it takes to keep the flywheel turning. |
| `ShaftInertia` | 2.8 | 0 to 1000000 | kg m2 | What each shaft block adds to the stored motion. |
| `ShaftStandingNm` | 32.5 | 0 to 100000 | N m | Friction of one shaft block. |
| `ShaftRatingNm` | 17000 | 1 to 10000000 | N m | Torque a shaft carries without harm. |
| `ShaftUltimateNm` | 634000 | 1 to 100000000 | N m | Torque at which a shaft breaks at once. |
| `BevelBranchRatingNm` | 4100 | 1 to 10000000 | N m | Working torque of a bevel gear's side faces. |
| `BevelGearUltimateNm` | 137000 | 1 to 100000000 | N m | Torque at which its teeth break. |
| `LineGear16UltimateNm` | 131000 | 1 to 100000000 | N m | Torque at which an L16 gear pair breaks. It carries a tenth of this without harm. |
| `LineGear21UltimateNm` | 87500 | 1 to 100000000 | N m | The same for an L21 and L11 pair, measured at the L11. |

### Shafts, belts and clutches - `exlib.industry`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `MpShaftFailure` | on | on, off | on/off | Overloaded shafts, gears, belts and flywheels break. Off, they never do. |
| `MpStrainTauHours` | 1 | 0.01 to 1000 | game hours | Time an overload of twice the rating takes to break a part. |
| `MpMaxSpeed` | 2 | 0.1 to 1000 | rad/s | Top speed of any shaft. |
| `MpFrictionCoeff` | 0.05 | 0 or more | N m per rad/s | Friction that grows with speed. |
| `MpIdleTorque` | 0.5 | 0 to 1000 | N m | Least torque that keeps a shaft turning. |
| `MpGearMeshLoss` | 0.02 | 0 to 1 | share | Torque lost in each geared station. |
| `MpBeltCapSize1Nm` | 390 | 0 to 100000 | N m | Torque a belt on a small pulley takes before it slips. |
| `MpBeltCapSize2Nm` | 1300 | 0 to 100000 | N m | The same on a large pulley. |
| `MpBeltSlipFraction` | 0.8 | 0.1 to 1 | share | Part of that a slipping belt still carries. |
| `MpBeltRatedRadS` | 2 | 0.01 to 1000 | rad/s | Speed a belt's life is reckoned at. A belt that slips at this speed lasts one game day. |
| `MpBeltReachBlocks` | 8 | 1 to 16 | blocks | Farthest two pulleys may stand apart. |
| `MpClutchCapLineNm` | 2000 | 0 to 100000 | N m | Torque a clutch on a line shaft carries. |
| `MpClutchCapMainNm` | 5000 | 0 to 100000 | N m | Torque a clutch on a main shaft carries. |
| `MpClutchRampS` | 3 | 0.1 to 600 | s | Time a clutch takes to take up. |
| `MpOverrunCapNm` | 17000 | 0 to 1000000 | N m | Torque an overrunning coupling carries before it slips. |

### Waterwheel - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `BreastWheelNormalDiameter` | 5 | 0.5 to 50 | m | Width across the wheel. |
| `BreastWheelNormalFall` | 3 | 0.1 to 50 | m | Height the water falls. |
| `BreastWheelNormalBreadth` | 1 | 0.1 to 50 | m | Breadth of the wheel, which sets the water it can take. |
| `BreastWheelNormalRatio` | 4 | 1 to 20 | ratio | Turns of the shaft for one turn of the wheel. |
| `BreastWheelNormalRimSpeed` | 1.4 | 0.1 to 10 | m/s | Speed of the rim at full running. |
| `BreastWheelNormalJournal` | 0.25 | 0.01 to 2 | m | Thickness of the axle bearings. Thicker drags more. |
| `BreastWheelNormalMass` | 18798 | 100 to 10000000 | kg | Weight of the turning iron. |
| `BreastWheelNormalBucketDepth` | 0.625 | 0.1 to 5 | m | Depth of water in a full bucket. |
| `BreastWheelBucketSideClearance` | 0.16 | 0 to 1 | m | Breadth the wheel's sides take from the water. |
| `BreastWheelStreamFlow` | 0.49 | 0.001 to 100 | m3/s | Water one stream gives per metre of breadth. |
| `BreastWheelPlainRunShare` | 0.1 | 0 to 1 | share | Streams a plain run of flowing water is worth. |
| `BreastWheelEfficiency` | 0.78 | 0.01 to 1 | share | Part of the water's power the wheel takes. |
| `BreastWheelMeshEfficiency` | 0.98 | 0.01 to 1 | share | Part of that which passes the gearing. |
| `BreastWheelJournalFriction` | 0.075 | 0 to 1 | factor | Friction of the axle bearings. |

### Rolling mill, shear and fastener machines - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `RollingTempC` | 900 | 0 to 3000 | C | Stock at or over this rolls easily. |
| `RollingColdStressMultiplier` | 10 | 1 to 1000 | factor | How much harder cold stock is to roll. |
| `RollingColdSpanC` | 880 | 1 to 3000 | C | Degrees below the rolling heat at which stock is fully cold. |
| `RollingHotFlowStress` | 1000 | 0 to 1000000 | J per voxel3 | Work hot stock takes. Higher loads the shaft more. |
| `RollingStandingNm` | 32.5 | 0 to 1000000 | N m | Friction of the mill with nothing in it. |
| `RollingCoolRate` | 0.005 | 0 to 10 | factor | How fast stock cools on the floor. |
| `RollingAmbientC` | 20 | -50 to 500 | C | The temperature it cools toward. |
| `ReheatRateKPerHour` | 2.4 | 0 to 1200 | factor a game hour | How fast a piece heats on a reheat hearth. |
| `HollowFireOpenDoorSoak` | 0.5 | 0 to 1 | share | Heating speed while a door of the hollow fire is open. |
| `ShearHotStrength` | 40000 | 0 to 10000000 | J per voxel3 | Work a hot cut takes at the shear. |
| `ShearColdMultiplier` | 2 | 1 to 100 | factor | How much more a cold cut takes. |
| `ShearStandingNm` | 32.5 | 0 to 1000000 | N m | Friction of the shear. |
| `BenchHotStrength` | 190 | 0 to 10000000 | J per voxel3 | Work a hot thread cut takes at a fastener machine. |
| `BenchNailHotStrength` | 90 | 0 to 10000000 | J per voxel3 | Work a hot nail cut takes. |
| `BenchHotFlowStress` | 140 | 0 to 10000000 | J per voxel3 | Work a hot rivet head takes. |
| `BenchStandingNm` | 32.5 | 0 to 1000000 | N m | Friction of a fastener machine. |
| `NailWheelInertia` | 24.35 | 0 to 1000000 | kg m2 | Motion the nail machine's wheel stores. |

### Recipes and salvage - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `RecipeLevel` | normal | text | normal or cheap | The recipe cost level. `/exmod recipes iiex` sets it. |
| `RccBrokenDropsRatio` | 0.8 | 0 to 1 | share | Brick, mortar, clay, sand, lime, nails and rivets got back from a broken staged machine. Other parts return whole. |

### Iron grades - `exlib.industry`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `GradeEffects` | on | on, off | on/off | A tool's iron grade changes its durability, speed and damage. Off, the grade is only shown. |

### The library - `exlib`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `AmbientTemperature` | 20 | 0 or more | C | Air temperature a machine takes where the world or its air main gives none. |
| `FastForwardBudgetMs` | 20 | 0 to 200 | ms | Real time one tick spends catching machines up on missed time. 0 catches up all at once. |
| `FastForwardExactSeconds` | 1440 | 1 to 86400 | machine seconds | Part of a long absence that is caught up step by step, 120 to a game hour. The rest is skipped. |
| `RunChecksOnLoad` | on | on, off | on/off | The server checks the mods' content when it starts and logs what is wrong. |

## One setting changed in the file only

The command does not show this one. Edit `ex_values.json` with the server stopped.

- `BurdenProfiles`, under `iiex`: the three grades of burden, matched by the share of flux in the mix. On charcoal,
  under-fluxed is up to 0.03, standard 0.03 to 0.08 and over-fluxed 0.08 and up. On coke the limits are 0.045 and 0.2
  (`MinFlux`, `MaxFlux`, `MinFluxCoke`, `MaxFluxCoke`).

## Recipe costs

`/exmod recipes iiex cheap` or `normal` picks the level, and the world must be reloaded. The bills themselves are in
`ModConfig/ex_recipes.json`, under `iiex`.

## Ores and fuels of other mods

Which ores, fuels and fluxes the works takes is a list in the mod's files, `assets/iiex/config/materialroles.json`. The
mod knows these ores of other mods, when that mod is installed:

| Mod | Ore it takes |
|---|---|
| Industrial Story (`industrialstory`) | crushed hematite, crushed magnetite, roasted crushed iron |
| Expanded Matter (`em`) | crushed hematite, crushed limonite, crushed magnetite |

Another mod's item whose code begins the way vanilla's crushed iron's does is also taken, except vanilla's crushed iron
while Expanded Matter or Industrial Story is installed: with either of them vanilla's crushed iron comes from crushing
metal, not ore. No fuel or flux of another mod is listed.

The puddling fettle's grid recipe takes each ore in the table, six for four, beside vanilla's crushed iron.

With Geology Additions (`geoaddons`), dolostone crushes to crushed limestone and is a flux, and the sand and stone of its
rocks pay building stages, though the stone through-wall boxes are not made of them.
A pulverizer crushes its bog iron stone to 2.5 crushed iron on average. With Expanded Matter it gives that mod's crushed
limonite instead, and with Industrial Story limonite nuggets, to be roasted and crushed.

To add an ore, a content mod ships its own `assets/<its id>/config/materialroles.json`. A row gives the role (`ironore`,
`fuel`, `flux`, `kilnfuel` or `scrap`), the item code with its mod id, and for a fuel its value: coke is 2 and charcoal
0.56. `requiresMod` leaves the row out when that mod is absent, and `unlessMods` leaves it out when any mod of its list is
installed.

```json
{
  "materials": [
    { "role": "ironore", "code": "othermod:crushed-siderite", "requiresMod": "othermod" }
  ]
}
```

## Known incompatibilities

- **SheydersMod.** Machines look flatter and differently coloured than the vanilla blocks around them. The mod's own
  textures have no specular maps, and machine bodies that animate are lit as animated meshes, not as terrain.
