---
title: Settings for server owners
covers: []
order: 11
---

The mod works with its own settings, and you don't have to change anything. This page is for you if you run a server and want a different balance, or if you use other mods beside this one.

## Where they are

All the numbers are in `ModConfig/ex_values.json`. The machines are under `iiex`, pipes, molten metal and shafts under `exlib.industry`, and the library's own settings under `exlib`. You can also see and change them while the server is running:

- `/exmod config iiex` lists the settings.
- `/exmod config iiex EnhanceVanillaMolds true` changes one.

## The three switches

| Setting | Section | Default | What it does |
|---|---|---|---|
| `EnhanceVanillaMolds` | `iiex` | off | You can pick up a vanilla clay mold while it's full. It then burns your bare hands and spills like an iron mold. |
| `FlowPipes` | `iiex` | off | New pipes use a pipe system that isn't finished yet, in which each pipe has its own pressure. Leave this off. |
| `MpShaftFailure` | `exlib.industry` | on | Shafts, gears, belts and flywheels break if they carry too much. If you turn this off, they never do. |

## How a value is kept

You need the `controlserver` privilege for this command. What you change is saved and sent to the players who are connected, and you don't need to restart. A block that's already placed may keep the old value until its chunk is loaded again.

If you've never changed a value, it follows the mod's new default after an update. If you have, it stays as you set it. If a value is outside its range, it goes back to the default when the server starts, and you find a warning in the log.

## All settings

The heading of each table shows what to type: `/exmod config exlib.industry MpShaftFailure false`. The command also lists values of machines that you can't build in this version, and the bursting pressure and throughput of pipes, which don't do anything yet. Those aren't on this page.

### Pipes - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `FlowPipes` | off | on, off | on/off | New pipes use a pipe system that isn't finished yet, in which each pipe has its own pressure. Leave this off. |
| `ChimneyGasDrawRate` | 16 | 0 or more | L/s | How much gas a vanilla chimney pulls out of the pipe fitting it stands on. |

### Pipe network - `exlib.industry`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `LitresPerPipe` | 30 | 1 to 1000000 | L | How much one pipe holds at 1 atm. |
| `GasLeakRate` | 8 | 0 or more | L/s | How much gas each open end loses at 1 atm. At a higher pressure it loses more. |
| `LiquidLeakRate` | 10 | 0 or more | L/s | How much liquid each open end of a water run loses. |
| `EvaporationLitresPerDay` | 50 | 0 or more | L a game day | How much water evaporates. |
| `PipeGasCoolPerSecond` | 2 | 0 or more | C a second | How fast the gas in a pipe cools. |
| `PipeAmbientTemperature` | 20 | 0 or more | C | The temperature that gas in a pipe cools down to. |

### Ladles, canals and molds - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `ShankLadleMaxUnits` | 600 | 0 or more | units | How much a shank ladle holds. |
| `ShankLadlePourRate` | 50 | 0 or more | units/s | How fast you pour from a ladle you carry. |
| `ShankLadleCoverItems` | 1 | 0 or more | pieces | How much charcoal or coke you need to cover a shank ladle. |
| `LadleCapacity` | 28400 | 0 or more | units | How much the standing ladle holds. |
| `LadlePourRate` | 44 | 0 or more | units/s | How fast the standing ladle pours into the canal. |
| `LadleCoverItems` | 2 | 0 or more | pieces | How much charcoal or coke you need to cover the standing ladle. |
| `LadleCoverCooldownFactor` | 0.5 | 0 or more | factor | How fast a covered ladle cools. 0.5 is half as fast. |
| `CanalDefaultUnitCapacity` | 110 | 1 or more | units | How much one canal block holds. The canal start holds twice as much, a canal tap half. |
| `CanalDefaultDrainSpeed` | 20 | 0 or more | units/s | How fast a canal tap drains its canal. |
| `MoldDefaultUnits` | 100 | 0 or more | units | How much a large mold holds if its own file doesn't say. |
| `TapPlugClayCost` | 4 | 0 or more | fire clay | How much fire clay you need to close a furnace tap. |
| `TapUnplugClayRefund` | 0 | 0 or more | fire clay | How much fire clay you get back when you break a plug out with the rabbling bar. |
| `MoltenCooldownSpeed` | 24 | 0 or more | C a game hour | How fast metal cools in a cast iron mold. |
| `TapMoldCooldownCoefficient` | 1 | 0 or more | factor | How fast metal cools in a mold under a canal tap, compared with a mold you pour by hand. Below 1 is slower. |
| `MoltenAmbientTemperature` | 20 | 0 or more | C | The temperature that a cast iron mold and its metal cool down to. |
| `CastMoldHeatSinkFraction` | 0.7 | 0 or more | share | How much of the metal's temperature a cast iron mold takes on, which also makes it glow. |
| `CastMoldBodyCooldownPerHour` | 3000 | 0 or more | C a game hour | How fast a cast iron mold loses that heat. |
| `ClayMoldHeatCeiling` | 1340 | 0 or more | C | You can't pour metal hotter than this into a small fired clay tool mold. |
| `EnhanceVanillaMolds` | off | on, off | on/off | You can pick up a vanilla clay mold while it's full. It then burns your bare hands and spills like an iron mold. |
| `MoldBurnMinTemperature` | 200 | 0 or more | C | A full mold this hot or hotter burns your bare hands. |
| `MetalRecoveryFallback` | :item[iiex:slag] | text | item code | What you get back from metal that has no solid form of its own. The game reads this when the world loads. |

