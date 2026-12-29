using System;
using System.Collections.Generic;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Metals;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Industry.Molten;

/// <summary>
/// The metal one holder keeps: a bottom layer with slag over it, their temperature, and whether they have set. It knows
/// no position or block entity and keeps no world; the owner passes the world, its capacity and its cooling rate.
/// </summary>
/// <param name="heat">How arriving metal moves the temperature.</param>
/// <param name="changed">Called after <see cref="Push"/>, <see cref="RunIn"/>, <see cref="Draw"/> or <see cref="Soak"/>
/// changed what is held. <see cref="Clear"/>, <see cref="Load"/> and <see cref="UpdateThermal"/> leave that to the
/// owner.</param>
/// <remarks>
/// The metal's stack is <see cref="Carrier"/>. An owner that stores that stack hands it in with <see cref="Hold"/> or
/// loads it under <see cref="MoltenHoldKeys.Stack"/>, and calls <see cref="ReadCarrier"/> before a call that depends
/// on <see cref="Temperature"/>.
/// Rates are in deg C per game hour, as <see cref="MoltenCooling.Rate"/> gives them. An owner that stores the values
/// itself rather than through <see cref="Save"/> and <see cref="Load"/> writes them back through the setters, which
/// change that value alone and call nothing.
/// </remarks>
public sealed class MoltenHold(ArrivalHeat heat, Action changed) {
  // Tracks the temperature against the calendar; null when empty, on the client and after a load until EnsureCarrier.
  private ItemStack? _carrier;

  // Metal standing when slag first came; later metal goes under it and is not counted.
  private int _sound;

  /// <summary>The stack a renderer draws <paramref name="metal"/> with.</summary>
  /// <param name="world">Resolves the code to its item.</param>
  /// <param name="metal">Molten-item code, e.g. "game:ingot-iron"; empty draws nothing.</param>
  /// <param name="last">The stack drawn before, if any.</param>
  /// <returns><paramref name="last"/> itself while it is of <paramref name="metal"/>, else a new stack of one; null
  /// when <paramref name="metal"/> is empty or names no item.</returns>
  public static ItemStack? StackOf(
    IWorldAccessor world,
    string metal,
    ItemStack? last = null
  ) {
    if (last?.Collectible.Code.ToString() == metal)
      return last;
    if (metal.Length == 0)
      return null;
    Item? item = world.GetItem(new AssetLocation(metal));
    return item == null ? null : new ItemStack(item);
  }

  #region State
  /// <summary>The stack of <see cref="Metal"/> whose temperature attributes keep the heat; the same instance until the
  /// metal changes. Null when empty, when a mapping found no such item, and after a load of a code until
  /// <see cref="EnsureCarrier"/>.</summary>
  public ItemStack? Carrier => _carrier;

  /// <summary>Molten-item code of the bottom layer, e.g. "game:ingot-iron"; empty when empty.</summary>
  public string Metal { get; set; } = "";

  /// <summary>Units of <see cref="Metal"/>.</summary>
  public int Units { get; set; }

  /// <summary>Units of slag floating over the metal; 0 when none, and for slag alone, whose units are
  /// <see cref="Units"/>.</summary>
  public int Slag { get; private set; }

  /// <summary>Temperature in deg C as of the last call that moved it.</summary>
  public float Temperature { get; set; }

  /// <summary>Whether the metal has set; a set hold takes and gives none until <see cref="Clear"/>.</summary>
  public bool IsSet { get; set; }

  /// <summary>What is held, as a value.</summary>
  public MoltenBath Bath => new(Metal, Units, Slag, Temperature);

  /// <summary>The code of the top layer: slag's when any floats on the metal, else <see cref="Metal"/>.</summary>
  public string SurfaceMetal => Bath.Top;

  /// <summary>Units of metal that stood when slag first came: <see cref="Units"/> while no slag stands over
  /// it, 0 for slag alone or metal that went in under slag.</summary>
  public int SoundUnits =>
    Metal == MoltenMetal.SlagCode ? 0
    : Slag > 0 ? Math.Min(_sound, Units)
    : Units;
  #endregion

  #region Metal in and out
  /// <summary>Adds units of the one material held; refuses any other, and everything while slag stands over
  /// metal.</summary>
  /// <param name="world">The world that resolves the item.</param>
  /// <param name="amount">Units offered.</param>
  /// <param name="metal">Molten-item code arriving.</param>
  /// <param name="temperature">Temperature in deg C of the arriving units.</param>
  /// <param name="capacity">The owner's capacity in units.</param>
  /// <param name="rate">Cooling rate stamped on the metal.</param>
  /// <returns>Units accepted; 0 when set, refused, full or unresolved.</returns>
  public int Push(
    IWorldAccessor world,
    int amount,
    string metal,
    float temperature,
    int capacity,
    float rate
  ) =>
    Slag > 0 || (Units > 0 && Metal != metal)
      ? 0
      : RunIn(world, amount, metal, temperature, capacity, rate);

