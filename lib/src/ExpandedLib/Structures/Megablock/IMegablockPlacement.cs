using Vintagestory.API.Common;

namespace ExpandedLib.Structures;

/// <summary>A megablock that turns itself on placing or refuses some sites. Under
/// <see cref="BlockBehaviorMegablock"/>, its own <c>TryPlaceBlock</c> places what <see cref="PlacedBlock"/>
/// returns, and the behaviour answers <see cref="IMegablockFootprint.PlacedBlock"/> with it, so the preview shows
/// that variant. A <see cref="BlockFilledMegastructure"/> that implements it is asked <see cref="SiteRefusal"/>
/// by its <c>CanPlaceBlock</c>.</summary>
public interface IMegablockPlacement {
  /// <summary>The variant a placement of this block by <paramref name="byPlayer"/> puts down.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="byPlayer">The player placing.</param>
  /// <param name="blockSel">The placement selection: already offset across the face when the aimed block is
  /// not replaceable, with <c>DidOffset</c> set as vanilla sets it, then raised by
  /// <see cref="IMegablockFootprint.PlacingLift"/>.</param>
  /// <returns>The block the placement puts down; null when that variant is missing. By default the variant of the
  /// drawn hand whose front faces the player, or of the mirrored one, as <see cref="BlockFilledMegastructure.PlacedBlock"/> describes; the
  /// default needs the implementer to be a <see cref="Block"/>.</returns>
  Block? PlacedBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => MegablockStands.Free(world, byPlayer, (Block)this, blockSel);

  /// <summary>Why this block cannot stand at <paramref name="selection"/>, beyond room and creatures. A placement
  /// asks it of the variant <see cref="PlacedBlock"/> names, not of the held block.</summary>
  /// <remarks>A <see cref="BlockFilledMegastructure"/>, a <see cref="Networks.BlockNetworkNode"/>, and a block
  /// <c>ExOrientable</c> places in player mode, ask it before the principal cell's own checks (replaceable block, land
  /// claim), room and creatures. Any other block under <see cref="BlockBehaviorMegablock"/> asks it only once the
  /// cell's own checks have passed. The placement preview never asks it, so a refused site still previews
  /// clear.</remarks>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="selection">The placement selection, offset across the aimed face and lifted.</param>
  /// <returns>A placement failure code, or null to let the placement go on; null by default.</returns>
  string? SiteRefusal(IWorldAccessor world, BlockSelection selection) => null;
}