### Molten metal - `exlib.industry`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `MoltenFlowRate` | 100 | 0 or more | units/s | The most metal that can move from one canal block to the next. |
| `MoltenMinFlowAmount` | 10 | 0 or more | units | How much metal stays behind in a level canal block when the rest moves on. |
| `MoltenMoldDrawRadius` | 3 | 0 or more | canal cells | From how far away an open mold pulls in metal. 0 pulls in nothing. |
| `MoltenCooldownDefault` | 24 | 0 or more | C a game hour | How fast liquid metal cools if it doesn't have a rate of its own. |
| `MoltenCoolingConstant` | 6.67 | 0.01 to 1000 | C a game hour | How fast metal cools in canals and ladles. A small amount with a lot of surface cools faster. |
| `MoltenSandContact` | 9 | 1 to 100 | factor | How much faster metal cools in cold sand or on the ground. |
| `SandShakeoutTemperature` | 700 | 0 to 2000 | C | You can take cast iron out of the sand at or below this temperature. |
| `MoltenSpillYield` | 0.75 | 0 to 1 | share | How much metal you get back from a spill on stone or brick. |
| `MoltenSpillYieldCast` | 1 | 0 to 1 | share | The same on a cast iron floor. |
| `MoltenSpillYieldSand` | 1 | 0 to 1 | share | The same on sand. |
| `MoltenSpillYieldGravel` | 0.25 | 0 to 1 | share | The same on gravel. |
| `MoltenSpillYieldSoil` | 0.25 | 0 to 1 | share | The same on soil and other floors. |
| `MoltenSpillYieldBurnt` | 0.25 | 0 to 1 | share | The same on a floor that burns. |
| `MoltenBurnMinTemperature` | 200 | 0 or more | C | Standing on metal this hot or hotter burns you. |
| `MoltenBurnDamage` | 1 | 0 or more | damage a second | How much damage that burn does. |
| `MoltenBarCells` | 3 | 1 to 64 | cells | How many blocks of set metal you can break out with one use of a crowbar. More than 7 makes no difference. |
| `MetalLiquidThreshold` | 0.8 | 0 or more | share of melting point | Above this share of its melting point, metal is liquid. |
| `MetalHardenedThreshold` | 0.3 | 0 or more | share of melting point | Below this share of its melting point, metal is hard and you can use a chisel on it. |
| `MetalGlowMinTemp` | 500 | 0 or more | C | Below this hot metal gives no light. |

### Blast: the blower and the furnaces it blows - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `TwinTubBlowerOutputPerSecond` | 418 | 0 or more | L/s | How much air the blower gives at 10 turns a minute. At other speeds the air changes with the speed. |
| `TwinTubBlowerCeilingKPa` | 5.2 | 0 or more | kPa | The highest pressure the blower can reach. |
| `TwinTubBlowerShaftEfficiency` | 0.525 | 0.05 to 1 | share | How much of the shaft's work becomes air. If you lower it, the blower gets harder to turn. |
| `BfBlastDemandKCharcoal` | 10.3 | 0 or more | kPa per (m3/s)^2 | How hard it is to blow air into the furnace on charcoal. |
| `BfBlastDemandKCoke` | 26.9 | 0 or more | kPa per (m3/s)^2 | How hard it is to blow air into the furnace on coke. |
| `BfBlastNeedCharcoal` | 472 | 0 or more | L/s | How much air the furnace needs for full heat on charcoal. |
| `BfBlastNeedCoke` | 620 | 0 or more | L/s | How much air the furnace needs for full heat on coke. |
| `CupolaBlastDemandK` | 3.2 | 0 or more | kPa per (m3/s)^2 | How hard it is to blow air into the cupola. |
| `CupolaBlastNeedPerCell` | 259.4 | 0 or more | L/s | How much air the cupola needs for each block of charge. |
| `BfTightMarginC` | 267 | 0 or more | C | How far over the melting point the furnace has to be before the charge starts to block the air. |
| `BfTightSpanC` | 100 | 0 or more | C | Every further step of this many degrees blocks the air more. |

