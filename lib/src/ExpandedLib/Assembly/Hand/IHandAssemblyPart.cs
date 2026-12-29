using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Assembling;

/// <summary>Implemented by a block, or a block behaviour, that refines where its hand-assembled part may stand.</summary>
public interface IHandAssemblyPart {
  /// <summary>Whether <paramref name="candidate"/> may be fixed at <paramref name="pos"/>.</summary>
  /// <param name="world">The world the part is placed in.</param>
  /// <param name="pos">The cell the candidate would fill.</param>
  /// <param name="candidate">The variant that would stand there.</param>
  /// <param name="failureCode">On a refusal, the placement failure code the player is shown; null on acceptance.</param>
  /// <returns>False when the candidate is refused.</returns>
  bool Allows(
    IWorldAccessor world,
    BlockPos pos,
    Block candidate,
    out string? failureCode
  );

  /// <summary>Where <paramref name="candidate"/> stands in the list of placements offered at the aim; lower ranks are offered first.</summary>
  /// <remarks>The candidates are stable-sorted by the sum of this rank over the block and its behaviours that implement the interface, so equal ranks keep the order the look gives them. The default ranks every candidate 0 and changes nothing.</remarks>
  /// <param name="world">The world the part is placed in.</param>
  /// <param name="selection">The block the player aims at.</param>
  /// <param name="candidate">The variant that would stand there.</param>
  /// <returns>The rank; negative values come before the default.</returns>
  int CandidateRank(
    IWorldAccessor world,
    BlockSelection selection,
    Block candidate
  ) => 0;

  /// <summary>The cells outside <paramref name="candidate"/> that another block belongs in, outlined with its projection: amber while open, green once taken. A mark refuses nothing.</summary>
  /// <remarks>Read on the client each frame the projection of a part that implements the interface itself is drawn; a block behaviour's marks are not read. The default marks none.</remarks>
  /// <param name="world">The world read.</param>
  /// <param name="pos">The cell the candidate would fill.</param>
  /// <param name="candidate">The variant that would stand there.</param>
  /// <returns>Each cell with whether it still lacks its block; empty for none.</returns>
  IEnumerable<(BlockPos Cell, bool Open)> CellMarks(
    IWorldAccessor world,
    BlockPos pos,
    Block candidate
  ) => [];

  /// <summary>The meshes the see-through preview shows for this block about to stand at <paramref name="pos"/>, for a block drawn by its cell or its neighbours. Client only, asked of the candidate block each frame it is shown; a block behaviour is not asked.</summary>
  /// <param name="capi">The client API, to mesh with.</param>
  /// <param name="pos">The cell the block would fill.</param>
  /// <returns>The meshes, each placed from the corner of the cell and the same instances while they do not change; null, the default, or none to show the block's own shape.</returns>
  IReadOnlyList<HandFitMesh>? LaidGhost(ICoreClientAPI capi, BlockPos pos) =>
    null;
}
