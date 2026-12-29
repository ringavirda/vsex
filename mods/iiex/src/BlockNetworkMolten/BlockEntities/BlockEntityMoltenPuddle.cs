using System;
using System.Collections.Generic;
using System.Text;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.BlockNetworkMolten.BlockEntities;

/// <summary>
/// The block entity of <c>iiex:moltenpuddle</c> and <c>iiex:slagheap</c>: cools its one molten cell, burns a player standing in it
/// while it is hot, and gives the metal back as bits once chiselled.
/// </summary>
[BlockEntityRegister]
public class BlockEntityMoltenPuddle
  : ExBlockEntity,
    IChiselableMolten,
    IMoltenPuddle {
  private const int TickMs = 1000;

  private int _drawnLevel;
  private PuddleRenderer? _renderer;
  private int _drawnMask = -1;

  /// <summary>The puddle's molten cell, or null on a block whose definition declares none.</summary>
  public BEBehaviorMoltenCell? Cell => GetBehavior<BEBehaviorMoltenCell>();

  /// <summary>The share of the charge, 0 to 1, that breaking the set puddle gives back; the yield of the floor it landed on.</summary>
  [Persist("yield")]
  public float Yield { get; set; } = IndustryValues.MoltenSpillYield;

  /// <summary>The neighbour mask last read from the world, see <see cref="PuddleShapes"/>; set by <see cref="RefreshMask"/>.</summary>
  public int Mask { get; private set; }

  /// <summary>Reads the neighbour mask from the world.</summary>
  /// <returns>Whether it differs from <see cref="Mask"/>.</returns>
  public bool RefreshMask() {
    if (Api == null)
      return false;
    int mask = PuddleShapes.MaskAt(Api.World.BlockAccessor, Pos);
    if (mask == Mask)
      return false;
    Mask = mask;
    return true;
  }

  /// <summary>Re-reads the mask after a neighbour changed and redraws the shape when it moved.</summary>
  public void OnNeighbourChanged() {
    if (RefreshMask())
      MarkDirty();
  }

  /// <summary>The fill level, 1 to <see cref="PuddleShapes.LevelCount"/>, the shape draws.</summary>
  public int Level =>
    PuddleShapes.LevelOf(
      Cell is { } cell
        ? (float)cell.CellAmount / BlockMoltenPuddle.CellCapacity
        : 0f
    );

  // The block's json shape (puddle-none) only supplies the texture and break particles; the renderer draws the puddle.
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    UpdateRenderer();
    return true;
  }

  public BlockEntityMoltenPuddle() {
    Behaviors.Add(new BEBehaviorFastForward(this, OnServerTick, TickMs));
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    RefreshMask();
    if (!_glowSaved)
      _lastGlow = GlowLightLevel;
    _glow.Resume(this, RecheckGlow);
    if (api is ICoreClientAPI capi && !this.IsOverAir()) {
      _renderer = new PuddleRenderer(Pos, capi);
      capi.Event.RegisterRenderer(_renderer, EnumRenderStage.Opaque);
      UpdateRenderer();
      RegisterGameTickListener(_ => UpdateRenderer(), TickMs);
    }
  }

  /// <summary>Points the renderer at the shape of the current mask and at the cell's metal, fill and temperature.</summary>
  private void UpdateRenderer() {
    if (_renderer == null || Api is not ICoreClientAPI capi)
      return;

    RefreshMask();
    if (_drawnMask != Mask) {
      if (PuddleShapes.Get(capi, Mask) is { } entry)
        _renderer.SetShape(entry);
      _drawnMask = Mask;
    }

    if (Cell is not { CellAmount: > 0 } cell || cell.CellMetalType.Length == 0) {
      _renderer.FillRatio = 0f;
      _renderer.MetalStack = null;
      return;
    }

    _renderer.MetalStack = MoltenHold.StackOf(
      capi.World,
      cell.CellMetalType,
      _renderer.MetalStack
    );
    _renderer.FillRatio =
      (float)cell.CellAmount / BlockMoltenPuddle.CellCapacity;
    _renderer.Temperature = cell.CellTemperature;
  }

  public override void OnBlockRemoved() {
    DisposeRenderer();
    GlowRelight.Clear(this, _glow, ref _lastGlow, Pos);
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    DisposeRenderer();
    base.OnBlockUnloaded();
  }

  private void DisposeRenderer() {
    _renderer?.Dispose();
    _renderer = null;
  }

  private void OnServerTick(float dt) {
    if (Cell is not { } cell)
      return;
    cell.SetExposure(
      PuddleShapes.Get(Api, Mask) is { } entry
        ? PuddleShapes.SurfaceOverVolume(entry, Level)
        : 0f,
      CoolingContact.Sand
    );
    cell.EnsureMetalStack(Api.World);
    cell.UpdateThermal(Api.World);
    UpdateGlow();
    if (Level != _drawnLevel) {
      _drawnLevel = Level;
      MarkDirty();
    }
    if (FastForward.Replaying)
      return;
    Burn(
      Api.World.GetEntitiesAround(
        Pos.ToVec3d().Add(0.5, 0.5, 0.5),
        1.5f,
        1.5f,
        e => e is EntityPlayer
      )
    );
  }

  #region Incandescent block light

  private readonly GlowHold _glow = new();
  private bool _glowSaved;
  private byte _lastGlow;

  /// <summary>Block-light value (0-24) the puddle's metal emits while it is liquid, in
  /// <see cref="HeatGlow.Light"/>'s steps; 0 when empty or set.</summary>
  public byte GlowLightLevel =>
    Cell is { CellAmount: > 0, Solidified: false } cell
      ? HeatGlow.Light(cell.CellTemperature, _lastGlow)
      : (byte)0;

  /// <summary>The glow level the last relight published. Assigned whole on the main thread; the only glow the
  /// lighting thread may read, since <see cref="GlowLightLevel"/> walks live state.</summary>
  public byte LitGlow => _lastGlow;

  private void UpdateGlow() {
    byte old = _lastGlow;
    _lastGlow = _glow.Held(this, GlowLightLevel, old, RecheckGlow);
    if (Api?.Side == EnumAppSide.Server)
      GlowRelight.Apply(Api.World.BlockAccessor, old, _lastGlow, Pos);
  }

  private void RecheckGlow() {
    byte old = _lastGlow;
    UpdateGlow();
    if (_lastGlow != old)
      MarkDirty();
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    byte before = _lastGlow;
    if (_glow.Load(tree, out byte saved)) {
      _lastGlow = saved;
      _glowSaved = true;
    }
    if (Api?.Side == EnumAppSide.Client)
      UpdateRenderer();
    GlowRelight.Follow(this, before, _lastGlow, Pos);
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    _glow.Save(tree, _lastGlow);
  }

  #endregion

  /// <summary>
  /// Burns every living entity of <paramref name="candidates"/> that stands on this puddle's cell while its metal is at
  /// or over <see cref="IndustryConfig.MoltenBurnMinTemperature"/>, by <see cref="MoltenBurn.Apply"/>.
  /// </summary>
  /// <returns>How many entities were burned.</returns>
  internal int Burn(IEnumerable<Entity> candidates) {
    if (Cell is not { CellAmount: > 0 } cell)
      return 0;

    int burned = 0;
    foreach (Entity entity in candidates) {
      if (
        !entity.OnGround
        || (int)Math.Floor(entity.Pos.X) != Pos.X
        || (int)Math.Floor(entity.Pos.Y + 0.01) != Pos.Y
        || (int)Math.Floor(entity.Pos.Z) != Pos.Z
      )
        continue;
      if (MoltenBurn.Apply(entity, cell.CellTemperature, Pos))
        burned++;
    }
    return burned;
  }

  #region Solidified clearing (IChiselableMolten)

  bool IChiselableMolten.HasChiselableContent => Cell?.Solidified == true;

  bool IChiselableMolten.CanChiselOut =>
    Cell is { Solidified: true, IsHardened: true };

  bool IChiselableMolten.CanBreakOut =>
    Cell is { Solidified: true, CellAmount: > 0 };

  string? IChiselableMolten.ChiselBlockedError => "iiex-canaltoohot";

  /// <summary>Clears the set puddle out, removing its block, and returns the bits for the spill yield.</summary>
  ItemStack? IChiselableMolten.ChiselOut() {
    if (Api?.Side != EnumAppSide.Server || Cell is not { } cell)
      return null;

    ItemStack? drop = cell.GetSpillRecoveryDrop(Api.World, Yield);
    cell.ClearContents();
    Api.World.BlockAccessor.SetBlock(0, Pos);
    return drop;
  }

  #endregion

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (Cell is not { CellAmount: > 0 } cell)
      return;

    string metal = MoltenMetal.DisplayName(cell.CellMetalType);
    string temperature = MoltenMetal.FormatTemperature(cell.CellTemperature);
    if (cell.Solidified)
      dsc.AppendLine(
        Lang.Get(
          "iiex:canal-solidified",
          cell.CellAmount,
          cell.MaxUnitCapacity,
          metal,
          temperature
        )
      );
    else
      dsc.AppendLine(
        Lang.Get(
          "iiex:canal-content2",
          cell.CellAmount,
          cell.MaxUnitCapacity,
          metal,
          Lang.Get("iiex:metalstate-liquid"),
          temperature
        )
      );
  }
}
