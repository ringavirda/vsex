using System.Collections.Generic;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Molten;

/// <summary>
/// One molten-metal cell as a composable block-entity behaviour, holding a single cell's metal (amount,
/// type, temperature) and the per-cell operations the molten system drives. A hosted cell is not
/// registered in the shared molten network graph.
/// </summary>
[BlockEntityBehaviorRegister]
public class BEBehaviorMoltenCell(BlockEntity blockentity)
  : BlockEntityBehavior(blockentity),
    IMoltenCell,
    IMoltenHeld,
    IFillerHostedBehavior {
  /// <summary>Fallback capacity (units) when the declaration sets no <c>capacity</c>.</summary>
  public const int DefaultCapacity = 100;

  /// <summary>The tree-key prefix a cell uses when it declares no <c>key</c>; changing it makes
  /// <see cref="FromTreeAttributes"/> read zeros over existing contents.</summary>
  public const string DefaultKeyPrefix = "mc_";

  #region Config
  private int _capacity = DefaultCapacity;
  private bool _isFlowSource;
  private bool _drainFitting;
  private bool _solidifiesWhenCold = true;
  private float _cooldownSpeed = IndustryValues.MoltenCooldownDefault;
  private float _exposure;
  private CoolingContact _contact = CoolingContact.Lined;

  // Distinct prefixes let one block entity host two cells without their tree writes colliding.
  private string _keyPrefix = DefaultKeyPrefix;

  // Runtime override that wins over the declared capacity while set; tree key `patcap` is a save contract.
  private int? _runtimeCapacity;

  /// <summary>The principal (controller) block this cell belongs to, or null when hosted standalone.</summary>
  public BlockPos? Principal { get; private set; }

  // drainFitting: a levelling edge into this cell moves the whole difference, not half (a mold).
  private void ApplyConfig(JsonObject? props) {
    if (props == null)
      return;
    _capacity = props["capacity"].AsInt(_capacity);
    _isFlowSource = props["flowSource"].AsBool(_isFlowSource);
    _drainFitting = props["drainFitting"].AsBool(_drainFitting);
    _solidifiesWhenCold = props["solidifies"].AsBool(_solidifiesWhenCold);
    _cooldownSpeed = props["cooldownSpeed"].AsFloat(_cooldownSpeed);
    _exposure = props["exposure"].AsFloat(_exposure);
    _contact = props["contact"].AsString("lined") switch {
      "sand" => CoolingContact.Sand,
      _ => CoolingContact.Lined,
    };
    _keyPrefix = props["key"].AsString(_keyPrefix);
  }

  /// <inheritdoc/>
  public void ConfigureFromFiller(
    BlockPos? principal,
    BlockFacing? connectorFace,
    JsonObject? properties
  ) {
    Principal = principal;
    ApplyConfig(properties);
  }

  public override void Initialize(ICoreAPI api, JsonObject properties) {
    base.Initialize(api, properties);
    // ConfigureFromFiller runs first for hosted cells; direct declarations are configured here.
    ApplyConfig(properties);
  }
  #endregion

  #region State (IMoltenCell)
  private readonly MoltenHold _hold = new(
    ArrivalHeat.Mean,
    () => blockentity.MarkDirty()
  );

  /// <inheritdoc/>
  public IReadOnlyList<MoltenHold> MoltenHolds => [_hold];

  /// <inheritdoc/>
  public int CellAmount => _hold.Units;

  /// <inheritdoc/>
  public string CellMetalType => _hold.Metal;

  /// <summary>Units of slag floating over the metal; 0 when none, and for a cell of slag alone, whose
  /// units are <see cref="CellAmount"/>.</summary>
  public int SlagAmount => _hold.Slag;

  /// <summary>Units of metal that stood when slag first came: <see cref="CellAmount"/> while no slag
  /// stands over it, 0 for slag alone or metal that went in under slag.</summary>
  public int SoundAmount => _hold.SoundUnits;

  /// <summary>Units held in all, metal and slag.</summary>
  public int HeldAmount => CellAmount + SlagAmount;

  /// <summary>The code of the top layer: slag's when any floats on the metal, else
  /// <see cref="CellMetalType"/>; empty when empty.</summary>
  public string SurfaceMetal => _hold.SurfaceMetal;

  /// <inheritdoc/>
  public float CellTemperature => _hold.Temperature;

  /// <inheritdoc/>
  public int MaxUnitCapacity => _runtimeCapacity ?? _capacity;

  /// <summary>Overrides this cell's capacity (units) until <see cref="ClearCapacity"/>; a non-positive
  /// value clears the override.</summary>
  public void SetCapacity(int capacity) {
    _runtimeCapacity = capacity > 0 ? capacity : null;
    Blockentity.MarkDirty();
  }

  /// <summary>The rate ( deg C per game hour) this cell stamps on its metal: from its exposure when one is set, else
  /// the declared <c>cooldownSpeed</c>.</summary>
  public float CooldownSpeed =>
    _exposure > 0f ? MoltenCooling.Rate(_exposure, _contact) : _cooldownSpeed;

  /// <summary>Sets the surface over volume of the metal this cell holds, replacing the declared <c>exposure</c>,
  /// and how it contacts its surroundings. The rate follows on the next thermal update.</summary>
  /// <param name="surfaceOverVolume">Surface over volume in 1 per voxel; at most 0 falls back to the declared
  /// <c>cooldownSpeed</c>.</param>
  /// <param name="contact">What the metal lies against.</param>
  public void SetExposure(float surfaceOverVolume, CoolingContact contact) {
    _exposure = surfaceOverVolume;
    _contact = contact;
  }

  /// <summary>Drops the runtime capacity override, reverting to the declared/config capacity.</summary>
  public void ClearCapacity() {
    if (_runtimeCapacity == null)
      return;
    _runtimeCapacity = null;
    Blockentity.MarkDirty();
  }

  /// <summary>Hosted cells are never clay-sealed (the seal is a canal-only interaction).</summary>
  public bool Sealed => false;

  /// <inheritdoc/>
  public bool Solidified => _hold.IsSet;

  /// <inheritdoc/>
  public bool IsFlowSource => _isFlowSource;

  /// <inheritdoc/>
  public bool AcceptsSubMinimumFlow => _drainFitting;

  /// <summary>Whether this cell holds no metal at all (neither liquid nor solidified).</summary>
  public bool IsCellEmpty => CellAmount <= 0;

  /// <summary>Whether this cell currently holds liquid (not solidified) metal.</summary>
  public bool HasMoltenMetal => !Solidified && CellAmount > 0;

  /// <summary>Block-light value (0-24) this cell emits from its hot metal; 0 when empty.</summary>
  public byte GlowLightLevel =>
    CellAmount > 0 ? MoltenMetal.GlowLevel(CellTemperature) : (byte)0;

  /// <summary>Thermal state (liquid / cooling / hardened) classified against the metal's melting point
  /// and its registered thresholds; empty cells read liquid.</summary>
  public MoltenState CellState {
    get {
      IWorldAccessor? world = Blockentity.Api?.World;
      if (world == null || CellAmount <= 0 || CellMetalType.Length == 0)
        return MoltenState.Liquid;
      Item? item = world.GetItem(new AssetLocation(CellMetalType));
      if (item == null)
        return MoltenState.Liquid;
      float meltPoint = MoltenMetal.MeltingPointOf(world, new ItemStack(item));
      return MoltenMetal.Classify(CellTemperature, meltPoint, item.Code);
    }
  }

  /// <summary>Whether this cell's metal has cooled past the hardened threshold (chiselable / collectable).</summary>
  public bool IsHardened => CellState == MoltenState.Hardened;
  #endregion

  #region Per-cell metal API
  /// <summary>Pushes up to <paramref name="amount"/> units of <paramref name="metal"/> into this cell,
  /// temperature-averaging with any same-type metal already present.</summary>
  public int PushMetal(int amount, ItemStack metal, IWorldAccessor world) =>
    PushMetalRaw(
      amount,
      metal.Collectible.Code.ToString(),
      MoltenMetal.GetTemperature(world, metal),
      world
    );

  /// <inheritdoc/>
  public int PushMetalRaw(
    int amount,
    string metalType,
    float temperature,
    IWorldAccessor world
  ) =>
    _hold.Push(
      world,
      amount,
      metalType,
      temperature,
      MaxUnitCapacity,
      CooldownSpeed
    );

  /// <summary>Runs up to <paramref name="amount"/> units of <paramref name="metalType"/> in beside
  /// what the cell holds through <see cref="MoltenBath.Add"/>: slag lies over one metal, metal goes
  /// under slag, a second metal is refused. <see cref="PushMetalRaw"/> takes one material only.</summary>
  /// <param name="amount">Units offered.</param>
  /// <param name="metalType">Molten-item code arriving.</param>
  /// <param name="temperature">Temperature ( deg C) of the arriving units.</param>
  /// <param name="world">The world that resolves the item.</param>
  /// <returns>Units accepted; 0 when solidified, refused or unresolved.</returns>
  public int RunIn(
    int amount,
    string metalType,
    float temperature,
    IWorldAccessor world
  ) =>
    _hold.RunIn(
      world,
      amount,
      metalType,
      temperature,
      MaxUnitCapacity,
      CooldownSpeed
    );

  /// <inheritdoc/>
  public int DrainMetal(int amount) => _hold.Draw(amount);

  /// <summary>Raises this cell's temperature toward <paramref name="incomingTemp"/> without adding
  /// volume; returns true if raised.</summary>
  public bool SoakHeat(IWorldAccessor world, float incomingTemp) =>
    _hold.Soak(world, incomingTemp, CooldownSpeed);

  /// <inheritdoc/>
  public void EnsureMetalStack(IWorldAccessor world) =>
    _hold.EnsureCarrier(world, CooldownSpeed);

  /// <inheritdoc/>
  public void UpdateThermal(IWorldAccessor world) {
    if (
      _hold.UpdateThermal(world, CooldownSpeed, _solidifiesWhenCold)
      != MoltenThermalChange.None
    )
      Blockentity.MarkDirty();
  }
  #endregion

  #region Solidified recovery
  /// <summary>Whether breaking this cell would let still-liquid metal spill out.</summary>
  public bool WouldSpillOnRemoval() => !Solidified && CellAmount > 0;

  /// <summary>Returns the solid metal-bit recovery for this cell's contents, or null under one bit.</summary>
  public ItemStack? GetRecoveryDrop(IWorldAccessor world) {
    if (CellAmount <= 0 || CellMetalType.Length == 0)
      return null;
    return MoltenChisel.BuildRecovery(
      world,
      new AssetLocation(CellMetalType),
      CellTemperature,
      CellAmount
    );
  }

  /// <summary>Returns the recovery drops for everything the cell holds: the metal's bits and, when
  /// slag floats on it, the slag's lumps; empty when the cell is empty.</summary>
  public IReadOnlyList<ItemStack> GetRecoveryDrops(IWorldAccessor world) =>
    _hold.RecoveryDrops(world);

  /// <summary>Returns the recovery drops for <paramref name="share"/> of everything the cell holds,
  /// metal and slag each dropping only when its share is at least one bit.</summary>
  /// <param name="world">The world that resolves the items.</param>
  /// <param name="share">Fraction of the contents recovered, 0 to 1.</param>
  public IReadOnlyList<ItemStack> GetSpillRecoveryDrops(
    IWorldAccessor world,
    float share
  ) => _hold.RecoveryDrops(world, share);

  /// <summary>Returns the metal-bit recovery for <paramref name="share"/> of this cell's contents, or null
  /// when the cell is empty or the share is under one bit.</summary>
  /// <remarks>A metal with a <see cref="ExpandedLib.Industry.Metals.MetalRegistry.SetRecoveryCount"/> rule is counted
  /// by all the cell holds.</remarks>
  /// <param name="world">The world that resolves the bit item.</param>
  /// <param name="share">Fraction of the contents recovered, 0 to 1.</param>
  public ItemStack? GetSpillRecoveryDrop(IWorldAccessor world, float share) {
    if (CellAmount <= 0 || CellMetalType.Length == 0)
      return null;
    var code = new AssetLocation(CellMetalType);
    return MoltenChisel.BuildRecovery(
      world,
      code,
      CellTemperature,
      MetalRegistry.RecoveryCountOf(code) == null
        ? (int)(CellAmount * share)
        : CellAmount
    );
  }

  /// <summary>Empties this cell and clears its solidified latch; a no-op off the server.</summary>
  public void ClearContents() {
    if (Blockentity.Api?.Side != EnumAppSide.Server)
      return;
    _hold.Clear();
    Blockentity.MarkDirty(true);
  }
  #endregion

  #region Serialization (behaviour keys are prefixed to share the BE tree)

  /// <summary>This cell's tree-key prefix: <see cref="DefaultKeyPrefix"/> unless the declaration sets
  /// <c>key</c>.</summary>
  public string Key => _keyPrefix;

  private MoltenHoldKeys Keys =>
    new(
      _keyPrefix + "amount",
      _keyPrefix + "type",
      _keyPrefix + "temp",
      _keyPrefix + "solid",
      _keyPrefix + "slag",
      _keyPrefix + "sound"
    );

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    _hold.Save(tree, Keys);
    if (_runtimeCapacity is { } cap)
      tree.SetInt(_keyPrefix + "patcap", cap);
    else
      tree.RemoveAttribute(_keyPrefix + "patcap");
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    _hold.Load(tree, Keys);
    _runtimeCapacity = tree.HasAttribute(_keyPrefix + "patcap")
      ? tree.GetInt(_keyPrefix + "patcap")
      : null;
  }
  #endregion
}
