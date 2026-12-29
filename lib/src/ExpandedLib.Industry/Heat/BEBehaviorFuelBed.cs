using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace ExpandedLib.Industry.Heat;

/// <summary>A fuel bed as a composable block-entity behaviour: one cell's worth of a single fuel,
/// drawn as stacked layers and burned down layer by layer. A blocktype names it
/// <c>iiex.BEBehaviorFirebox</c>; its properties are <c>layers</c>, <c>unitsPerLayer</c>, <c>capacity</c>,
/// <c>minBurnC</c> (deg C), <c>bedElement</c> and <c>layerPrefix</c>, all optional. It saves under
/// <c>fireboxUnits</c>, <c>fireboxLit</c> and <c>fireboxFuel</c>.</summary>
[BlockEntityBehaviorRegister("iiex.BEBehaviorFirebox", PrefixModId = false)]
public class BEBehaviorFuelBed(BlockEntity blockentity)
  : ExBlockEntityBehavior(blockentity) {
  #region Fuel

  /// <summary>Whether <paramref name="stack"/> burns hot enough to be a bed's fuel at the default lowest
  /// temperature (<see cref="SetDefaults"/>), read from the item's own <c>combustibleProps</c>. A placed bed
  /// answers for itself through <see cref="Burns"/>.</summary>
  /// <returns>False for <c>null</c> and for a stack that does not burn, whatever the default.</returns>
  public static bool IsFuel(ItemStack? stack) =>
    BurnsAt(stack, _defaultMinBurnC());

  private static bool BurnsAt(ItemStack? stack, float minBurnC) {
    float burns = BurnTemperatureOf(stack);
    return burns > 0f && burns >= minBurnC;
  }

  /// <summary>Whether <paramref name="stack"/> lights a bed rather than feeding it: the firestarter, or a block carrying the <c>CanIgnite</c> behaviour such as a lit torch.</summary>
  public static bool IsIgniter(ItemStack? stack) =>
    stack?.Collectible is ItemFirestarter
    || stack?.Block?.HasBehavior<BlockBehaviorCanIgnite>() == true;

  /// <summary>Burn temperature (deg C) of <paramref name="stack"/>, or 0 when it does not burn.</summary>
  public static float BurnTemperatureOf(ItemStack? stack) =>
    stack?.Collectible?.CombustibleProps?.BurnTemperature ?? 0f;

  /// <summary>Burn duration (seconds per unit) of <paramref name="stack"/>, or 0 when it does not burn.</summary>
  public static float BurnDurationOf(ItemStack? stack) =>
    stack?.Collectible?.CombustibleProps?.BurnDuration ?? 0f;

  #endregion

  #region Geometry

  private static Func<int> _defaultLayers = LibraryLayers;
  private static Func<int> _defaultUnitsPerLayer = LibraryUnitsPerLayer;
  private static Func<float> _defaultMinBurnC = LibraryMinBurnC;

  private static int LibraryLayers() => 6;

  private static int LibraryUnitsPerLayer() => 2;

  private static float LibraryMinBurnC() => 1000f;

  private static readonly RegistryOwners _setDefaultsOwners = new(
    "BEBehaviorFuelBed"
  );

  // Back to the library's own defaults, which count as no mod's choice, until a mod's next SetDefaults.
  internal static void ResetForWorld() {
    _defaultLayers = LibraryLayers;
    _defaultUnitsPerLayer = LibraryUnitsPerLayer;
    _defaultMinBurnC = LibraryMinBurnC;
    _setDefaultsOwners.Clear();
  }

  /// <summary>Sets the values a bed takes where its blocktype states none. Process-wide; the last call
  /// wins, and other values from another mod log a Warning. A server's load start returns them to 6 layers of 2 units and fuel from 1000 deg C, so a mod calls
  /// this from <c>Start</c>.</summary>
  /// <param name="layers">Drawn layers in one cell; under 1 counts as 1. Read as a bed is made.</param>
  /// <param name="unitsPerLayer">Fuel units one drawn layer holds; under 1 counts as 1. Read as a bed is
  /// made.</param>
  /// <param name="minBurnC">Lowest burn temperature, deg C, of a fuel. Read at every fuel check.</param>
  [MethodImpl(MethodImplOptions.NoInlining)]
  public static void SetDefaults(
    Func<int> layers,
    Func<int> unitsPerLayer,
    Func<float> minBurnC
  ) {
    _setDefaultsOwners.Take(
      "SetDefaults",
      RegistryOwners.NameOf(Assembly.GetCallingAssembly()),
      Equals(_defaultLayers, layers)
        && Equals(_defaultUnitsPerLayer, unitsPerLayer)
        && Equals(_defaultMinBurnC, minBurnC)
    );
    _defaultLayers = layers;
    _defaultUnitsPerLayer = unitsPerLayer;
    _defaultMinBurnC = minBurnC;
  }

  /// <summary>Element group name a bed with no <c>bedElement</c> property draws its courses under,
  /// matching the shape's own <c>Coke/CokeL1</c>..<c>CokeL6</c> group.</summary>
  public const string DefaultBedElement = "Coke";

  /// <summary>Layer-name prefix a bed with no <c>layerPrefix</c> property draws its courses under.</summary>
  public const string DefaultLayerPrefix = "CokeL";

  private int _layersPerCell = Math.Max(1, _defaultLayers());
  private int _unitsPerLayer = Math.Max(1, _defaultUnitsPerLayer());
  private int _capacity;
  private float? _minBurnC;
  private string _bedElement = DefaultBedElement;
  private string _layerPrefix = DefaultLayerPrefix;

  /// <summary>Drawn layers in this bed, from the behaviour's <c>layers</c> property.</summary>
  public int LayersPerCell => _layersPerCell;

  /// <summary>Fuel units one drawn layer of this bed holds, from <c>unitsPerLayer</c>; with an own
  /// <c>capacity</c>, that capacity over the layers, rounded up.</summary>
  public int UnitsPerLayer =>
    HasOwnCapacity
      ? (_capacity + LayersPerCell - 1) / LayersPerCell
      : _unitsPerLayer;

  /// <summary>Whether the blocktype states this bed's <c>capacity</c> itself rather than leaving it to
  /// layers times units.</summary>
  public bool HasOwnCapacity => _capacity > 0;

  /// <summary>Units this bed holds when full: its own <c>capacity</c> when declared, else layers times
  /// units per layer.</summary>
  public int CellCapacity =>
    HasOwnCapacity ? _capacity : LayersPerCell * _unitsPerLayer;

  /// <summary>Lowest burn temperature, deg C, of a fuel this bed takes: the behaviour's <c>minBurnC</c>
  /// property, or the default of <see cref="SetDefaults"/>.</summary>
  public float MinBurnC => _minBurnC ?? _defaultMinBurnC();

  /// <summary>Element group this bed's courses draw under, from the behaviour's <c>bedElement</c>
  /// property.</summary>
  public string BedElement => _bedElement;

  /// <summary>Layer-name prefix this bed's courses draw under, from <c>layerPrefix</c>.</summary>
  public string LayerPrefix => _layerPrefix;

  public override void Initialize(ICoreAPI api, JsonObject properties) {
    base.Initialize(api, properties);
    _layersPerCell = Math.Max(1, properties["layers"].AsInt(_defaultLayers()));
    _unitsPerLayer = Math.Max(
      1,
      properties["unitsPerLayer"].AsInt(_defaultUnitsPerLayer())
    );
    _capacity = Math.Max(0, properties["capacity"].AsInt(0));
    _minBurnC = properties["minBurnC"].Exists
      ? properties["minBurnC"].AsFloat()
      : null;
    _bedElement = properties["bedElement"].AsString(_bedElement);
    _layerPrefix = properties["layerPrefix"].AsString(_layerPrefix);
  }

  /// <summary>The element paths a bed of <paramref name="layers"/> courses draws, bottom-first, at this
  /// bed's own <see cref="BedElement"/>/<see cref="LayerPrefix"/>.</summary>
  public List<string> ElementsFor(int layers) {
    var keep = new List<string>();
    for (int i = 1; i <= layers; i++)
      keep.Add(_bedElement + "/" + _layerPrefix + i);
    return keep;
  }

  /// <summary><paramref name="built"/> with this bed's element group replaced by exactly the courses it is
  /// standing: none while empty, <see cref="LayerCount"/> when not. Null passes through unchanged.</summary>
  public string[]? ComposeOver(string[]? built) {
    if (built == null)
      return null;

    string prefix = _bedElement + "/";
    var kept = new List<string>(built.Length + LayersPerCell);
    bool raised = false;
    foreach (string element in built) {
      if (
        element == _bedElement
        || element.StartsWith(prefix, StringComparison.Ordinal)
      ) {
        raised = true;
        continue;
      }
      kept.Add(element);
    }

    if (raised)
      foreach (string course in ElementsFor(LayerCount))
        kept.Add(course + "/*");
    return [.. kept];
  }

  /// <summary><see cref="ElementsFor"/> at the shipped defaults, for a caller with no live bed to
  /// ask.</summary>
  public static List<string> DefaultElementsFor(int layers) {
    var keep = new List<string>();
    for (int i = 1; i <= layers; i++)
      keep.Add(DefaultBedElement + "/" + DefaultLayerPrefix + i);
    return keep;
  }

  #endregion

  #region State

  /// <summary>Fuel units in this cell, 0..<see cref="CellCapacity"/>.</summary>
  public int Units { get; private set; }

  /// <summary>Code of the fuel this cell holds, or <c>null</c> when empty. One fuel per bed.</summary>
  public string? FuelCode { get; private set; }

  /// <summary>How many drawn layers are standing, 0..<see cref="LayersPerCell"/>. Rounds down: a course stands only once its units are in.</summary>
  public int LayerCount =>
    Math.Min(LayersPerCell, Units * LayersPerCell / CellCapacity);

  /// <summary>Room left in this cell, in units.</summary>
  public int Free => Math.Max(0, CellCapacity - Units);

  /// <summary>Whether the bed is at capacity, which is what a furnace sizes its capacity against.</summary>
  public bool IsFull => Units >= CellCapacity;

  #endregion

  /// <summary>Whether the bed is burning, and drawn as ember: a copy of its furnace's <see cref="Fire"/>.</summary>
  public bool Lit { get; private set; }

  /// <summary>Marks the bed burning or not, redrawing it when that changes.</summary>
  internal void SetLit(bool lit) {
    if (Lit == lit)
      return;
    Lit = lit;
    Dirty();
  }

  /// <summary>Syncs and redraws, or does nothing before <c>Initialize</c> has run.</summary>
  private void Dirty() {
    if (Api != null)
      Blockentity.MarkDirty(true);
  }

  #region Charging

  /// <summary>The sound of fuel going into the bed or a course coming out, as vanilla's coal pile plays.</summary>
  internal static readonly AssetLocation FuelSound = new(
    "game:sounds/block/charcoal"
  );

  /// <summary>Whether <paramref name="stack"/> burns hot enough for this bed, whatever the bed holds.</summary>
  /// <returns>True when its burn temperature is above 0 and at least <see cref="MinBurnC"/>; false for
  /// <c>null</c>.</returns>
  public bool Burns(ItemStack? stack) => BurnsAt(stack, MinBurnC);

  /// <summary>Whether this bed accepts <paramref name="stack"/>: a fuel it <see cref="Burns"/>, and either the
  /// fuel already in it or any fuel when it is empty.</summary>
  public bool Accepts(ItemStack? stack) =>
    Burns(stack)
    && (FuelCode == null || FuelCode == stack!.Collectible.Code.ToString());

  /// <summary>Puts up to <paramref name="maxUnits"/> units of <paramref name="stack"/> into the bed and
  /// returns how many it took. Does not shrink <paramref name="stack"/> itself.</summary>
  public int TryAdd(ItemStack? stack, int maxUnits) {
    if (maxUnits <= 0 || !Accepts(stack))
      return 0;
    int taken = Math.Min(Math.Min(maxUnits, Free), stack!.StackSize);
    if (taken <= 0)
      return 0;

    FuelCode ??= stack.Collectible.Code.ToString();
    Units += taken;
    Dirty();
    ExSounds.Play(Api, Blockentity.Pos, FuelSound);
    return taken;
  }

  /// <summary>Burns <paramref name="units"/> off the bed and returns how many were actually there.</summary>
  public int Consume(int units) {
    if (units <= 0 || Units <= 0)
      return 0;
    int burnt = Math.Min(units, Units);
    Units -= burnt;
    if (Units <= 0)
      FuelCode = null;
    Dirty();
    return burnt;
  }

  /// <summary>Everything in the bed as one stack, for a break.</summary>
  public ItemStack? Contents() => StackOf(Units);

  /// <summary>Empties the bed without producing anything. Called after <see cref="Contents"/> has been
  /// dropped.</summary>
  public void Clear() {
    if (Units == 0 && FuelCode == null)
      return;
    Units = 0;
    FuelCode = null;
    Dirty();
  }

  /// <summary><paramref name="units"/> of the held fuel as a stack. Resolves items before blocks.</summary>
  private ItemStack? StackOf(int units) {
    if (units <= 0 || FuelCode == null || Api == null)
      return null;
    var code = new AssetLocation(FuelCode);
    if (Api.World.GetItem(code) is { } item)
      return new ItemStack(item, units);
    if (Api.World.GetBlock(code) is { } block)
      return new ItemStack(block, units);
    return null;
  }

  #endregion

  #region Serialization

  /// <summary>Prefix of the keys this bed saves under. A block entity hosting two beds gives each its own,
  /// so their units and fuel do not overwrite one another.</summary>
  protected virtual string StateKey => "firebox";

  // Hand-declared, not [Persist]: the fuel code is written even when null, clearing the key. Units read
  // first, so a fuel that no longer resolves drops them with it.
  protected override void DeclareState(ExBlockState state) =>
    state
      .Int(StateKey + "Units", () => Units, v => Units = v)
      .Bool(StateKey + "Lit", () => Lit, v => Lit = v)
      .Tree(
        StateKey + "Fuel",
        t => t.SetString(StateKey + "Fuel", FuelCode ?? ""),
        (t, world) => {
          string? fuel = t.GetString(StateKey + "Fuel");
          FuelCode =
            world == null
              ? (string.IsNullOrEmpty(fuel) ? null : fuel)
              : fuel.ResolvedCodeOrDropped(
                world,
                $"{Blockentity.Block?.Code} at {Blockentity.Pos} {StateKey}Fuel"
              );
          if (FuelCode == null)
            Units = 0;
        }
      );

  #endregion
}
