using System;
using System.Collections.Generic;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.BlockStructures.Products.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Products.BlockEntities;

/// <summary>
/// Block entity behind <see cref="BlockHearthMetal"/>: a window onto the <see cref="HearthPool"/> of the shaft
/// furnace whose pool cell it stands in. It stores nothing of its own; the bands it draws, its boxes and the metal
/// its verbs cut out are read off the furnace's pool.
/// </summary>
[BlockEntityRegister]
public class BlockEntityHearthMetal
  : BlockEntityFurnacePart,
    IChiselableMolten,
    IMoltenSurface {
  /// <summary>The shaft furnace whose pool this window draws, or null for an orphan: a window with no furnace
  /// around it, or whose furnace is not a shaft.</summary>
  public BlockEntityShaftFurnace? Furnace => Core as BlockEntityShaftFurnace;

  /// <summary>Whether this window draws a furnace's pool.</summary>
  public bool BelongsToFurnace => Furnace != null;

  #region Digging

  /// <summary>Digs one band out of the charge column under this cell, as a pile of the same column would (see
  /// <see cref="BlockEntityChargePile.DigBand"/>). Redraws the furnace's charge and pool windows.</summary>
  /// <param name="at">World position of the drop; set even when nothing is dug.</param>
  /// <param name="taken">Whether units left the column, which they can with a null return.</param>
  /// <returns>The stack, or null when this cell holds no charge, what was taken is worth no item or bit, or the
  /// window has no furnace.</returns>
  public ItemStack? TryDig(out Vec3d at, out bool taken) {
    at = Pos.ToVec3d().Add(0.5, 0.5, 0.5);
    taken = false;
    if (
      Furnace is not { } furnace
      || Api?.World is not { } world
      || furnace.ChargeColumnAt(Pos, out int blockIndex) is not { } column
    )
      return null;

    ItemStack? stack = BlockEntityChargePile.DigBand(
      world,
      furnace,
      column,
      blockIndex,
      out taken
    );
    if (!taken)
      return null;

    furnace.MarkDirty(true);
    furnace.SyncChargeBlocks();
    furnace.SyncPool();
    return stack;
  }

  #endregion

  #region Reading the pool

  // Main-thread reads go live to the pool; OnTesselation and the boxes read only the snapshot below.

  private HearthPool? PoolOrNull => Furnace?.Pool;

  /// <summary>The stripes this window draws now, floor first: the sand bottom, then the pool's layers up to the
  /// top of the block, then the bed over it, in its fuel, while the column of this cell stands on one. Empty for an orphan or an
  /// empty pool.</summary>
  public List<BlockHearthMetal.HearthSlab> LiveSlabs() {
    if (Furnace is not { } furnace || furnace.Pool.IsEmpty)
      return [];
    (PoolLayer Layer, byte Band)? bed = BedOf(furnace);
    return BlockHearthMetal.SlabsOf(
      furnace.Pool.BandRuns(furnace.PoolCells.Count),
      bed?.Layer,
      bed?.Band ?? 0
    );
  }

  /// <summary>The layer the bed under this cell's column draws in, charcoal for charcoal and coke for any other fuel,
  /// in the heat band of the column's bottom segment; null when the column's bottom is no fuel or there is no
  /// column.</summary>
  private (PoolLayer Layer, byte Band)? BedOf(BlockEntityShaftFurnace furnace) {
    Vec3i local = furnace.LocalOf(Pos);
    if (
      furnace.ChargeColumnAt(local.X, local.Z)
        is not { Segments: [var bottom, ..] }
      || !BlockEntityFurnaceCore.IsFuelCode(bottom.Material)
    )
      return null;
    return (
      bottom.Material == CharcoalCode ? PoolLayer.Charcoal : PoolLayer.Coke,
      (byte)HeatGlow.Band(bottom.Temperature)
    );
  }

  private const string CharcoalCode = "game:charcoal";

  /// <summary>Temperature of the hottest liquid layer in degrees C, or null when none is liquid.</summary>
  private float? HottestLiquid {
    get {
      float? hottest = null;
      if (PoolOrNull is not { } pool)
        return null;
      foreach (PoolSegment segment in pool.Segments)
        if (!segment.Set && (hottest == null || segment.Temperature > hottest))
          hottest = segment.Temperature;
      return hottest;
    }
  }

  /// <summary>Block-light value (0-24) of the hottest layer, liquid or set, in <see cref="HeatGlow.Light"/>'s
  /// steps; 0 for an empty pool.</summary>
  public byte GlowLightLevel =>
    SurfaceTemperature is { } hottest
      ? HeatGlow.Light(hottest, _lastGlow)
      : (byte)0;

  /// <inheritdoc/>
  public float? SurfaceTemperature {
    get {
      float? hottest = null;
      if (PoolOrNull is not { } pool)
        return null;
      foreach (PoolSegment segment in pool.Segments)
        if (hottest == null || segment.Temperature > hottest)
          hottest = segment.Temperature;
      return hottest;
    }
  }

  /// <inheritdoc/>
  public bool SurfaceLiquid => HottestLiquid != null;

  #endregion

  #region Render snapshot

  private BlockHearthMetal.HearthSlab[] _slabs = [];
  private byte _lastGlow;

  /// <summary>The glow level the last relight published. Assigned whole on the main thread; the only glow the
  /// lighting thread may read, since <see cref="GlowLightLevel"/> walks live state.</summary>
  public byte LitGlow => _lastGlow;

  /// <summary>The stripes the mesh draws and the boxes follow: an immutable snapshot of the pool as of the last
  /// main-thread report.</summary>
  public IReadOnlyList<BlockHearthMetal.HearthSlab> Slabs => _slabs;

  /// <summary>Height of the drawn column, 0..1; the selection box follows it.</summary>
  public float FillHeight => BlockHearthMetal.HeightOf(_slabs);

  /// <summary>Height of the set layers, 0..1; the collision box follows it.</summary>
  public float SolidHeight => BlockHearthMetal.SolidHeightOf(_slabs);

  /// <summary>Re-reads the pool and republishes what the mesh and the boxes may see; redraws and syncs only when
  /// the stripes or the glow changed. Main thread only.</summary>
  public void OnPoolChanged() {
    BlockHearthMetal.HearthSlab[] before = _slabs;
    byte glowBefore = _lastGlow;
    _slabs = [.. LiveSlabs()];
    _lastGlow = _glow.Held(this, GlowLightLevel, glowBefore, OnPoolChanged);
    if (glowBefore == _lastGlow && before.AsSpan().SequenceEqual(_slabs))
      return;

    if (Api?.Side == EnumAppSide.Server)
      GlowRelight.Apply(Api.World.BlockAccessor, glowBefore, _lastGlow, Pos);
    MarkDirty();
    if (Api?.Side == EnumAppSide.Client)
      Api.World.BlockAccessor.MarkBlockDirty(Pos);
  }

  private readonly GlowHold _glow = new();
  private bool _glowSaved;

  public override void OnBlockRemoved() {
    GlowRelight.Clear(this, _glow, ref _lastGlow, Pos);
    base.OnBlockRemoved();
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    _glow.Save(tree, _lastGlow);
  }

  // Delay, in milliseconds, before the client re-reads its pool once at load.
  private const int LoadSettleMs = 500;

  /// <inheritdoc/>
  protected override void ReadFurnace() => OnPoolChanged();

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (!_glowSaved)
      _lastGlow = GlowLightLevel;
    _glow.Resume(this, OnPoolChanged);
    if (api.Side != EnumAppSide.Client)
      return;
    _slabs = [.. LiveSlabs()];
    RegisterDelayedCallback(_ => OnPoolChanged(), LoadSettleMs);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    byte glowBefore = _lastGlow;
    bool saved = _glow.Load(tree, out byte lit);
    if (saved) {
      _lastGlow = lit;
      _glowSaved = true;
    }
    if (Api?.Side != EnumAppSide.Client)
      return;
    BlockHearthMetal.HearthSlab[] before = _slabs;
    _slabs = [.. LiveSlabs()];
    if (!saved)
      _lastGlow = GlowLightLevel;
    GlowRelight.Follow(this, glowBefore, _lastGlow, Pos);
    if (!before.AsSpan().SequenceEqual(_slabs))
      Api.World.BlockAccessor.MarkBlockDirty(Pos);
  }

  #endregion

  #region Render

  // The texture codes of the game's cube shape.
  private static readonly string[] CubeCodes =
  [
    "north",
    "east",
    "south",
    "west",
    "up",
    "down",
  ];

  /// <summary>Draws the stripes as stacked slabs of the block's cube, each in its layer's texture heated to its
  /// band, cut to its height; a bed hot enough draws as embers. Reads only <see cref="Slabs"/>. Always returns
  /// <c>true</c>.</summary>
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (Api is not ICoreClientAPI capi)
      return true;

    BlockHearthMetal.HearthSlab[] slabs = _slabs;
    foreach (BlockHearthMetal.HearthSlab slab in slabs) {
      float height = slab.ToY - slab.FromY;
      if (height <= 0f)
        continue;

      string key = BlockHearthMetal.TextureKeyOf(slab.Layer);
      HeatShape heat = BlockHearthMetal.HeatOfSlab(slab);
      MeshData? unscaled = ExMeshCache.GetOrCreate(
        capi,
        Block,
        key + "#" + heat.Key,
        () => {
          Shape? shape = ExMeshCache.LoadShape(
            capi,
            ExMeshCache.ShapePathOf(Block)
          );
          if (shape == null)
            return null;
          foreach (string code in CubeCodes)
            shape = ExShapeElements.Retextured(shape, code, key);
          Shape drawn = heat.Heated(shape);
          tesselator.TesselateShape(
            "hearthmetal",
            drawn,
            out MeshData built,
            HeatTextures.For(capi, Block, drawn, tesselator)
          );
          return built;
        }
      );
      if (unscaled == null)
        continue;

      MeshData mesh = unscaled.Clone();
      StripeMesh.Cut(mesh, slab.FromY, slab.ToY);
      mesher.AddMeshData(mesh);
    }
    return true;
  }

  #endregion

  #region HUD

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (Furnace is { } furnace) {
      furnace.AppendMoltenMetalInfo(dsc);
      furnace.AppendMoltenSlagInfo(dsc);
      if (SurfaceLiquid)
        dsc.AppendLine(Lang.Get("iiex:hearthmetal-setfirst"));
    } else
      dsc.AppendLine(Lang.Get("iiex:furnacepart-nofurnace"));
  }

  #endregion

  #region Breaking set metal out (IChiselableMolten)

  // The set layers stand until crowbar or chisel uses cut them out, one use at a time.
  bool IChiselableMolten.HasChiselableContent => HoldsSet;

  bool IChiselableMolten.CanChiselOut => HoldsSet && Furnace!.PoolHardened;

  bool IChiselableMolten.CanBreakOut => HoldsSet;

  string? IChiselableMolten.ChiselBlockedError => "iiex-canaltoohot";

  private bool HoldsSet {
    get {
      if (PoolOrNull is not { } pool)
        return false;
      foreach (PoolSegment segment in pool.Segments)
        if (segment.Set)
          return true;
      return false;
    }
  }

  /// <summary>Takes one break-out use out of the set layers, <see cref="HearthPool.BreakOutUnits"/> from the top
  /// set layer down, and returns the first cut's recovery; the other cuts' recoveries drop at the cell. Null off the
  /// server or with nothing set.</summary>
  ItemStack? IChiselableMolten.ChiselOut() {
    if (Api?.Side != EnumAppSide.Server || Furnace is not { } furnace)
      return null;

    ItemStack? first = null;
    foreach (BlockEntityShaftFurnace.PoolShare share in furnace.SplicePoolUse()) {
      ItemStack? drop = MoltenChisel.BuildRecovery(
        Api.World,
        new AssetLocation(share.MetalCode),
        share.Layer.Temperature,
        share.Layer.Units
      );
      if (drop == null)
        continue;
      if (first == null)
        first = drop;
      else
        Api.World.SpawnItemEntity(drop, Pos.ToVec3d().Add(0.5, 0.5, 0.5));
    }
    return first;
  }

  #endregion
}
