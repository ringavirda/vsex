using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Heat;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.Tests;

/// <summary>A furnace of one block as an outside author writes it, from exlib's public members alone. The charge
/// stands in the cell above, the air main runs under it, the tap pours north, and its fire burns the fuel bed
/// behaviours and <see cref="IFurnaceHeat"/> behaviours it carries.</summary>
internal sealed class KitFurnace : ExBlockEntity {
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

  private IReadOnlyList<IFurnaceHeat> Sources() {
    _beds.Beds = [.. Behaviors.OfType<BEBehaviorFuelBed>()];
    return [_beds, .. Behaviors.OfType<IFurnaceHeat>()];
  }

  public bool TryLight() {
    if (Shaft.TotalUnits == 0 || !_fire.TryLight(Sources()))
      return false;
    MarkDirty();
    return true;
  }

  public void OpenTap() => _tap.SetPlugged(false);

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

  private void ComeDown() {
    foreach (ChargeSegment band in Shaft.At(0, 0)?.Take(SmeltUnits) ?? [])
      if (band.Material != Coke)
        Melted += band.Units;
  }

  private void Tap() {
    if (Melted > 0 && Api.World.GetItem(Metal) is { } metal)
      Melted -= _tap.TryPour(new ItemStack(metal, Melted), Heat.Temperature);
    else
      _tap.EndPour();
  }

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
}

/// <summary>A heat source of an author's own, met in full while it has power.</summary>
internal sealed class KitElement(BlockEntity blockentity)
  : BlockEntityBehavior(blockentity),
    IFurnaceHeat {
  public bool Powered { get; set; }

  public bool Glowing { get; private set; }

  public bool HasHeat => Powered;

  public float Give(HeatAsk ask) => Powered ? 1f : 0f;

  public void SetLit(bool lit) => Glowing = lit;
}