  /// <summary>Adds units beside what is held by <see cref="MoltenBath.Add"/>: slag lies over one metal, metal goes
  /// under slag, a second metal is refused.</summary>
  /// <param name="world">The world that resolves the item.</param>
  /// <param name="amount">Units offered.</param>
  /// <param name="metal">Molten-item code arriving.</param>
  /// <param name="temperature">Temperature in deg C of the arriving units.</param>
  /// <param name="capacity">The owner's capacity in units, for both layers together.</param>
  /// <param name="rate">Cooling rate stamped on the metal.</param>
  /// <returns>Units accepted; 0 when set, refused, full or unresolved.</returns>
  public int RunIn(
    IWorldAccessor world,
    int amount,
    string metal,
    float temperature,
    int capacity,
    float rate
  ) => Take(world, amount, metal, temperature, capacity, rate, null);

  private int Take(
    IWorldAccessor world,
    int amount,
    string metal,
    float temperature,
    int capacity,
    float rate,
    ItemStack? arriving
  ) {
    if (IsSet || metal.Length == 0)
      return 0;
    MoltenBath before = Bath;
    MoltenBath after = before.Add(
      metal,
      amount,
      temperature,
      capacity,
      out int accepted
    );
    if (accepted <= 0)
      return 0;
    if (_carrier == null || Metal != after.Metal) {
      ItemStack? carrier = after.Metal == metal ? arriving : null;
      if (carrier == null) {
        Item? item = world.GetItem(new AssetLocation(after.Metal));
        if (item == null)
          return 0;
        carrier = new ItemStack(item, 1);
      }
      _carrier = carrier;
    }
    if (Slag == 0 && after.Slag > 0)
      _sound = Metal == MoltenMetal.SlagCode ? 0 : Units;
    Apply(
      TakesArriving(before, metal)
        ? after with {
          Temperature = temperature,
        }
        : after
    );
    Stamp(world, rate);
    changed();
    return accepted;
  }

  private bool TakesArriving(MoltenBath before, string metal) =>
    heat == ArrivalHeat.Incoming && metal == before.Metal;

  /// <summary><see cref="RunIn(IWorldAccessor, int, string, float, int, float)"/> for metal arriving as a stack: where
  /// it brings the bottom layer and none is carried, the carrier is a one-item copy of it with its attributes. Units
  /// standing with no metal, as a mapping that lost the item leaves them, become the arriving metal.</summary>
  /// <param name="world">The world that resolves the stack.</param>
  /// <param name="amount">Units offered.</param>
  /// <param name="arriving">Stack of the arriving metal; not changed.</param>
  /// <param name="temperature">Temperature in deg C of the arriving units.</param>
  /// <param name="capacity">The owner's capacity in units, for both layers together.</param>
  /// <param name="rate">Cooling rate stamped on the metal.</param>
  /// <returns>Units accepted; 0 when set, refused or full.</returns>
  public int RunIn(
    IWorldAccessor world,
    int amount,
    ItemStack arriving,
    float temperature,
    int capacity,
    float rate
  ) {
    ItemStack carrier = arriving.Clone();
    carrier.ResolveBlockOrItem(world);
    carrier.StackSize = 1;
    string metal = carrier.Collectible.Code.ToString();
    if (Units > 0 && Metal.Length == 0)
      Metal = metal;
    return Take(world, amount, metal, temperature, capacity, rate, carrier);
  }

  /// <summary>Takes units of the metal, never slag over it; once the metal is gone the slag is what the next call
  /// draws.</summary>
  /// <param name="amount">Units wanted.</param>
  /// <returns>Units drawn; 0 when set or empty.</returns>
  public int Draw(int amount) {
    if (IsSet || Units <= 0)
      return 0;

    MoltenBath after = Bath.Draw(amount, out _, out int actual);
    if (after.IsEmpty)
      Clear();
    else {
      if (after.Metal != Metal) {
        _carrier = null;
        _sound = 0;
      }
      Apply(after);
    }

    changed();
    return actual;
  }

  /// <summary>Takes a stack and its units as the whole content, keeping the instance: <see cref="Metal"/> is the stack's
  /// code, empty for null, and the hold is not set. <see cref="Temperature"/> is left to <see cref="ReadCarrier"/>.
  /// Calls nothing.</summary>
  /// <param name="content">The metal's stack; null leaves the units with no metal.</param>
  /// <param name="units">Units of the metal.</param>
  /// <param name="slag">Units of slag over it.</param>
  public void Hold(ItemStack? content, int units, int slag = 0) {
    _carrier = content;
    Metal = content?.Collectible?.Code.ToString() ?? "";
    Units = units;
    Slag = slag;
    _sound = slag > 0 ? units : 0;
    IsSet = false;
  }

