using System.Collections.Generic;
using ExpandedLib.Registries;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Structures;

/// <summary>Makes an <see cref="IFillerHost"/> block of any base a megablock: refusal, filler cells and
/// preview. Reach it through <see cref="MegablockFootprint.Of"/>.</summary>
/// <remarks>A placement is refused with the code of <see cref="IMegablockPlacement.SiteRefusal"/> when the block
/// names one, with <c>notenoughspace</c> where a footprint cell is taken and with
/// <c>entityintersecting</c> where a player or creature stands in one. The cells are filled inside
/// <c>Block.OnBlockPlaced</c>, after the block entity has spawned and before the rest of the block's own
/// override runs. A block that turns itself on placing implements <see cref="IMegablockPlacement"/>.
/// <see cref="BlockFilledMegastructure"/> does all of this itself and takes no such behaviour.</remarks>
[BlockBehaviorRegister("ExMegablock", PrefixModId = false)]
public class BlockBehaviorMegablock : BlockBehavior, IMegablockFootprint {
  /// <summary>The behaviour of <paramref name="block"/>.</summary>
  public BlockBehaviorMegablock(Block block)
    : base(block) { }

  /// <inheritdoc/>
  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    // A block that implements IMegablockFootprint attaches its own preview.
    if (api is ICoreClientAPI capi && block is not IMegablockFootprint)
      CollectibleBehaviorMegablockPreview.Attach(block, capi);
  }

  /// <summary>What the block's <see cref="IMegablockPlacement"/> returns; without one, the variant of the drawn
  /// hand whose front faces the player, among those <see cref="StandAllowed"/> takes, or of the mirrored hand where
  /// it takes no drawn one. A block of one cell,
  /// hand-assembled or with fewer than two horizontal states gives the variant the player's look picks under
  /// <c>ExOrientable</c> in player mode, else the block.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="byPlayer">The player placing.</param>
  /// <param name="blockSel">The placement selection, already offset across the aimed face and lifted.</param>
  /// <returns>Null when that variant is missing.</returns>
  public Block? PlacedBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (block is IMegablockPlacement placement)
      return placement.PlacedBlock(world, byPlayer, blockSel);
    return MegablockStands.Free(world, byPlayer, block, blockSel);
  }

  /// <summary>What a <see cref="Networks.BlockNetworkNode"/> answers for <paramref name="stand"/>; true for any
  /// other block.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="stand">A variant of the block.</param>
  /// <param name="placing">The placement selection, offset across the aimed face and lifted.</param>
  public bool StandAllowed(
    IWorldAccessor world,
    Block stand,
    BlockSelection placing
  ) =>
    (block as Networks.BlockNetworkNode)?.StandAllowed(world, stand, placing)
    ?? true;

  /// <inheritdoc/>
  public List<FillerCell> ReservedCellsAt(IWorldAccessor world, BlockPos pos) {
    var host = (IFillerHost)block;
    return RefitCells.Stand(
      world,
      block,
      pos,
      StructureFillers.FootprintCells(host, pos, host.StructureAngle)
    );
  }

  /// <inheritdoc/>
  public bool HasRoomAt(IWorldAccessor world, BlockPos pos) =>
    StructureFillers.CanPlace(world, ReservedCellsAt(world, pos));

  /// <inheritdoc/>
  public bool PreviewsPlacedShape => true;

  /// <inheritdoc/>
  public override bool CanPlaceBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ref EnumHandling handling,
    ref string failureCode
  ) {
    string? refusal =
      (block as IMegablockPlacement)?.SiteRefusal(world, blockSel)
      ?? MegablockPlacing.Refusal(
        world,
        block,
        this,
        blockSel.Position,
        byPlayer
      );
    if (refusal == null)
      return true;
    failureCode = refusal;
    handling = EnumHandling.PreventSubsequent;
    return false;
  }

  /// <inheritdoc/>
  public override void OnBlockPlaced(
    IWorldAccessor world,
    BlockPos blockPos,
    ref EnumHandling handling
  ) {
    StructureFillers.PlaceFillers(
      world,
      blockPos,
      ReservedCellsAt(world, blockPos)
    );
    CellSplitBlocks.Restand(world.BlockAccessor, blockPos);
  }

  /// <inheritdoc/>
  public override void OnBlockRemoved(
    IWorldAccessor world,
    BlockPos pos,
    ref EnumHandling handling
  ) {
    StructureFillers.RemoveFillers(world, pos, ReservedCellsAt(world, pos));
    FreeCellReach.Forget(pos);
  }
}
