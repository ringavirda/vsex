using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>Shared base for a furnace multiblock's functional parts (doors, hearths, chimney cap).
/// Supplies the anchor link to the owning core and a <see cref="ToggleAnimator"/>.</summary>
public abstract class BlockEntityFurnacePart
  : ExBlockEntity,
    IMultiblockComponent {
  private MultiblockAnchorLink<BlockEntityFurnaceCore>? _anchor;
  private ToggleAnimator? _toggle;

  /// <summary>The furnace core this part belongs to, or null when it is standing on its own.</summary>
  protected BlockEntityFurnaceCore? Core => Anchor.Resolve();

  private MultiblockAnchorLink<BlockEntityFurnaceCore> Anchor =>
    _anchor ??= new MultiblockAnchorLink<BlockEntityFurnaceCore>(
      this,
      AnchorScanHorizontal,
      AnchorScanBelow,
      BlockEntityFurnaceCore.ComponentScanAbove
    );

  /// <inheritdoc/>
  public BlockEntityMultiblockStructure? ResolveOwningAnchor() =>
    Anchor.Resolve();

  /// <summary>Scans for the core again and reads it: the core calls this on the client, after its own load, for
  /// every part standing in its chargeable cells.</summary>
  internal void OnFurnaceLoaded() {
    Anchor.Rescan();
    ReadFurnace();
  }

  /// <summary>Redraws what this part draws from its furnace; nothing by default.</summary>
  protected virtual void ReadFurnace() { }

  /// <summary>Cells to scan out on each horizontal axis for the owning core; a part standing further from its core overrides this.</summary>
  protected virtual int AnchorScanHorizontal =>
    BlockEntityFurnaceCore.ComponentScanHorizontal;

  /// <summary>Cells to scan down for the owning core; a part standing higher over its core overrides this.</summary>
  protected virtual int AnchorScanBelow =>
    BlockEntityFurnaceCore.ComponentScanBelow;

  /// <summary>Whether the furnace this part belongs to is built.</summary>
  protected bool FurnaceComplete => Core?.StructureComplete == true;

  /// <summary>Animation cache key; must be unique per part and per orientation.</summary>
  protected virtual string AnimCacheKey =>
    Block.Code.Path + "-" + (Block.Variant["side"] ?? "north");

  /// <summary>Whether this part builds its animator from the whole block shape; a part that draws its built
  /// stages through a <see cref="ExpandedLib.Blocks.ConstructedAnimator"/> returns false.</summary>
  protected virtual bool BuildsToggleAnimator => true;

  #region Lifecycle

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (!BuildsToggleAnimator)
      return;
    _toggle = new ToggleAnimator(this, BuildAnimator);
    _toggle.Initialize(ApplyPose);
  }

  /// <summary>Loads the block's own shape and initialises the animator on it, keyed by
  /// <see cref="AnimCacheKey"/>.</summary>
  private void BuildAnimator(BEBehaviorAnimatable animatable) {
    var capi = (ICoreClientAPI)Api;
    // Not cached: each animator needs its own shape instance for joint resolution.
    if (
      ExMeshCache.LoadShape(capi, ExMeshCache.ShapePathOf(Block))
      is not { } shape
    )
      return;
    // The blocktype's selectiveElements govern the animated mesh as they do the static one.
    if (Block.Shape?.SelectiveElements is { Length: > 0 } selective)
      shape = ExShapeElements.Pruned(shape, selective);

    animatable.animUtil.InitializeAnimator(
      AnimCacheKey,
      shape,
      capi.Tesselator.GetTextureSource(Block),
      new Vec3f(0, Block.Shape.rotateY, 0)
    );
  }

  /// <summary>Selects the part's pose from its own state; overrides must route through <see cref="Pose"/>.</summary>
  protected virtual void ApplyPose() { }

  /// <summary>Runs <paramref name="pose"/> only when a real animator exists (client, shape resolved).</summary>
  protected void Pose(System.Action<BlockEntityAnimationUtil> pose) =>
    _toggle?.Pose(pose);

  /// <summary>Re-poses after a wrench rotation.</summary>
  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    _toggle?.Rebuild();
  }

  #endregion
}