### Blast furnace and cupola: heat - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `BfIronMeltingPoint` | 1482 | 0 or more | C | How hot the hearth has to be to melt iron. |
| `BfCombustionBaseTemp` | 950 | 0 or more | C | How hot a lit charge gets before you count fuel and air. |
| `BfCombustionCokeGain` | 900 | 0 or more | C | How much heat the fuel adds if you have the right share of fuel and full air. |
| `BfReferenceFuelFracCoke` | 0.0573 | 0 or more | share | The share of coke in the charge that counts as right. |
| `BfReferenceFuelFracCharcoal` | 0.0261 | 0 or more | share | The share of charcoal in the charge that counts as right. |
| `BfCokeSensitivity` | 0.35 | 0 or more | factor | How much the heat changes if you charge more or less fuel than that. |
| `BfMinFuelFactor` | 0.35 | 0 or more | factor | However little fuel you charge, it still gives at least this share of its normal heat. |
| `BfMaxFuelFactor` | 1.25 | 0 or more | factor | However much fuel you charge, it gives at most this many times its normal heat. |
| `BfDefaultFuelFrac` | 0.2 | 0 or more | share | The share of fuel the game uses for a charge that doesn't have a burden mix. |
| `BfFuelCarbonReference` | 2 | 0 or more | fuel value | The fuel value that counts as one unit of carbon. |
| `BfPreheatCoefficient` | 0.35 | 0 or more | C per C | How much heat you gain for each degree the air is warmed before it goes in. |
| `BfNaturalDraughtFactor` | 0.5 | 0 to 1 | share | How much of its air a furnace gets with no blower and no chimney. |
| `BfStarvationSupplyFrac` | 0.1 | 0 or more | share | If a lit furnace gets less than this share of its air, it counts as starved. At 0 it never goes out for this reason. |
| `BfRadiationLossBase` | 120 | 0 or more | C | Heat lost through the walls. |
| `BfChargeLossFull` | 310 | 0 or more | C | How much heat the cold charge takes away in a full furnace. |
| `BfLetDownLossShare` | 0.1 | 0 or more | share | How much of that is added again when the furnace runs down to empty. |
| `BfOpenDoorTopLoss` | 10 | 0 or more | C | How much heat the furnace loses while its charging door is open. |
| `BfAmbientReferenceTemp` | 20 | 0 or more | C | The furnace loses heat if the weather is colder than this. |
| `BfAmbientLossPerDegree` | 1 | 0 or more | C per C | How much heat it loses for each degree colder. |
| `BfAmbientFallbackTemp` | 20 | 0 or more | C | The outside temperature the game uses if it can't read the climate. |
| `ShaftCoolRatePerHour` | 150 | 1 to 10000 | C a game hour | How fast the liquid metal in a shaft furnace cools down to the temperature of its hearth. A broken furnace with no air cools at this rate too. |
| `ShaftBankTauHours` | 18.3 | 1 to 10000 | game hours | How slowly a banked furnace cools, or a blast furnace whose flame gets cooler. In this time it covers about two thirds of the way. |
| `BankLeakFrac` | 0.005 | 0 to 1 | share | How much air leaks into a banked furnace and burns its fuel. |
| `BankLeakLiftC` | 88 | 0 to 1000 | C | How far above the outside temperature a banked furnace stays while it still has fuel. |
| `BankOutTemp` | 500 | 0 to 1500 | C | If a banked furnace is colder than this and has had no air for a game hour, the fire is out. |
| `BreachDraughtFrac` | 0.12 | 0 to 1 | share | How much air a broken but lit furnace pulls in through the hole. |
| `BankTopTauFrac` | 0.25 | 0.01 to 1 | share | How long the top of the charge takes to cool, compared with the bottom. 0.25 is a quarter of the time. |
| `BfRacewayGasPerSecond` | 7 | 0 or more | heat units/s | How much heat the gas carries up the furnace with full air. If the furnace gets more air than it needs, this goes up with it. |
| `BfShaftGasTransferFrac` | 0.035 | 0 or more | share | How much of the gas's spare heat each unit of charge takes. |
| `BfTopHeatSinkFrac` | 0.8 | 0 or more | share | How much of the gas's heat the fresh charge at the top takes. |

