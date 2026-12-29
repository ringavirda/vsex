using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Networks;
using IronIndustryExpanded.Supports;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkPipe;

/// <summary>One cell of a <see cref="PipeRun"/>.</summary>
/// <param name="Pos">The cell.</param>
/// <param name="Pick">The support the cell draws, or null when it draws none.</param>
internal readonly record struct PipeRunCell(BlockPos Pos, PipeSupport? Pick);

/// <summary>A run of cast straights and bends joined port to port, with the support each cell draws.</summary>
/// <param name="Cells">The cells in walk order. A run longer than <see cref="CastPipeRuns.MaxCells"/> holds only the queried cell.</param>
/// <param name="Signature">A hash of every cell's position and pick in walk order and of the count; 0 for a run longer than the bound.</param>
/// <param name="Bounded">False when the run is longer than <see cref="CastPipeRuns.MaxCells"/> and the cell draws its own pick.</param>
internal sealed record PipeRun(
  IReadOnlyList<PipeRunCell> Cells,
  int Signature,
  bool Bounded
);

/// <summary>Works out, over a whole run of cast or riveted pipe cells, which cells draw a support, so that one support carries as much of the run as it can and the same pipes give the same supports in whatever order they were placed.</summary>
internal static class CastPipeRuns {
  /// <summary>The longest run, in cells, that is walked; a longer run draws one support a cell.</summary>
  public static int MaxCells => SupportRuns.MaxCells;

  private const string SignatureKey = "iiex-pipe-run-signatures";

  /// <summary>The run <paramref name="pos"/> belongs to and what each of its cells draws.</summary>
  /// <param name="blockAt">The block at a position.</param>
  /// <param name="pos">A position.</param>
  /// <param name="openAt">Whether something passes through a world face of the block at a position, which then takes no support; null for no such face.</param>
  /// <returns>The run, or null when the block at <paramref name="pos"/> is not a cast straight or bend or a riveted straight. A run longer than <see cref="MaxCells"/> is returned as its one cell <paramref name="pos"/>, drawing its own pick unless one of its ports faces a solid block, with <see cref="PipeRun.Bounded"/> false.</returns>
  public static PipeRun? Picks(
    System.Func<BlockPos, Block> blockAt,
    BlockPos pos,
    System.Func<BlockPos, BlockFacing, bool>? openAt = null
  ) {
    if (!IsMember(blockAt(pos)))
      return null;
    System.Func<BlockFacing, bool> noneJoined = _ => false;
    IReadOnlyList<(BlockPos Pos, PipeSupport? Pick)>? cells = SupportRuns.Walk(
      pos,
      p => Joined(blockAt, p),
      p => CastPipeSupports.Pick(blockAt(p), WallToward(blockAt, p, openAt)),
      (p, joined) =>
        PortsFaceSolid(
          blockAt,
          p,
          blockAt(p),
          face => joined.Contains(p.AddCopy(face))
        ),
      MaxCells
    );
    if (cells == null) {
      Block own = blockAt(pos);
      PipeSupport? pick = PortsFaceSolid(blockAt, pos, own, noneJoined)
        ? null
        : CastPipeSupports.Pick(own, WallToward(blockAt, pos, openAt));
      return new PipeRun([new PipeRunCell(pos.Copy(), pick)], 0, false);
    }

    var hash = new HashCode();
    hash.Add(cells.Count);
    var result = new PipeRunCell[cells.Count];
    for (int i = 0; i < cells.Count; i++) {
      result[i] = new PipeRunCell(cells[i].Pos, cells[i].Pick);
      hash.Add(cells[i].Pos.X);
      hash.Add(cells[i].Pos.Y);
      hash.Add(cells[i].Pos.Z);
      hash.Add(cells[i].Pick);
    }
    return new PipeRun(result, hash.ToHashCode(), true);
  }

  /// <summary>Marks one cell of each other chunk <paramref name="run"/> crosses for redraw when its signature differs from the one last seen for its first cell, so cells in a neighbouring chunk follow a change made here. Marks nothing for a run longer than <see cref="MaxCells"/>.</summary>
  /// <param name="capi">The client; the signatures last seen live in its object cache.</param>
  /// <param name="run">A run returned by <see cref="Picks"/>.</param>
  /// <param name="pos">The cell being drawn, whose chunk is not marked.</param>
  public static void Announce(ICoreClientAPI capi, PipeRun run, BlockPos pos) {
    if (!run.Bounded)
      return;
    SupportRuns.Announce(
      capi,
      SignatureKey,
      run.Cells[0].Pos,
      run.Signature,
      run.Cells.Select(c => c.Pos),
      pos
    );
  }

  private static bool IsMember(Block block) =>
    block is BlockNetworkNode
    && (
      block.Variant["tier"] == "cast"
        && block.Variant["type"] is "straight" or "bend"
      || block.Variant["tier"] == "riveted"
        && block.Variant["type"] == "straight"
    );

  private static System.Func<BlockFacing, bool> SolidToward(
    System.Func<BlockPos, Block> blockAt,
    BlockPos pos
  ) => face => blockAt(pos.AddCopy(face)).SideSolid[face.Opposite.Index];

  private static System.Func<BlockFacing, bool> WallToward(
    System.Func<BlockPos, Block> blockAt,
    BlockPos pos,
    System.Func<BlockPos, BlockFacing, bool>? openAt
  ) =>
    face =>
      SolidToward(blockAt, pos)(face)
      && openAt?.Invoke(pos.AddCopy(face), face.Opposite) != true;

  private static bool PortsFaceSolid(
    System.Func<BlockPos, Block> blockAt,
    BlockPos pos,
    Block block,
    System.Func<BlockFacing, bool> skip
  ) {
    var node = (BlockNetworkNode)block;
    foreach (BlockFacing face in BlockFacing.ALLFACES)
      if (
        node.HasConnectorAt(face)
        && !skip(face)
        && SolidToward(blockAt, pos)(face)
      )
        return true;
    return false;
  }

  private static List<BlockPos> Joined(
    System.Func<BlockPos, Block> blockAt,
    BlockPos pos
  ) {
    var joined = new List<BlockPos>(2);
    var block = blockAt(pos) as BlockNetworkNode;
    if (block == null)
      return joined;
    foreach (BlockFacing face in BlockFacing.ALLFACES) {
      if (!block.HasConnectorAt(face))
        continue;
      BlockPos other = pos.AddCopy(face);
      Block neighbour = blockAt(other);
      if (
        IsMember(neighbour)
        && neighbour.Variant["tier"] == block.Variant["tier"]
        && ((BlockNetworkNode)neighbour).HasConnectorAt(face.Opposite)
      )
        joined.Add(other);
    }
    return joined;
  }
}
