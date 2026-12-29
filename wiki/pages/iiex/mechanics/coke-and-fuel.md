---
title: Coke and fuel
covers: ["iiex:furnace-firebox-*"]
order: 2
---

Every furnace in the mod burns solid fuel, and two different rules decide what it will take. A shaft
furnace charges fuel into its column and prices it by carbon. A reverberatory furnace loads a fuel
bed in its Firebox and prices it by burn temperature. Coke clears both, which is why the whole tier
is built around it.

## Carbon: what a shaft furnace burns

A shaft furnace makes iron by the carbon it burns in front of its tuyeres, so a fuel is worth what its carbon is worth.

| Fuel | Carbon in one item |
|---|---|
| coke | 1.0 |
| charcoal | 0.28 |

Charcoal works, but it takes more than three times as many items as coke for the same carbon. Raw coal is no fuel for a
shaft furnace: the furnace does not take it. A server owner can add other fuels, see [[Settings for server owners]].

## Burn temperature: what a firebox takes

A Firebox burns plain fuel and asks mainly that it burns hot enough. Anything that
burns at 1000 C or more goes in, which lets coke,
charcoal, anthracite and the harder coals in and keeps firewood, peat and the rest out.

The machine that owns the bed can narrow that. The [[Puddling furnace]] refuses lignite by name, as too low-rank to carry a metallurgical heat:
it burns at 1100 C and so clears the floor, which is why it has to be refused by name rather than by
temperature. Vanilla's coke oven narrows it the other way and takes only the coals that coke.

A bed holds one fuel at a time. It is drawn as 6 layers of 2 units per firebox cell, so one cell
holds 12 units, and a furnace's bed is 12 units per firebox cell it declares. The puddling furnace
has one firebox cell and its fire-hole fireplace, which holds 9, so 21 units; the two share one burn.
Clicking the bed with fuel in hand spreads one
deposit across every firebox cell of the owning furnace.

A lit firebox burns the fuel its chimney draws, from the fullest bed, whatever the heat: the stack
pulls a mass of air, and the fire burns the fuel that air carries. A puddling furnace on its stack
burns about 95 kg an hour, which is a coal item, 1.8 coke items or 4.9
charcoal items a game hour; a coal item weighs 96 kg here, a coke item 54 and a charcoal
item 19. A shut damper cuts the burn to a third and an open door to six tenths. A full bed of coal
lasts about a game day, one of coke half a day and one of charcoal four hours, and the courses drop one by one. The furnace stays lit while any bed holds fuel and goes out when they are all empty. Charging
a course into a lit bed tops it up and lengthens the burn. A bed that has gone out is lit by hand again, and a furnace that is still warm starts from the heat it has left, never under 900 C.

## The Coke Oven

Coke comes from vanilla's coke oven, a 3 x 3 x 3 chamber with a coke oven door, one chamber at a time.