### Blast furnace: iron, slag and flux - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `BfIronPerOreUnit` | 8.5 | 0 or more | units | Iron from one item of ore in the burden. |
| `BfIronPerRoastedOreUnit` | 9.2 | 1 to 20 | units | Iron from one item of roasted ore. |
| `BurdenLaidItemsPerItem` | 6 | 1 or more | items | How many items of ore and lime you lay for one burden. |
| `BfSlagPerOreUnit` | 4.72222 | 0 or more | units | Slag from one unit of ore on coke. |
| `BfSlagPerOreUnitCharcoal` | 1.88889 | 0 or more | units | Slag from one unit of ore on charcoal. |
| `BfDefaultFluxFrac` | 0.05 | 0 or more | share | The share of lime the game uses for a charge that doesn't have a burden mix. |
| `BfFluxHeatCost` | 300 | 0 to 10000 | C | How much heat you lose if the charge has no lime. |
| `BfFluxIronLost` | 0.3 | 0 to 1 | share | How much iron you lose to the slag if the charge has no lime. |
| `BfSlagPerExcessFlux` | 3 | 0 to 100 | items | Each limestone item too many makes as much slag as this many items of ore. |
| `BfMeltMarginReference` | 200 | 0 or more | C | How many degrees over the melting point count as one step of faster melting. |
| `BfMeltMarginGain` | 0.75 | 0 or more | factor | How much faster it melts with each step. At 0 it always melts at the same speed. |
| `BfMeltSpeedMin` | 0.5 | 0 or more | factor | The slowest it can melt, compared with the normal speed. |
| `BfMeltSpeedMax` | 2 | 0 or more | factor | The fastest it can melt. |
| `BfMakePerAirCharcoal` | 0.2183 | 0 or more | units per m3 | How much iron you get for each cubic metre of air on charcoal. |
| `BfMakePerAirCoke` | 0.1767 | 0 or more | units per m3 | The same on coke. |
| `BfFuelPerUnitCharcoal` | 0.006 | 0 or more | items per unit | How much charcoal burns for each unit of iron. |
| `BfFuelPerUnitCoke` | 0.00388 | 0 or more | items per unit | How much coke burns for each unit of iron. |
| `BfBurnoutFuelRetainedBottom` | 0 | 0 or more | share | How much of the fuel at the bottom of the furnace is left after the fire goes out. |
| `BfBurnoutFuelRetainedTop` | 0.4 | 0 or more | share | How much is left at the top. In between it changes evenly. |
| `TapDrainPerTick` | 100 | 0 or more | units | How much metal runs out of a furnace tap each tick. |
| `TapIronStackFactor` | 1 | 0 or more | share | How much of that really runs out as iron. The rest stays in the hearth. |
| `TapSlagStackFactor` | 0.8 | 0 or more | share | How much of that really runs out as slag. The rest stays in the hearth. |
| `HearthUnitsPerBand` | 640 | 0 or more | units | How much metal is in one layer of a hearth block. |
| `HearthIronNotchBand` | 2 | 0 or more | layers | How many layers above the bottom of the hearth the pool of iron starts. |
| `HearthSlagSpoutBand` | 10 | 0 or more | layers | How high the slag tap is. When it is open, the hearth overflows there. |

### Cupola - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `CupolaCastIronMeltingPoint` | 1200 | 0 or more | C | How hot the cupola has to be to melt cast iron. |
| `CupolaBlastMixPerMeltCycle` | 100 | 0 or more | units | The amount of metal that the next two rows are based on. |
| `CupolaCastIronPerMeltCycle` | 96 | 0.1 or more | units | How much cast iron you get from that much metal. |
| `CupolaSlagPerMeltCycle` | 3.2 | 0 or more | units | How much slag you get from that much metal. |
| `CupolaMetalPerCarbonUnit` | 62.4 | 0.1 or more | units | How much metal melts for each unit of carbon that burns. |
| `CupolaRacewayGasPerCarbonUnit` | 100 | 0 or more | heat units | How much heat each unit of carbon sends up the furnace. |
| `CupolaShaftGasTransferFrac` | 0.02 | 0 or more | share | How much of the gas's spare heat each unit of charge takes. |

