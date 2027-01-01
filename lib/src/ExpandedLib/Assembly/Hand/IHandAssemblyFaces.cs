using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Assembling;

/// <summary>Implemented by a hand-assembled block that joins its neighbours by faces and is no network node, such as a brick duct: the projection rings its open faces, names what it joins and offers its placements as it does for a network node.</summary>
/// <remarks>Not read of a <see cref="Networks.BlockNetworkNode"/>. The block declares its tool as any hand-assembled part does; a joint of it spends the spec's fasteners per face joined. Called on client and server and must answer alike on both.</remarks>
public interface IHandAssemblyFaces {
  /// <summary>The faces this variant is open on, joined there or not.</summary>
  IReadOnlyList<BlockFacing> OpenFaces { get; }

  /// <summary>The variants a player steps through with this block in hand, in the order that breaks ties between equal ones.</summary>
  /// <param name="world">The world whose blocks are read.</param>
  /// <returns>Each variant once; empty to offer none.</returns>
  IEnumerable<Block> Placements(IWorldAccessor world);

  /// <summary>What a variant of this block standing in <paramref name="cell"/>, open on <paramref name="face"/>, would join there.</summary>
  /// <remarks>Asked for every face, whether or not this variant is open on it.</remarks>
  /// <param name="world">The accessor to read the neighbour from.</param>
  /// <param name="cell">The cell the block would fill. Read only.</param>
  /// <param name="face">The face of <paramref name="cell"/> toward the neighbour.</param>
  /// <returns>A cell of the block joined, whose name the player reads and whose padlock is asked, not always the cell across <paramref name="face"/>; null when nothing there joins.</returns>
  BlockPos? JoinedAt(IBlockAccessor world, BlockPos cell, BlockFacing face);
}
