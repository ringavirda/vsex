using System.Collections.Generic;
using System.ComponentModel;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Structures;

/// <summary>A block that reserves filler cells around its principal cell and shows that footprint while its
/// item is held. A block that implements it is previewed by <see cref="CollectibleBehaviorMegablockPreview"/>;
/// <see cref="BlockFilledMegastructure"/> implements it, and a <see cref="Networks.BlockNetworkNode"/> that
/// implements it attaches the preview itself when it loads on the client. <see cref="BlockBehaviorMegablock"/>
/// implements it for the block that carries it; <see cref="MegablockFootprint.Of"/> finds either.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IMegablockFootprint {
  /// <summary>The variant a placement of this block by <paramref name="byPlayer"/> puts down.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="byPlayer">The player placing.</param>
  /// <param name="blockSel">The placement selection: already offset across the face when the aimed block is
  /// not replaceable, with <c>DidOffset</c> set as vanilla sets it, then raised by
  /// <see cref="IMegablockFootprint.PlacingLift"/>.</param>
  /// <returns>The block the placement puts down; null when that variant is missing.</returns>
  Block? PlacedBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  );

  /// <summary>The footprint cells a principal at <paramref name="pos"/> takes in
  /// <paramref name="world"/>, the principal's own cell included or not as the block's placement fills it.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="pos">The principal cell, in world coordinates.</param>
  /// <returns>A new list of world positions; empty when the block reserves none.</returns>
  List<FillerCell> ReservedCellsAt(IWorldAccessor world, BlockPos pos);

  /// <summary>How many cells above the placing cell the principal stands, so that a block whose principal is not
  /// in its bottom row is placed by that row: the aimed cell is the centre of the bottom row, whatever the
  /// block's lowest filler is. The preview and the placement both read it.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="placing">The placing cell, already offset across the aimed face.</param>
  /// <returns>Cells, 0 or more; 0 by default, where the principal stands in the placing cell.</returns>
  int PlacingLift(IWorldAccessor world, BlockPos placing) => 0;

  /// <summary>The cell a block stands in once placed at <paramref name="placing"/>: the placing cell raised by
  /// <see cref="PlacingLift"/> for a block <see cref="MegablockFootprint.Of"/> answers, else the placing cell itself; where
  /// <see cref="PlacingCell"/> moved the placement and a stand it moved is there, that cell. The placed-block event
  /// carries the placing cell, not this one.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="held">The block placed; null reads as an ordinary block.</param>
  /// <param name="placing">The placing cell, already offset across the aimed face.</param>
  /// <returns>A new position; <paramref name="placing"/> is not changed.</returns>
  static BlockPos Landed(IWorldAccessor world, Block? held, BlockPos placing) {
    if (MegablockFootprint.Of(held) is not { } mega)
      return placing.Copy();
    BlockPos lifted = placing.UpCopy(mega.PlacingLift(world, placing));
    var selection = new BlockSelection { Position = lifted };
    foreach (MegablockStand stand in MegablockStands.Of(world, held!, lifted)) {
      BlockPos cell = mega.PlacingCell(world, stand.Block, selection);
      if (
        !cell.Equals(lifted)
        && world.BlockAccessor.GetBlock(cell).Id == stand.Block.Id
      )
        return cell;
    }
    return lifted;
  }

  /// <summary>The placing cell of <paramref name="stand"/> aimed at <paramref name="placing"/>, as where a part
  /// seats over its site whichever cell of the site is aimed at. The preview, the placement and its room check all
  /// stand the block in this cell; <see cref="PlacedBlock"/> and the turn controls read the aimed one. A client and
  /// a server must answer alike, so it depends on the arguments and the blocks of the world alone.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="stand">A variant of the held block.</param>
  /// <param name="placing">The placement selection, offset across the aimed face and lifted. Read only; only
  /// <c>Position</c> is certain to be set.</param>
  /// <returns>A new position; the aimed one by default.</returns>
  BlockPos PlacingCell(
    IWorldAccessor world,
    Block stand,
    BlockSelection placing
  ) => placing.Position.Copy();

  /// <summary>Whether the held block may be turned to <paramref name="stand"/> at <paramref name="placing"/>, as
  /// where a part fits its site only some ways. The default rule takes a drawn-hand stand this takes, or a mirrored
  /// one where it takes no drawn one; a turn steps over those of the hand held, and a mirror goes to those of the
  /// other. Where this takes none, all of them count.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="stand">A variant of the held block.</param>
  /// <param name="placing">The placement selection, offset across the aimed face and lifted.</param>
  /// <returns>True by default.</returns>
  bool StandAllowed(
    IWorldAccessor world,
    Block stand,
    BlockSelection placing
  ) => true;

  /// <summary>Whether a principal at <paramref name="pos"/> finds room for its fillers.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="pos">The principal cell, in world coordinates.</param>
  /// <returns>False when the placement would be refused; the preview then shows every cell refused when no
  /// single cell is to blame.</returns>
  bool HasRoomAt(IWorldAccessor world, BlockPos pos);

  /// <summary>Whether a principal at <paramref name="pos"/> finds room for its fillers and no filler cell is in a
  /// land claim that shuts <paramref name="player"/> out, see <see cref="StructureFillers.ClaimedCells"/>.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="pos">The principal cell, in world coordinates.</param>
  /// <param name="player">The player placing; null for the server itself, which no claim binds.</param>
  /// <returns>False when the placement would be refused.</returns>
  bool HasRoomAt(IWorldAccessor world, BlockPos pos, IPlayer? player) =>
    HasRoomAt(world, pos)
    && StructureFillers
      .ClaimedCells(world, ReservedCellsAt(world, pos), player)
      .Count == 0;

  /// <summary>Whether the held block's preview draws the block <see cref="PlacedBlock"/> returns, as it will
  /// stand, translucent at the placing cell, instead of tinting the footprint.</summary>
  bool PreviewsPlacedShape { get; }

  /// <summary>Whether the click of the held block on <paramref name="selection"/> acts on the aimed block
  /// instead of placing, so the preview shows nothing there. A sneaking player places first, so the preview is
  /// not hidden for one.</summary>
  /// <param name="world">The world the aim is in; read only.</param>
  /// <param name="player">The player aiming.</param>
  /// <param name="selection">The block looked at.</param>
  /// <returns>True when the held block's own interaction claims the aim; false for a block whose click places
  /// it, the default.</returns>
  bool ClaimsAim(
    IWorldAccessor world,
    IPlayer player,
    BlockSelection selection
  ) => false;

  /// <summary>Whether the held block pours into what stands at <paramref name="selection"/>. A structure filler
  /// there passes such a click on to the held item instead of taking it.</summary>
  /// <param name="world">The world the aim is in; read only.</param>
  /// <param name="player">The player aiming.</param>
  /// <param name="selection">The block looked at, a filler cell included.</param>
  /// <returns>True when the held block's own interaction pours there; false for a block that pours nothing, the
  /// default.</returns>
  bool PoursOn(
    IWorldAccessor world,
    IPlayer player,
    BlockSelection selection
  ) => false;
}