### Charging - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `ChargeItemsPerBand` | 2 | 1 or more | items | How many items are in one layer of a shaft furnace's charge. |
| `CupolaChargeMetalUnitsPerBlock` | 3000 | 0 or more | units | How much metal fits in one block of cupola charge, besides its fuel. |
| `BeddingFloorDigItems` | 16 | 0 or more | items | How much burden you get with one dig of the shovel on the bedding floor. |
| `ChargeDropPerSecond` | 8 | 0 or more | drip units/s | The door uses this number to count. To change how fast a box runs in, use the next two rows. |
| `ChargeBurdenBoxSeconds` | 1.5 | 0 or more | s | How long a full box of burden takes to run into a blast furnace. |
| `ChargeFuelBoxSeconds` | 4.5 | 0 or more | s | How long a full box of fuel takes. |
| `CupolaDoorDropUnitsPerSecond` | 500 | 0 or more | units/s | How fast metal and fuel run out of the cupola's charging door. |
| `TunnelDoorCapacity` | 150 | 0 or more | units | How much burden the blast furnace's charging door holds. |

### Stacks and fuel beds - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `StackDamperShutFactor` | 0.35 | 0 or more | share | How much of the chimney's pull is left with the damper shut. |
| `StackVentingFactor` | 0.6 | 0 or more | share | How much of the pull is left with the main door of the puddling furnace open. |
| `StackGasDensityRatio` | 0.96 | 0.5 to 1 | factor | How heavy air is compared with the gas in the chimney at the same heat. If you lower it, the chimney pulls less. |
| `ChimneyAirPerFuelKg` | 18.73 | 5 to 50 | m3 per kg | How much air burns one kilogram of fuel. |
| `GrateResistance` | 12 | 0 to 200 | velocity heads | How much the grate and its fire hold back the air. |
| `FlueFriction` | 0.012 | 0.001 to 0.1 | factor | How much a sooty chimney slows the gas down. |
| `FireboxTopAirFactor` | 0.74738 | 0.1 to 1 | factor | How much air a chimney gives when it pulls everything the furnace needs. |
| `FuelItemMassCharcoalKg` | 19.2 | 1 to 1000 | kg | The weight of one charcoal. |
| `FuelItemMassCokeKg` | 53.9 | 1 to 1000 | kg | The weight of one coke. |
| `FuelItemMassCoalKg` | 95.9 | 1 to 1000 | kg | The weight of one black coal or anthracite. |
| `FireboxMixPerCell` | 12 | 0 or more | fuel units | How much fuel one firebox block holds. Keep it at or below the next two rows multiplied together. |
| `FireboxUnitsPerLayer` | 2 | 0 or more | fuel units | How much fuel is in one layer of a firebox. |
| `FireboxLayersPerCell` | 6 | 0 or more | layers | How many layers one firebox block has. The model shows six. |
| `FireboxChargeLossFull` | 100 | 0 or more | C | How much heat the work takes away in a full furnace. |
| `ReverberatoryTransferLoss` | 100 | 0 or more | C | How much heat is lost on the way from the fire to the work. |
| `FireboxHeatRatePerHour` | 480 | 0 or more | C a game hour | How fast a hearth heats up. |
| `FireboxCoolRatePerHour` | 480 | 0 or more | C a game hour | How fast a hearth cools. |
| `FireboxMeltIntervalHours` | 0.08333 | 0.00833 to 24 | game hours | The time between two melting steps in a firebox furnace. |
| `BoilerFuelMinTemp` | 1000 | 0 or more | C | How hot an item has to burn to be firebox fuel. |

