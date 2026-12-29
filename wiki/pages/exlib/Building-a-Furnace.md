# Building a furnace

A furnace is a block entity of your own that owns a few parts from `ExpandedLib.Industry.Heat`. The parts hold the
temperature, the air, the charge, the fire and the tap, and save them. Your code decides when the fire lights, how the
charge comes down and when the furnace taps. The mod depends on exlib only. The shaft and firebox furnaces of IIEX stay
closed: they are not a base class for other mods.

The examples are from `KitFurnace`, a furnace of one block which the library's tests run. The charge stands in the cell
above it, an air main runs under it and it pours to the north. The entity and its block are registered like any other
(see [Registries](Registries)).

| Part | Holds |
| --- | --- |
| `HeatBody` | the chamber's temperature and the air's around it |
| `AirPort` | the draw on the air main |
| `ChargeShaft` | the charge, a column a cell of the floor |
| `Fire` | whether the fire burns |
| `FuelBeds`, `IFurnaceHeat` | what the fire burns |
| `TapPort` | the plug, the pour and its stream |

## The parts

```csharp
private const float FireC = 1200f;
private const float MeltC = 1150f;
private const float HeatPerHour = 600f;
private const float CoolPerHour = 100f;
private const float Resistance = 20f;
private const float FuelKgPerHour = 4f;
private const int SmeltUnits = 4;
private const string Coke = "game:coke";

private static readonly AssetLocation Metal = new("game:ingot-iron");

private static readonly Vec3i[] ChargeCells = [new(0, 1, 0)];
```

```csharp
private readonly AirPort _air;
private readonly Fire _fire = new();
private readonly FuelBeds _beds = new(code =>
  FuelBedRegistry.For(code)?.Kg ?? 1f
);
private readonly TapPort _tap;

public KitFurnace() {
  _air = new AirPort(this);
  Shaft = new ChargeShaft(() => ChargeCells, () => 16, code => code == Coke);
  _tap = new TapPort(
    this,
    () => Pos.NorthCopy(),
    at => Api.World.BlockAccessor.GetBlockEntity(at) as ILiquidMetalSink
  );
}

public HeatBody Heat { get; } = new();

public ChargeShaft Shaft { get; }

public bool Lit => _fire.Lit;

/// <summary>Units of metal melted and not yet tapped.</summary>
public int Melted { get; private set; }
```

`ChargeShaft` asks for the cells charge stands in, what one cell holds and which codes are fuel; what a unit is, is
yours. `TapPort` asks for the cell it pours into and what takes metal there. None of them is asked in the constructor,
so the lambdas may read `Pos` and `Api`.

Loading is the shaft's `NextFor` and `RoundFor`. How a player gets the material in is yours.

```csharp
public void Load(string material, int units) {
  ChargeColumn? column = Shaft.NextFor(material, null, true, out int room);
  column?.Push(
    material,
    Math.Min(units, room),
    Heat.Ambient,
    default,
    Shaft.RoundFor(material)
  );
  MarkDirty();
}
```

## The fire and its fuel

A fuel bed is a block entity behaviour. Name `iiex.BEBehaviorFirebox` in the blocktype's `entityBehaviors`, or add
`BEBehaviorFuelBed` to a code-first definition. A second bed on the same block is `iiex.BEBehaviorFireplaceBed`. exlib
registers both names itself: your mod needs no iiex. The bed holds and saves the fuel, and takes what burns at 1000 C or more unless the blocktype states `minBurnC`. `FuelBeds`
burns it by the kilogram and asks you the mass of an item: `KitFurnace` reads `kg` of the item's `fuelbed` attribute
and takes 1 kg where it states none.
Anything else that heats is an `IFurnaceHeat` of your own:

```csharp
internal sealed class KitElement(BlockEntity blockentity)
  : BlockEntityBehavior(blockentity),
    IFurnaceHeat {
  public bool Powered { get; set; }

  public bool Glowing { get; private set; }

  public bool HasHeat => Powered;

  public float Give(HeatAsk ask) => Powered ? 1f : 0f;

  public void SetLit(bool lit) => Glowing = lit;
}
```

The furnace hands all of them to `Fire` in the order it draws on them: the second is asked only for what the first did
not meet.

```csharp
private IReadOnlyList<IFurnaceHeat> Sources() {
  _beds.Beds = [.. Behaviors.OfType<BEBehaviorFuelBed>()];
  return [_beds, .. Behaviors.OfType<IFurnaceHeat>()];
}
```