  /// <summary>Empties the hold and lifts <see cref="IsSet"/>.</summary>
  public void Clear() {
    Apply(MoltenBath.Empty);
    _sound = 0;
    _carrier = null;
    IsSet = false;
  }

  private void Apply(MoltenBath bath) {
    Metal = bath.Metal;
    Units = bath.Units;
    Slag = bath.Slag;
    Temperature = bath.Temperature;
  }
  #endregion

  #region Heat
  /// <summary>Reads <see cref="Temperature"/> from <see cref="Carrier"/> as it has cooled; does nothing without a
  /// carried metal.</summary>
  /// <param name="world">World whose calendar the temperature is read against.</param>
  public void ReadCarrier(IWorldAccessor world) {
    if (Units > 0 && _carrier?.Collectible != null)
      Temperature = MoltenMetal.GetTemperature(world, _carrier);
  }

  /// <summary>Raises the temperature to <paramref name="temperature"/> without adding units.</summary>
  /// <param name="world">World whose calendar the temperature is kept against.</param>
  /// <param name="temperature">Temperature in deg C of the metal passing.</param>
  /// <param name="rate">Cooling rate stamped on the metal.</param>
  /// <returns>True when raised; false when empty, before <see cref="EnsureCarrier"/> after a load, or when
  /// <paramref name="temperature"/> is not over the held one by more than 1 deg C.</returns>
  public bool Soak(IWorldAccessor world, float temperature, float rate) {
    if (Units <= 0 || _carrier == null || temperature <= Temperature + 1f)
      return false;

    Temperature = temperature;
    Stamp(world, rate);
    changed();
    return true;
  }

  /// <summary>Starts keeping the temperature against the calendar where a load or a draw down to the slag left it
  /// still; does nothing when empty or already kept. Server-side, before <see cref="UpdateThermal"/>.</summary>
  /// <param name="world">The world that resolves the item.</param>
  /// <param name="rate">Cooling rate stamped on the metal.</param>
  public void EnsureCarrier(IWorldAccessor world, float rate) {
    if (_carrier != null || Metal.Length == 0 || Units <= 0)
      return;

    Item? item = world.GetItem(new AssetLocation(Metal));
    if (item == null)
      return;
    _carrier = new ItemStack(item, 1);
    Stamp(world, rate);
  }

  /// <summary>Reads the cooled temperature, stamps a changed rate on the standing metal, and sets the metal once it is
  /// under its melting point. Does nothing before <see cref="EnsureCarrier"/> after a load.</summary>
  /// <param name="world">World whose calendar the temperature is read against.</param>
  /// <param name="rate">The owner's cooling rate now.</param>
  /// <param name="setsWhenCold">False for a holder whose metal never sets.</param>
  public MoltenThermalChange UpdateThermal(
    IWorldAccessor world,
    float rate,
    bool setsWhenCold
  ) {
    if (Units <= 0 || _carrier == null)
      return MoltenThermalChange.None;

    float temp = MoltenMetal.GetTemperature(world, _carrier);
    MoltenMetal.SyncCooldownSpeed(world, _carrier, rate);
    float meltPoint = MoltenMetal.MeltingPointOf(world, _carrier);

    var change = MoltenThermalChange.None;
    if (Math.Abs(Temperature - temp) >= 1f) {
      Temperature = temp;
      change = MoltenThermalChange.Temperature;
    }
    if (setsWhenCold && !IsSet && temp < meltPoint) {
      IsSet = true;
      change = MoltenThermalChange.Set;
    }
    return change;
  }

  private void Stamp(IWorldAccessor world, float rate) {
    if (_carrier == null)
      return;
    MoltenMetal.SetTemperature(world, _carrier, Temperature);
    MoltenMetal.SetCooldownSpeed(_carrier, rate);
  }
  #endregion

  #region Recovery
  /// <summary>The bits of the metal and the lumps of the slag over it for a share of what is held, at its
  /// temperature. A layer under a <see cref="MetalRegistry.SetRecoveryCount"/> rule is counted whole.</summary>
  /// <param name="world">The world that resolves the items.</param>
  /// <param name="share">Fraction recovered, 0 to 1.</param>
  /// <returns>One stack for each layer that gives any, metal first; empty when the hold is.</returns>
  public IReadOnlyList<ItemStack> RecoveryDrops(
    IWorldAccessor world,
    float share = 1f
  ) {
    var drops = new List<ItemStack>();
    if (Units <= 0 || Metal.Length == 0)
      return drops;
    void Add(string code, int units) {
      if (
        MoltenChisel.BuildRecovery(
          world,
          new AssetLocation(code),
          Temperature,
          units
        ) is { } stack
      )
        drops.Add(stack);
    }
    Add(
      Metal,
      MetalRegistry.RecoveryCountOf(new AssetLocation(Metal)) == null
        ? (int)(Units * share)
        : Units
    );
    if (Slag > 0)
      Add(MoltenMetal.SlagCode, (int)(Slag * share));
    return drops;
  }
  #endregion