### Puddling furnace - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `PuddlingProcessTempC` | 1400 | 0 or more | C | How hot the furnace has to be to work. |
| `PuddlingGatherTempC` | 1380 | 0 or more | C | You can only gather the iron into balls at this heat or hotter. Below it, the iron is too stiff. Keep it under the row above. |
| `PuddlingFlueAreaM2` | 0.372 | 0.05 to 4 | m2 | How wide the inside of its chimney is. |
| `PuddlingFiringKgPerHour` | 89 | 1 to 1000 | kg a game hour | How much fuel it has to burn to reach its heat. |
| `PuddlingMeltHours` | 0.25 | 0.001 or more | game hours | How long a full charge takes to melt. |
| `PuddlingBoilHours` | 0.6 | 0.001 or more | game hours | How long the boil takes if you keep stirring. |
| `PuddlingBoilHoursUnworked` | 0.8 | 0.001 or more | game hours | How long it takes if you don't. Keep it over the row above. |
| `PuddlingStirHoldHours` | 0.08 | 0 or more | game hours | How long one stroke of the bar keeps the iron stirred. |
| `PuddlingStirSettleHours` | 0.02 | 0 or more | game hours | How long after that until the stroke has no effect any more and the iron burns away at the full rate. |
| `PuddlingBoilWastePerHour` | 2.5 | 0 or more | share a game hour | How much iron burns away into the cinder during the boil while you don't stir. |
| `PuddlingNatureWastePerHour` | 0.5 | 0 or more | share a game hour | How much iron burns away after the boil, for as long as you haven't gathered it and don't stir. |
| `PuddlingPace` | 1 | 0.001 or more | factor | Speeds up or slows down all the puddling times. 0.5 is half speed. |
| `PuddlingCinderPerHeat` | 1 | 0 or more | items | How much tap cinder you get from iron that has set in the hearth. Cinder that sets anywhere else gives this many for every 75 units, rounded down. |
| `PuddlingBreakLumpChance` | 0.75 | 0 or more | chance | The highest chance that a hit on set iron breaks off a lump of 75 units. |
| `PuddlingBreakLumpUnits` | 3000 | 1 or more | units | The chance of a lump is the metal left in the hearth divided by this number, up to the highest chance above. |
| `PuddlingBreakChunkChance` | 0.5 | 0 or more | chance | The chance that a hit that doesn't break off a lump gives 25 units rather than 5. |
| `PuddlingBreakHitSec` | 0.5 | 0 or more | s | The time between two hits of the chisel. |
| `PuddlingStrokeCooldownSec` | 3 | 0 or more | s | The time between two strokes of the rabbling bar. |

### Flywheel, shafts and gears - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `FlywheelInertiaNormal` | 10300 | 0.01 to 1000000 | kg m2 | How heavy the flywheel is to speed up. The higher this is, the more energy it stores. |
| `FlywheelStandingNormalNm` | 749 | 0 to 10000000 | N m | How much torque it takes just to keep the flywheel turning. |
| `ShaftInertia` | 2.8 | 0 to 1000000 | kg m2 | How much each block of shaft adds to the weight that has to be sped up. |
| `ShaftStandingNm` | 32.5 | 0 to 100000 | N m | The friction of one block of shaft. |
| `ShaftRatingNm` | 17000 | 1 to 10000000 | N m | How much torque a shaft can carry without building up strain. |
| `ShaftUltimateNm` | 634000 | 1 to 100000000 | N m | Torque at which a shaft breaks at once. |
| `BevelBranchRatingNm` | 4100 | 1 to 10000000 | N m | How much torque a bevel gear can carry to the branch without building up strain. |
| `BevelGearUltimateNm` | 137000 | 1 to 100000000 | N m | Torque at which its teeth break. |
| `LineGear16UltimateNm` | 131000 | 1 to 100000000 | N m | The torque at which a pair of L16 gears breaks. It can carry a tenth of this without building up strain. |
| `LineGear21UltimateNm` | 87500 | 1 to 100000000 | N m | The same for an L21 and L11 pair, measured at the L11. |

### Shafts, belts and clutches - `exlib.industry`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `MpShaftFailure` | on | on, off | on/off | Shafts, gears, belts and flywheels break if they carry too much. If you turn this off, they never do. |
| `MpStrainTauHours` | 1 | 0.01 to 1000 | game hours | How long a part lasts at twice its rating. |
| `MpMaxSpeed` | 2 | 0.1 to 1000 | rad/s | The top speed of the library's older shafts. The iron shafts don't use this in this version. |
| `MpFrictionCoeff` | 0.05 | 0 or more | N m per rad/s | Friction that grows with speed in the library's older shafts. The iron shafts don't use this in this version. |
| `MpIdleTorque` | 0.5 | 0 to 1000 | N m | The least torque that keeps the library's older shafts turning. The iron shafts don't use this in this version. |
| `MpGearMeshLoss` | 0.02 | 0 to 1 | share | How much torque is lost where two gears meet. |
| `MpBeltCapSize1Nm` | 390 | 0 to 100000 | N m | How much torque a belt on a size 1 pulley can carry before it slips. |
| `MpBeltCapSize2Nm` | 1300 | 0 to 100000 | N m | The same for a size 2 pulley. |
| `MpBeltSlipFraction` | 0.8 | 0.1 to 1 | share | How much of that a slipping belt still carries. |
| `MpBeltRatedRadS` | 2 | 0.01 to 1000 | rad/s | A belt that slips all the time at this speed lasts one game day. |
| `MpBeltReachBlocks` | 8 | 1 to 16 | blocks | How far apart two pulleys can be. |
| `MpClutchCapLineNm` | 2000 | 0 to 100000 | N m | How much torque a clutch on a line shaft can carry. |
| `MpClutchCapMainNm` | 5000 | 0 to 100000 | N m | How much torque a clutch on a main shaft can carry. |
| `MpClutchRampS` | 3 | 0.1 to 600 | s | How long a clutch takes to connect fully. |
| `MpOverrunCapNm` | 17000 | 0 to 1000000 | N m | How much torque a coupling that only drives one way can carry before it slips. |

