using System.Collections.Generic;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.Structures;

/// <summary>
/// Shared base for a mega-block that occupies one grid cell but renders across a multi-cell footprint
/// reserved with invisible <see cref="BlockStructureFiller"/> cells.
/// </summary>
[BlockRegister("ExFilledMegastructure", PrefixModId = false)]
public class BlockFilledMegastructure
  : Block,
    ICustomSelectionBoxRender,
    IFillerHost,
    IMegablockFootprint {
  /// <summary>The filler cells of the block's layout, or its <c>fillerOffsets</c> attribute; null if
  /// none.</summary>
  public virtual JsonObject? FillerOffsets => BlockLayouts.FillerOffsets(this);

  /// <summary>Rotation applied to the north-orientation footprint offsets to reach the placed orientation.</summary>
  /// <remarks>Unless overridden, the <c>side</c> or <c>orientation</c> variant's angle plus the
  /// <c>structureTurn</c> attribute, as <see cref="IFillerHost.StructureAngle"/> reads them.</remarks>
  public virtual int StructureAngle => IFillerHost.AngleOf(this);

  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    JsonMultiblockLayout.Resolve(this, api.Logger);
    if (api is ICoreClientAPI capi)
      CollectibleBehaviorMegablockPreview.Attach(this, capi);
  }

  public override Cuboidf[] GetCollisionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) =>
    ControlBoxes.Collision(this, blockAccessor, pos)
    ?? base.GetCollisionBoxes(blockAccessor, pos);

  public override Cuboidf[] GetParticleCollisionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) =>
    ControlBoxes.ParticleCollision(this, blockAccessor, pos)
    ?? base.GetParticleCollisionBoxes(blockAccessor, pos);

  public override Cuboidf[] GetSelectionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) =>
    ControlBoxes.Selection(this, blockAccessor, pos)
    ?? base.GetSelectionBoxes(blockAccessor, pos);

  /// <summary>Answers <see cref="ICustomSelectionBoxRender"/> only when the block has a <c>controls</c>
  /// table, so a block without one is outlined as vanilla outlines it.</summary>
  public override T GetInterface<T>(IWorldAccessor world, BlockPos pos) =>
    typeof(T) == typeof(ICustomSelectionBoxRender)
    && BlockControls.Of(this).Count == 0
      ? null!
      : base.GetInterface<T>(world, pos);

  /// <summary>Outlines the hit control whole through <see cref="ControlOutline"/>.</summary>
  public void RenderSelectionBoxes(
    BlockSelection blockSel,
    RenderBoxDelegate renderBoxHandler
  ) => ControlOutline.Render(this, api, blockSel, renderBoxHandler);

  /// <summary>Answers a click on the principal's own cell: through <see cref="IClickPipelineHost.Clicks"/>
  /// for a block that is one, else as any block does. A host also swallows a Ctrl click with an art-pigment item
  /// held that the pipeline passed, so the cell gets no decor. A click with a held block that nothing takes is kept
  /// from a face the layout's <c>attachFaces</c> of the cell leave out.</summary>
  /// <returns>True when the click was taken, refused or swallowed; false leaves it to the held item.</returns>
  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    (
      this is IClickPipelineHost host
        ? host.Clicks.Run(world, byPlayer, blockSel, null)
          || BlockStructureFiller.HoldsArtPigment(byPlayer)
        : base.OnBlockInteractStart(world, byPlayer, blockSel)
    ) || KeepsOff(world, byPlayer, blockSel);

  private bool KeepsOff(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack
      is { Block: { } held, Collectible: not BlockLiquidContainerBase }
    && OwnFaces is { } letters
    && !letters.Contains(blockSel.Face.Code[0])
    && !(
      this is IFillerInteractionTarget attacher
      && attacher.AttachesHeldBlock(
        world,
        held,
        blockSel.Position,
        blockSel.Position,
        blockSel.Face
      )
    )
    && BlockStructureFiller.Swallows(this, world, byPlayer, held, blockSel);

  // The letters the layout lists for the principal's own cell, turned with the block; null for none.
  private string? OwnFaces =>
    BlockLayouts.PrincipalAttachFaces(this) is { } north
      ? ExOrientation.RotateFaceLetters(north, StructureAngle)
      : null;

  /// <summary>Whether a block that needs a support stands on a face of the principal's own cell.</summary>
  /// <returns>With <c>attachFaces</c> on the cell in the layout, whether they list the face and the cell's collision
  /// boxes cover it whole; without, as any block answers.</returns>
  public override bool CanAttachBlockAt(
    IBlockAccessor blockAccessor,
    Block block,
    BlockPos pos,
    BlockFacing blockFace,
    Cuboidi? attachmentArea = null
  ) =>
    OwnFaces is { } letters
      ? letters.Contains(blockFace.Code[0])
        && FillerFaces.Covers(GetCollisionBoxes(blockAccessor, pos), blockFace)
      : base.CanAttachBlockAt(
        blockAccessor,
        block,
        pos,
        blockFace,
        attachmentArea
      );

  #region Press

  /// <summary>Holds a press spent through <see cref="ControlPress"/>; any other step is the behaviours'.</summary>
  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    ControlPress.Holds(byPlayer, blockSel.Position)
    || base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel);

  /// <summary>Ends the player's press, then runs the behaviours' stop.</summary>
  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    ControlPress.End(byPlayer);
    base.OnBlockInteractStop(secondsUsed, world, byPlayer, blockSel);
  }

  /// <summary>Refuses (false) the cancel of a spent press whose aim moved to another of this block's cells; any
  /// other cancel ends the press and is the behaviours'.</summary>
  public override bool OnBlockInteractCancel(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    EnumItemUseCancelReason cancelReason
  ) =>
    !ControlPress.Relatch(
      world,
      byPlayer,
      blockSel.Position,
      blockSel.Position,
      cancelReason
    )
    && base.OnBlockInteractCancel(
      secondsUsed,
      world,
      byPlayer,
      blockSel,
      cancelReason
    );

  #endregion

  /// <summary>The variant a placement of this block by <paramref name="byPlayer"/> puts down.
  /// <see cref="TryPlaceBlock"/> places it and the preview reads the footprint from it.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="byPlayer">The player placing.</param>
  /// <param name="blockSel">The placement selection: already offset across the face when the aimed block is
  /// not replaceable, with <c>DidOffset</c> set as vanilla sets it, then raised by
  /// <see cref="IMegablockFootprint.PlacingLift"/>.</param>
  /// <returns>By default the variant of the drawn hand whose front faces the player, among those
  /// <see cref="StandAllowed"/> takes, or of the mirrored hand where it takes no drawn one. A block of one cell, hand-assembled or with fewer than two horizontal states
  /// gives the variant the player's look picks under <c>ExOrientable</c> in player mode, else itself. Null when
  /// that variant is missing.</returns>
  public virtual Block? PlacedBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => MegablockStands.Free(world, byPlayer, this, blockSel);

  /// <summary>Whether this block may be turned to <paramref name="stand"/> at <paramref name="placing"/>; see
  /// <see cref="IMegablockFootprint.StandAllowed"/>.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="stand">A variant of this block.</param>
  /// <param name="placing">The placement selection, offset across the aimed face and lifted.</param>
  /// <returns>True by default.</returns>
  public virtual bool StandAllowed(
    IWorldAccessor world,
    Block stand,
    BlockSelection placing
  ) => true;

  /// <inheritdoc/>
  public virtual BlockPos PlacingCell(
    IWorldAccessor world,
    Block stand,
    BlockSelection placing
  ) => placing.Position.Copy();

  /// <summary>How many cells above the placing cell the principal of this block stands; see
  /// <see cref="IMegablockFootprint.PlacingLift"/>.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="placing">The placing cell, already offset across the aimed face.</param>
  /// <returns>0 by default.</returns>
  public virtual int PlacingLift(IWorldAccessor world, BlockPos placing) => 0;

  /// <summary>Whether the held block's placement preview draws the block <see cref="PlacedBlock"/> returns,
  /// translucent at the placing cell and red when a footprint cell refuses it, ringing each port it opens out of
  /// its footprint (green joined, amber apart); false only to tint the footprint instead. True by default.</summary>
  public virtual bool PreviewsPlacedShape => true;

  /// <summary>Whether the click of this block held on <paramref name="selection"/> acts on the aimed block
  /// instead of placing, so the preview shows nothing there. False by default.</summary>
  /// <param name="world">The world the aim is in; read only.</param>
  /// <param name="player">The player aiming.</param>
  /// <param name="selection">The block looked at.</param>
  /// <returns>True when the block's own interaction claims the aim.</returns>
  public virtual bool ClaimsAim(
    IWorldAccessor world,
    IPlayer player,
    BlockSelection selection
  ) => false;

  /// <summary>Whether this block held on <paramref name="selection"/> pours into what stands there; a structure
  /// filler there then passes the click to the held item. False by default.</summary>
  /// <param name="world">The world the aim is in; read only.</param>
  /// <param name="player">The player aiming.</param>
  /// <param name="selection">The block looked at, a filler cell included.</param>
  /// <returns>True when the block's own interaction pours there.</returns>
  public virtual bool PoursOn(
    IWorldAccessor world,
    IPlayer player,
    BlockSelection selection
  ) => false;

  /// <summary>The block's world footprint cells for a principal at <paramref name="pos"/>.</summary>
  protected List<FillerCell> FootprintCells(BlockPos pos) =>
    StructureFillers.FootprintCells((IFillerHost)this, pos, StructureAngle);

  /// <summary>The footprint cells a principal at <paramref name="pos"/> takes in
  /// <paramref name="world"/>: unless overridden, the whole footprint, the
  /// <see cref="IClaimedCells.ClaimedCells"/> of the block entity there and the cells of its refits.</summary>
  /// <remarks>A refit's cells count once it is begun, and each port is open or shut as the refits leave it.
  /// <see cref="HasRoom"/> checks the cells, <see cref="OnBlockPlaced"/> fills them, and
  /// <see cref="OnBlockRemoved"/> clears those of them still linked to this principal.</remarks>
  protected virtual List<FillerCell> ReservedCells(
    IWorldAccessor world,
    BlockPos pos
  ) {
    List<FillerCell> cells = FootprintCells(pos);
    if (world.BlockAccessor.GetBlockEntity(pos) is IClaimedCells claimed)
      cells.AddRange(claimed.ClaimedCells);
    return RefitCells.Stand(world, this, pos, cells);
  }

  /// <summary><see cref="ReservedCells"/> for the aiming preview and the harness that places this block by the
  /// world.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="pos">The principal cell, in world coordinates.</param>
  /// <returns>The cells <see cref="ReservedCells"/> gives.</returns>
  public List<FillerCell> ReservedCellsAt(IWorldAccessor world, BlockPos pos) =>
    ReservedCells(world, pos);

  /// <summary>Whether a principal at <paramref name="pos"/> finds room for its fillers: by default,
  /// every <see cref="ReservedCells"/> cell is air or replaceable by the filler.</summary>
  /// <returns>False makes <see cref="CanPlaceBlock"/> refuse with <c>notenoughspace</c>.</returns>
  protected virtual bool HasRoom(IWorldAccessor world, BlockPos pos) =>
    StructureFillers.CanPlace(world, ReservedCells(world, pos));

  /// <summary><see cref="HasRoom"/> for the aiming preview.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="pos">The principal cell, in world coordinates.</param>
  /// <returns>What <see cref="HasRoom"/> returns.</returns>
  public bool HasRoomAt(IWorldAccessor world, BlockPos pos) =>
    HasRoom(world, pos);

  /// <summary>Places the stand the player asked for, else the variant <see cref="PlacedBlock"/> names, its
  /// principal <see cref="PlacingLift"/> cells above the placing cell, after the hand-assembly gate and the
  /// block's other behaviours.</summary>
  /// <returns>False where the placement is refused or <see cref="DoPlaceBlock"/> returns false.</returns>
  public override bool TryPlaceBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    ItemStack itemstack,
    BlockSelection blockSel,
    ref string failureCode
  ) =>
    MegablockPlacing.Try(
      world,
      byPlayer,
      this,
      itemstack,
      blockSel,
      ref failureCode,
      askBehaviours: true
    );

  /// <summary>Refuses with the code of <see cref="IMegablockPlacement.SiteRefusal"/> when the block implements it
  /// and names one, then as any block does, then with <c>claimed</c>, <c>notenoughspace</c> or
  /// <c>entityintersecting</c> for the footprint.</summary>
  public override bool CanPlaceBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ref string failureCode
  ) {
    if ((this as IMegablockPlacement)?.SiteRefusal(world, blockSel) is { } site) {
      failureCode = site;
      return false;
    }
    if (!base.CanPlaceBlock(world, byPlayer, blockSel, ref failureCode))
      return false;

    if (
      MegablockPlacing.Refusal(
        world,
        this,
        this,
        blockSel.Position,
        byPlayer
      ) is { } taken
    ) {
      failureCode = taken;
      return false;
    }
    return true;
  }

  public override bool DoPlaceBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ItemStack byItemStack
  ) {
    bool placed = base.DoPlaceBlock(world, byPlayer, blockSel, byItemStack);
    if (placed && HandAssemblySpec.Of(this) == null)
      HandAssemblyMachineKeys.KeyAgainst(world, byPlayer, blockSel.Position);
    return placed;
  }

  public override void OnBlockPlaced(
    IWorldAccessor world,
    BlockPos blockPos,
    ItemStack? byItemStack = null
  ) {
    base.OnBlockPlaced(world, blockPos, byItemStack);
    StructureFillers.PlaceFillers(
      world,
      blockPos,
      ReservedCells(world, blockPos)
    );
    CellSplitBlocks.Restand(world.BlockAccessor, blockPos);
    OnFootprintPlaced(world, blockPos);
  }

  /// <summary>Hook run right after the footprint fillers are placed. Default: nothing.</summary>
  protected virtual void OnFootprintPlaced(
    IWorldAccessor world,
    BlockPos blockPos
  ) { }

  public override void OnBlockRemoved(IWorldAccessor world, BlockPos pos) {
    // Called on every removal path, unlike OnBlockBroken, which only a player break triggers.
    StructureFillers.RemoveFillers(world, pos, ReservedCells(world, pos));
    FreeCellReach.Forget(pos);
    base.OnBlockRemoved(world, pos);
  }
}