  #region Serialization
  /// <summary>Writes what is held under <paramref name="keys"/>, removing the slag and sound keys while no slag
  /// stands.</summary>
  /// <param name="tree">The owner's tree; other keys in it are left alone.</param>
  /// <param name="keys">The owner's names.</param>
  public void Save(ITreeAttribute tree, MoltenHoldKeys keys) {
    tree.SetInt(keys.Amount, Units);
    if (keys.Stack != null)
      tree.SetItemstack(keys.Stack, _carrier);
    else {
      tree.SetString(keys.Type, Metal);
      tree.SetFloat(keys.Temp, Temperature);
    }
    if (keys.Solid != null)
      tree.SetBool(keys.Solid, IsSet);
    SaveOverMetal(tree, keys.Slag, Slag);
    SaveOverMetal(tree, keys.Sound, _sound);
  }

  private void SaveOverMetal(ITreeAttribute tree, string? key, int units) {
    if (key == null)
      return;
    if (Slag > 0)
      tree.SetInt(key, units);
    else
      tree.RemoveAttribute(key);
  }

  /// <summary>Reads what <see cref="Save"/> wrote; a missing key reads as none. Under a code, a tree with no units loads
  /// empty and not set, whatever else it says; call <see cref="EnsureCarrier"/> on the server before the next heat
  /// call. Under <see cref="MoltenHoldKeys.Stack"/> the stack and the counts are taken as written.</summary>
  /// <param name="tree">The owner's tree.</param>
  /// <param name="keys">The owner's names.</param>
  /// <param name="world">The world that resolves the stack; needed under <see cref="MoltenHoldKeys.Stack"/>
  /// only.</param>
  public void Load(
    ITreeAttribute tree,
    MoltenHoldKeys keys,
    IWorldAccessor? world = null
  ) {
    if (keys.Stack != null) {
      Hold(
        MetalRegistry.Upgraded(
          world!,
          tree.GetResolvedStack(keys.Stack, world!)
        ),
        tree.GetInt(keys.Amount),
        keys.Slag == null ? 0 : tree.GetInt(keys.Slag)
      );
      return;
    }
    Units = tree.GetInt(keys.Amount);
    Metal = tree.GetString(keys.Type, "");
    Temperature = tree.GetFloat(keys.Temp);
    IsSet = keys.Solid != null && tree.GetBool(keys.Solid);
    Slag = keys.Slag == null ? 0 : tree.GetInt(keys.Slag);
    _sound = keys.Sound == null ? 0 : tree.GetInt(keys.Sound);
    if (Units <= 0) {
      IsSet = false;
      Metal = "";
      Slag = 0;
      _sound = 0;
    }
  }

  /// <summary>Records the carried stack's item id for a schematic.</summary>
  /// <param name="world">The world the hold stands in.</param>
  /// <param name="blockIdMapping">Block ids to add to.</param>
  /// <param name="itemIdMapping">Item ids to add to.</param>
  public void StoreMapping(
    IWorldAccessor world,
    Dictionary<int, AssetLocation> blockIdMapping,
    Dictionary<int, AssetLocation> itemIdMapping
  ) =>
    _carrier?.Collectible?.OnStoreCollectibleMappings(
      world,
      new DummySlot(_carrier),
      blockIdMapping,
      itemIdMapping
    );

  /// <summary>Maps the carried stack to the destination world's item ids after a schematic paste. A stack that world
  /// lacks is dropped; the units stay.</summary>
  /// <param name="worldForResolve">The destination world.</param>
  /// <param name="oldBlockIdMapping">Block ids as the schematic stored them.</param>
  /// <param name="oldItemIdMapping">Item ids as the schematic stored them.</param>
  public void LoadMapping(
    IWorldAccessor worldForResolve,
    Dictionary<int, AssetLocation> oldBlockIdMapping,
    Dictionary<int, AssetLocation> oldItemIdMapping
  ) {
    if (_carrier == null)
      return;
    bool found = _carrier.FixMapping(
      oldBlockIdMapping,
      oldItemIdMapping,
      worldForResolve
    );
    if (found)
      _carrier.Collectible?.OnLoadCollectibleMappings(
        worldForResolve,
        new DummySlot(_carrier),
        oldBlockIdMapping,
        oldItemIdMapping,
        true
      );
    Hold(found ? _carrier : null, Units, Slag);
  }
  #endregion
}