### Waterwheel - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `BreastWheelNormalDiameter` | 5 | 0.5 to 50 | m | The diameter of the wheel. |
| `BreastWheelNormalFall` | 3 | 0.1 to 50 | m | How far the water falls. |
| `BreastWheelNormalBreadth` | 1 | 0.1 to 50 | m | How thick the wheel is, measured along its axle. This sets how much water it can take. |
| `BreastWheelNormalRatio` | 4 | 1 to 20 | ratio | How often the shaft turns for each turn of the wheel. |
| `BreastWheelNormalRimSpeed` | 1.4 | 0.1 to 10 | m/s | How fast the edge of the wheel moves at its normal speed. The wheel keeps its full power up to one and a half times this, and at twice this it gives nothing. |
| `BreastWheelNormalJournal` | 0.25 | 0.01 to 2 | m | How thick the axle is in its bearings. A thicker one has more friction. |
| `BreastWheelNormalMass` | 18798 | 100 to 10000000 | kg | The weight of all the iron that turns. |
| `BreastWheelNormalBucketDepth` | 0.625 | 0.1 to 5 | m | How deep the water is in a full bucket. |
| `BreastWheelBucketSideClearance` | 0.16 | 0 to 1 | m | How much of the breadth the sides of the wheel take up, where there is no water. |
| `BreastWheelStreamFlow` | 0.49 | 0.001 to 100 | m3/s | How much water one stream gives for each metre of breadth. |
| `BreastWheelPlainRunShare` | 0.1 | 0 to 1 | share | How much plain running water counts for, compared with a rapid stream. |
| `BreastWheelEfficiency` | 0.78 | 0.01 to 1 | share | How much of the water's power the wheel gets. |
| `BreastWheelMeshEfficiency` | 0.98 | 0.01 to 1 | share | How much of that gets through the gears. |
| `BreastWheelJournalFriction` | 0.075 | 0 to 1 | factor | Friction of the axle bearings. |

### Rolling mill, shear and fastener machines - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `RollingTempC` | 900 | 0 to 3000 | C | Iron this hot or hotter rolls easily. |
| `RollingColdStressMultiplier` | 10 | 1 to 1000 | factor | How much harder cold iron is to roll. |
| `RollingColdSpanC` | 880 | 1 to 3000 | C | How many degrees below rolling heat iron counts as completely cold. |
| `RollingHotFlowStress` | 1000 | 0 to 1000000 | J per voxel3 | How much work it takes to roll hot iron. If you raise it, the mill loads the shaft more. |
| `RollingStandingNm` | 32.5 | 0 to 1000000 | N m | Friction of the mill with nothing in it. |
| `RollingCoolRate` | 0.005 | 0 to 10 | factor | How fast a piece cools while it's in the rolling mill. |
| `RollingAmbientC` | 20 | -50 to 500 | C | The temperature it cools down to. |
| `ReheatRateKPerHour` | 2.4 | 0 to 1200 | factor a game hour | How fast a piece heats up on a reheat hearth. |
| `HollowFireOpenDoorSoak` | 0.5 | 0 to 1 | share | How fast a piece heats while a door of the hollow fire is open. |
| `HollowFireStackX` | 0.1875 | 0 to 0.643 | - | How much air a stack at full draught draws through the hollow fire. 0.643 is as much as full blast. |
| `ShearHotStrength` | 10500 | 0 to 10000000 | J per voxel3 | How much work it takes to cut hot iron at the shear. |
| `ShearColdMultiplier` | 2 | 1 to 100 | factor | How much more work a cold cut takes. |
| `ShearStandingNm` | 32.5 | 0 to 1000000 | N m | Friction of the shear. |
| `BenchHotStrength` | 190 | 0 to 10000000 | J per voxel3 | How much work it takes to cut a thread at a fastener machine. |
| `BenchNailHotStrength` | 90 | 0 to 10000000 | J per voxel3 | How much work it takes to cut hot nails. |
| `BenchHotFlowStress` | 140 | 0 to 10000000 | J per voxel3 | How much work it takes to form a hot rivet head. |
| `BenchStandingNm` | 32.5 | 0 to 1000000 | N m | Friction of a fastener machine. |
| `NailWheelInertia` | 24.35 | 0 to 1000000 | kg m2 | How heavy the nail machine's wheel is to speed up. The higher this is, the more energy it stores. |

