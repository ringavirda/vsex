---
public: true
mods: [iiex]
order: 2
---

# Vanilla against reality

Before we could fit real furnaces into the game, we had to find out how real the game already was. So we put its bloomery, its charcoal pit and its ingot beside the ones described in the old books. Some of it turned out to be very close, and some of it isn't close at all, and that decided what the mod builds on.

To compare them we need weights. A unit of metal is taken as 0.7 kg, as [Scale and units](scale-and-units.md) explains. A piece of charcoal is taken as 10 kg, because a coal pile holds 16 pieces in a block, and a cubic metre of charcoal weighs about 160 kg (Overman, p. 117). The books' figures are turned into metric.

## The bloomery

A bloomery is the old way to make iron: ore and charcoal burn together in a small furnace, and the iron gathers in a spongy lump, the bloom, which never quite melts. In the game it takes 6 pieces of fuel and up to 120 nuggets, burns for 10 game hours and gives you 600 units of iron.

| | In the game | In the books |
|---|---|---|
| **Time for one heat** | 10 hours | about 2 hours (Overman, p. 247); 8 to 12 hours (Agricola, p. 421) |
| **Iron from one heat** | about 420 kg | up to 45 kg (Overman, p. 248); 64 to 96 kg (Agricola, p. 421); 152 kg from the largest hearths (Bauerman, p. 241) |
| **Iron in an hour** | 42 kg | 16.6 kg (Overman, p. 383) |
| **Charcoal for a kg of iron** | 0.14 kg | 2.08 kg (Overman, p. 248); 3.4 kg (Bauerman, p. 241) |

The time is about right, and everything else is a gift. Your one small block turns out a bloom nine times as heavy as Overman's, with a fifteenth of the charcoal.

We didn't correct it, because that is how the base game is balanced and you have already played by it. Instead the bloomery became our measure for everything that comes after it. A new furnace is judged by how many bloomeries it replaces, and [How we scale from the sources](how-we-scale.md) shows how that works out.

## The charcoal pit

The charcoal pit is less generous than a real one. A block of firewood in it is 32 pieces, and you get a quarter of that back at best and an eighth at worst, on average about 6 pieces, or 60 kg. A real cubic metre of stacked wood gave 50 to 75 kg (Overman, pp. 84, 87 and 116). So the pit is about as good as a real one, and it is only the bloomery that makes so much from its charcoal.

That's why there is no single number that turns the books into the game. If we corrected for the bloomery's generosity, we would spoil the pit, which needs no correcting. So each furnace is compared with the bloomery itself, once for the iron it makes and once for the fuel it burns.

## The heat of the fuels

The base game gives every fuel a temperature and a time, and the mod leaves them alone.

| Fuel | Temperature | Burns for |
|---|---|---|
| **Coke** | 1340 C | 40 s |
| **Charcoal** | 1300 C | 40 s |
| **Anthracite** | 1200 C | 196 s |
| **Bituminous coal** | 1200 C | 84 s |
| **Lignite** | 1100 C | 77 s |
| **Contaminated coal** | 900 C | 25 s |
| **Firewood** | 700 C | 24 s |

They couldn't carry over to a blast furnace, though, because it needs 1482 C before the iron runs, and none of them reaches that. In the real furnace it was the blast that made the difference: the same charcoal burns much hotter when air is forced through it. So the mod's furnaces work out their heat from the fuel and the air together, which is described in [Furnaces and heat](/current/iiex/mechanics/furnaces-and-heat/).

## The size of an ingot

An ingot holds far more iron than it seems to. In your hand it is a small bar, but it is drawn with 42 voxels, and at the size of a block that makes it about 19 cm wide, 12 cm high and 44 cm long. It would weigh about 70 kg, more than the whole bloom from Overman's fire.

We kept that too, because the anvil is where the base game shows most clearly how much metal it means. A rod takes 40 voxels, so it costs one ingot. A plate takes 81, so it costs two. Our own castings are measured with the same ruler, so what they cost can be compared with anything you smith.
