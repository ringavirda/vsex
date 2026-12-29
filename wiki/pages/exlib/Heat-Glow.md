# Heat Glow

A part of a block shows its temperature the way hot metal does in the game: cold metal in its own texture, dull red
from about 700 C, red at 900, yellow from 1100. The block names the hot groups of its shape, its block entity answers
their temperature, and the library draws the glow. A mod writes no curve, colour or texture.

## Declaring the parts

In the definition, or as the same key in the blocktype:

```csharp
def.HeatGlow("Pigs", "Plate");
```

```json
"attributes": { "heatGlow": { "groups": { "Pigs": {}, "Plate": {} } } }
```

Each name is a top-level group of the shape. A group's own faces are the part `Pigs/*`, and each child of the group,
with everything under it, is a part of its own, `Pigs/A`. A declared part loses the glow its shape gives it. A name the
shape lacks, groups that are not an object and a block whose entity cannot answer are each logged as an error at load.

A group of burning fuel is declared `"as": "fuel"` and draws as under [Burning fuel](#burning-fuel):

```json
"attributes": { "heatGlow": { "groups": { "Coke": { "as": "fuel" } } } }
```

Every other group is hot metal. A group that is no metal piece (slag, sand, lining, a molten surface) is declared
`"as": "surface"`, and a metal group with some faces that are none lists their texture codes:

```json
"attributes": {
  "heatGlow": {
    "groups": {
      "Fettle": { "as": "surface" },
      "Balls": { "surfaceTextures": ["fettle"] }
    }
  }
}
```

## Answering the heat

The block entity implements `IGlowsWithHeat`:

```csharp
float? IGlowsWithHeat.HeatOf(string path) => path == "Pigs/A" ? _pigsC : null;
```

The answer is degrees C, or null for a part that shows no heat now. It is read on the main thread and on the tesselation
thread.

## Drawing it

The mesh is drawn through `OnTesselation`. One reading gives the key of the mesh and the shape to tesselate:

```csharp
HeatShape heat = HeatShape.Read(shape, Block, this, _shown);
string key = "stage3|" + heat.Key;
tesselator.TesselateShape(
  "my block",
  heat.Heated(shape),
  out MeshData mesh,
  HeatTextures.For(capi, Block, shape, tesselator)
);
```

- `Key` is empty while nothing glows. Put it into the mesh key, and redraw the block when it changes.
- Use the source of `HeatTextures.For` for a cold mesh too.
- Read only the elements that are drawn, so that the key does not move for a part nobody sees.
- `shape` is not modified, so it can be the one parsed shape of `ExMeshCache.SharedShape`.

## Falling heat

A band is 50 C wide. Pass the reading that is on screen as the last argument of `HeatShape.Read`, and a falling band is
held until the temperature is more than `HeatGlow.FallHoldC` (60 C) under its lower edge. A piece that cools and is
reheated about an edge is then not redrawn each time. A rise is taken at once.

## A hot item or a moving part

`HeatShape.At(tempC)` puts one band over a whole shape, for a hot item in the hand or a part that is hot all through.
It draws hot metal; `HeatShape.Surface(tempC)` is the same for what is no metal piece.
`HeatTextures.ForCollectible(capi, collectible, shape, plain)` is its texture source, for any item or block, on the block atlas.

```csharp
HeatShape heat = HeatShape.At(tempC, _shown);
tesselator.TesselateShape(
  "hot piece",
  heat.Heated(shape),
  out MeshData mesh,
  HeatTextures.ForCollectible(capi, stack.Collectible, shape, null)
);
```

An item laid into a chunk mesh takes one call, which gives the item's own mesh with its textures heated and its
vertices glowing, or the cold mesh under 550 C. Key that mesh by the item and `HeatGlow.Band(tempC)`:

```csharp
MeshData? mesh = HeatTextures.MeshOf(capi, tesselator, stack.Item, tempC);
```

`HeatGlow.Set(mesh, tempC)` writes the vertex glow alone into a mesh that already wears heated textures.

## The two looks of a heated texture

`HeatTextures` bakes the heat into the texture, one atlas texture for each source texture, band and look.

- Metal (`ShadeMetal`): in full daylight the face shows the colour the anvil's work-item shader gives the live piece.
  In the dark it reads dimmer than the live piece.
- Surface (`Shade`, and `TextureAt` with `surface: true`): the game's colour for metal in a mould.

## Burning fuel

`HeatShape.Fuel(tempC)` is `HeatShape.Surface` for a stripe or bed of burning fuel. From 850 C, where
`HeatGlow.Embers(band)` is true, its faces take the game's ember texture; under it they take their own texture, turned
toward the ember's by the band, so coal reddens as it heats.
Both glow by the band.

`HeatGlow` is the curve: `Vertex`, `Color`, `Band`, `BandTemp` and `Embers`, and `Set` puts it on a mesh.

## Live draws

A renderer of your own takes its heat from `HeatShader`, on the render thread:

| What is drawn | Call | Colour |
|---|---|---|
| A surface or stream of metal, on the standard shader | `HeatShader.Surface(capi, shader, stack, tempC)` sets the tint, average colour, temperature glow mode, glow colour and extra glow | held from 1200 C |
| A work piece on the game's anvil work-item shader | `HeatShader.BeginWork(capi, tempC, light)`, your matrices and draw, `HeatShader.EndWork(capi, prog)` | not held, goes white |
| A work piece on the standard shader | `HeatShader.Work(shader, tempC)` sets the temperature glow mode, glow colour and extra glow | not held |

`BeginWork` turns face culling off.

## Block light

`HeatGlow.Light(tempC, lit)` is the block light of hot metal, 0 to 24 in six steps of 4: the first at 500 C and one
more every 120 C. Pass the value the cells last lit at as `lit`, and a falling temperature keeps it until it is 20 C
under the step's start. [Helpers-and-Renderers](Helpers-and-Renderers) has the relight of the cells.