### Recipes and salvage - `iiex`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `RecipeLevel` | normal | text | normal or cheap | How expensive the recipes are. You set it with `/exmod recipes iiex`. |
| `RccBrokenDropsRatio` | 0.8 | 0 to 1 | share | How much brick, mortar, clay, sand, lime, nails and rivets you get back from a broken machine that was built in stages. You get all the other parts back. |

### Iron grades - `exlib.industry`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `GradeEffects` | on | on, off | on/off | The iron grade of a tool changes how long it lasts, how fast it works and how much damage it does. If you turn this off, items only show their grade. |

### The library - `exlib`

| Setting | Default | Range | Unit | What it does |
|---|---|---|---|---|
| `AmbientTemperature` | 20 | 0 or more | C | The air temperature a machine uses if neither the world nor its air pipe gives one. |
| `FastForwardBudgetMs` | 20 | 0 to 200 | ms | How much real time each tick spends on catching machines up on time they missed. 0 does it all at once. |
| `FastForwardExactSeconds` | 1440 | 1 to 86400 | machine seconds | How much of a long absence is worked out step by step, at 120 for each game hour. The rest is skipped. |
| `RunChecksOnLoad` | on | on, off | on/off | When the server starts, it checks the content of the mods and writes what's wrong to the log. |

## One setting you can only change in the file

The command doesn't show this one. Stop the server and edit `ex_values.json`.

- `BurdenProfiles`, under `iiex`: the three grades of burden, set by the share of lime in the mix. On charcoal,
  under-fluxed is up to 0.03, standard 0.03 to 0.08 and over-fluxed 0.08 and up. On coke the limits are 0.045 and 0.2
  (`MinFlux`, `MaxFlux`, `MinFluxCoke`, `MaxFluxCoke`).

## Recipe costs

`/exmod recipes iiex cheap` or `normal` chooses how expensive the recipes are. You have to reload the world after that.
The recipe costs themselves are in `ModConfig/ex_recipes.json`, under `iiex`.

## Ores and fuels of other mods

The file `assets/iiex/config/materialroles.json` lists which ores, fuels and fluxes the mod's machines take. If one of
these mods is installed, you can use its ore:

| Mod | Ore you can use |
|---|---|
| Industrial Story (`industrialstory`) | crushed hematite, crushed magnetite, roasted crushed iron |
| Expanded Matter (`em`) | crushed hematite, crushed limonite, crushed magnetite |

You can also use an item of another mod if its code begins like vanilla's crushed iron. The exception is vanilla's own
crushed iron while Expanded Matter or Industrial Story is installed. With either of them you get it by crushing metal,
not ore. The list has no fuel or flux from other mods.

You can make puddling fettle from every ore in the table, four from every six, as you can from vanilla's crushed iron.

With Geology Additions (`geoaddons`):

- Dolostone crushes to crushed limestone, so you can use it as lime.
- You can build stages with the sand and stone of its rocks, but you can't make the stone through-wall boxes from them.
- Its bog iron stone gives 2.5 crushed iron on average in a pulverizer. With Expanded Matter you get that mod's crushed
  limonite instead. With Industrial Story you get limonite nuggets, which you roast and crush.

If you make a content mod and want to add an ore, ship your own `assets/<its id>/config/materialroles.json`. Each row
gives the role (`ironore`, `fuel`, `flux`, `kilnfuel` or `scrap`) and the item code with its mod id. A fuel also needs
its value: coke is 2 and charcoal 0.56. `requiresMod` skips the row when that mod isn't installed, and `unlessMods`
skips it when any mod in its list is.

```json
{
  "materials": [
    { "role": "ironore", "code": "othermod:crushed-siderite", "requiresMod": "othermod" }
  ]
}
```

## Ore deposits of other mods

You can use Interesting Ore Gen (`interestingoregen`) beside this mod. We tested its version 3.1.0 with version 0.7.0 of
this mod, and in a new world you get the ore of both.

If your world was made with Interesting Ore Gen, you can add this mod later. The seams then only appear in land that
hasn't been generated yet, so you have to travel further out to find one. It doesn't work the other way round, because
Interesting Ore Gen only places its ore in a world that was made with it. If you add it to an older world, you get none
of its ore there, with or without this mod.

## Known incompatibilities

- **SheydersMod.** The machines look flatter than the vanilla blocks around them, and their colors are different. This
  is because the mod's textures have no specular maps, and the game lights animated machines differently from normal
  blocks.