`Fire` alone tells a source whether it is lit.

## When it lights

This part is yours. `KitFurnace` lights when there is charge in the shaft and a source has heat; `Fire.TryLight` refuses a
fire that burns already and one with nothing to burn. Call it from whatever the player does: an interaction, a signal, a
timer.

```csharp
public bool TryLight() {
  if (Shaft.TotalUnits == 0 || !_fire.TryLight(Sources()))
    return false;
  MarkDirty();
  return true;
}
```

## One tick

Call this on the server from a tick listener, with the real seconds since the last call, which the blower's air is
counted in, and the game hours, which heat and fuel are counted in.

```csharp
public void Step(float seconds, float hours) {
  var before = (Heat.Temperature, Shaft.TotalUnits, Lit, Melted);
  Heat.ReadAmbient(this, 20f);
  IReadOnlyList<IFurnaceHeat> sources = Sources();
  _fire.Show(sources);
  float litres = _air.Take([Pos.DownCopy()], Resistance, seconds).Litres;
  var ask = new HeatAsk(hours, FuelKgPerHour * hours);
  if (_fire.Lit && Fire.Burn(sources, ask) <= 0f)
    _fire.GoOut(sources);

  if (_fire.Lit && litres > 0f && Shaft.TotalUnits > 0) {
    Heat.Chase(FireC, HeatPerHour, CoolPerHour, hours);
    if (Heat.Temperature >= MeltC)
      ComeDown();
  } else
    Heat.Cool(CoolPerHour, hours);
  Tap();
  if ((Heat.Temperature, Shaft.TotalUnits, Lit, Melted) != before)
    MarkDirty();
}
```

`MarkDirty` sends the entity to the clients and marks its chunk to be saved. The heat, the charge, the fire and
`Melted` change without that call, so the furnace makes it wherever it changes them.

`Take` shares each [air main](Block-Networks#air-mains) under the intake cells with whatever else draws on it.
`Fire.Burn` returns the share of the ask met, so a fire whose sources met none of it goes out.

## How the charge comes down

This part is yours. `KitFurnace` takes four units off the bottom of its column in each step at the melting heat; fuel
is gone and the rest is melted.

```csharp
private void ComeDown() {
  foreach (ChargeSegment band in Shaft.At(0, 0)?.Take(SmeltUnits) ?? [])
    if (band.Material != Coke)
      Melted += band.Units;
}
```

## When it taps

This part is yours. A new port is plugged; `SetPlugged(false)` opens it. `TryPour` returns the units that left, which the
furnace takes off what it holds.

```csharp
public void OpenTap() => _tap.SetPlugged(false);
```

```csharp
private void Tap() {
  if (Melted > 0 && Api.World.GetItem(Metal) is { } metal)
    Melted -= _tap.TryPour(new ItemStack(metal, Melted), Heat.Temperature);
  else
    _tap.EndPour();
}
```

The stream shows only when the block declares a `moltenSpout` attribute with `lip`, `landing`, `width` and `depth`
(see [Pouring from a spout](Block-Networks#pouring-from-a-spout)); without it the metal pours unseen.

A sink is any `ILiquidMetalSink` entity in the cell. A furnace with no liquid output needs no `TapPort`.

## Leaving and saving

The furnace takes itself off the main when it is removed, and builds, refreshes and frees the tap's stream.

```csharp
public override void Initialize(ICoreAPI api) {
  base.Initialize(api);
  _tap.Build();
}

public override void OnBlockRemoved() {
  base.OnBlockRemoved();
  _air.Close();
  _tap.Dispose();
}

public override void OnBlockUnloaded() {
  base.OnBlockUnloaded();
  _tap.Dispose();
}

public override void FromTreeAttributes(
  ITreeAttribute tree,
  IWorldAccessor worldForResolving
) {
  base.FromTreeAttributes(tree, worldForResolving);
  _tap.Refresh();
}
```

Each part declares its own tree keys under the names you give. The bed behaviour saves itself.

```csharp
protected override void DeclareState(ExBlockState state) {
  Heat.Declare(state, "heat");
  Shaft.Declare(
    state,
    "column",
    "round",
    "burdenSinceFuel",
    () => $"kit furnace at {Pos}"
  );
  _fire.Declare(state, "lit");
  _beds.Declare(state, "owed");
  _tap.Declare(state);
  state.Int("melted", () => Melted, v => Melted = v);
}
```
