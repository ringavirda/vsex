using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Networks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Casting;

/// <summary>The pit a sunk casting station stands in: every footprint cell over a solid floor and every
/// block beside the footprint solid toward it. A molten canal is a <see cref="BlockNetworkNode"/> of the
/// <c>molten</c> network or a block whose code path starts with <c>molten-canal-</c>, in any domain.</summary>
public static class PitCheck {
  /// <summary>The cells of a footprint a dug pit holds: the layers from the lowest up that hold the same cells
  /// as the lowest.</summary>
  /// <param name="footprint">The footprint's cells as offsets from one origin, the origin cell included; not
  /// empty.</param>
  /// <returns>The cells in the order given, those of a layer above the first that differs left out.</returns>
  /// <exception cref="System.InvalidOperationException"><paramref name="footprint"/> is empty.</exception>
  public static IReadOnlyList<Vec3i> CellsOf(
    IReadOnlyCollection<Vec3i> footprint
  ) {
    int low = footprint.Min(c => c.Y);
    HashSet<(int X, int Z)> Layer(int y) =>
      [.. footprint.Where(c => c.Y == y).Select(c => (c.X, c.Z))];
    HashSet<(int X, int Z)> floor = Layer(low);
    int depth = 1;
    while (Layer(low + depth).SetEquals(floor))
      depth++;
    return [.. footprint.Where(c => c.Y < low + depth)];
  }

  /// <summary>Whether a footprint stands in a pit.</summary>
  /// <param name="accessor">Reads the blocks around the footprint.</param>
  /// <param name="origin">World position of the footprint's origin cell.</param>
  /// <param name="cells">The footprint's cells as offsets from the origin cell in the north frame, the origin
  /// cell included.</param>
  /// <param name="turn">Degrees, a multiple of 90, turning the north frame to the placed one.</param>
  /// <param name="requireClear">True before placing: every footprint cell must also be air or replaceable.
  /// False once the station stands, its own blocks filling the cells.</param>
  /// <param name="launders">The station's launder faces as placed, offsets from <paramref name="origin"/> in world
  /// terms; a molten canal is accepted beside the footprint only on one of them. Null accepts a canal on any side.</param>
  /// <returns>True when <see cref="Breaks"/> finds no cell.</returns>
  public static bool Fits(
    IBlockAccessor accessor,
    BlockPos origin,
    IReadOnlyCollection<Vec3i> cells,
    int turn,
    bool requireClear,
    IReadOnlyList<LaunderFace>? launders = null
  ) => Breaks(accessor, origin, cells, turn, requireClear, launders).Count == 0;

  /// <summary>The footprint cells that keep a footprint out of a pit.</summary>
  /// <param name="accessor">Reads the blocks around the footprint.</param>
  /// <param name="origin">World position of the footprint's origin cell.</param>
  /// <param name="cells">The footprint's cells as offsets from the origin cell in the north frame, the origin
  /// cell included.</param>
  /// <param name="turn">Degrees, a multiple of 90, turning the north frame to the placed one.</param>
  /// <param name="requireClear">True before placing: every footprint cell must also be air or replaceable.
  /// False once the station stands, its own blocks filling the cells.</param>
  /// <param name="launders">The station's launder faces as placed, offsets from <paramref name="origin"/> in world
  /// terms; a molten canal is accepted beside the footprint only on one of them. Null accepts a canal on any side.</param>
  /// <returns>The world positions of the footprint cells that are not clear (when <paramref name="requireClear"/>),
  /// have no solid top face under them while no footprint cell is under them, or have a block beside them,
  /// outside the footprint at that cell's level, that is neither solid on its face toward the footprint nor a
  /// molten canal on one of <paramref name="launders"/> or closed on its side toward the footprint. Cells that touch the footprint only at a corner are not read. Empty when the footprint
  /// stands in a pit.</returns>
  public static IReadOnlyList<BlockPos> Breaks(
    IBlockAccessor accessor,
    BlockPos origin,
    IReadOnlyCollection<Vec3i> cells,
    int turn,
    bool requireClear,
    IReadOnlyList<LaunderFace>? launders = null
  ) {
    HashSet<BlockPos> footprint =
    [
      .. cells.Select(c =>
      {
        Vec3i r = ExOrientation.RotateOffset(c, turn);
        return origin.AddCopy(r.X, r.Y, r.Z);
      }),
    ];
    List<BlockPos> broken = [];
    foreach (BlockPos cell in footprint) {
      if (requireClear && accessor.GetBlock(cell).Replaceable < 6000) {
        broken.Add(cell);
        continue;
      }
      BlockPos below = cell.DownCopy();
      if (
        !footprint.Contains(below)
        && !accessor.GetBlock(below).SideSolid[BlockFacing.UP.Index]
      ) {
        broken.Add(cell);
        continue;
      }
      foreach (BlockFacing face in BlockFacing.HORIZONTALS) {
        BlockPos beside = cell.AddCopy(face);
        if (footprint.Contains(beside))
          continue;
        if (!HoldsBack(accessor, beside, face, launders, origin, cell)) {
          broken.Add(cell);
          break;
        }
      }
    }
    return broken;
  }

  /// <summary>Whether a footprint stands beside a canal that keeps it out of a pit.</summary>
  /// <param name="accessor">Reads the blocks around the footprint.</param>
  /// <param name="origin">World position of the footprint's origin cell.</param>
  /// <param name="cells">The footprint's cells as offsets from the origin cell in the north frame.</param>
  /// <param name="turn">Degrees, a multiple of 90, turning the north frame to the placed one.</param>
  /// <param name="launders">The station's launder faces as placed; null accepts a canal on any side.</param>
  /// <returns>True when a molten canal beside a footprint cell, outside the footprint, is open toward the cell
  /// off every launder face; false when no canal is the cause, however the footprint fails otherwise.</returns>
  public static bool CanalOpensIn(
    IBlockAccessor accessor,
    BlockPos origin,
    IReadOnlyCollection<Vec3i> cells,
    int turn,
    IReadOnlyList<LaunderFace>? launders = null
  ) {
    HashSet<BlockPos> footprint =
    [
      .. cells.Select(c =>
      {
        Vec3i r = ExOrientation.RotateOffset(c, turn);
        return origin.AddCopy(r.X, r.Y, r.Z);
      }),
    ];
    return footprint.Any(cell =>
      BlockFacing.HORIZONTALS.Any(face => {
        BlockPos beside = cell.AddCopy(face);
        return !footprint.Contains(beside)
          && IsCanal(accessor.GetBlock(beside))
          && !HoldsBack(accessor, beside, face, launders, origin, cell);
      })
    );
  }

  private static bool HoldsBack(
    IBlockAccessor accessor,
    BlockPos beside,
    BlockFacing face,
    IReadOnlyList<LaunderFace>? launders,
    BlockPos origin,
    BlockPos cell
  ) {
    Block wall = accessor.GetBlock(beside);
    return wall.SideSolid[face.Opposite.Index]
      || (
        IsCanal(wall)
        && (
          IsLaunder(launders, origin, cell, face)
          || IsClosedToward(accessor, wall, beside, face.Opposite)
        )
      );
  }

  private static bool IsClosedToward(
    IBlockAccessor accessor,
    Block canal,
    BlockPos at,
    BlockFacing toward
  ) =>
    canal is BlockNetworkNode node
    && !node.HasConnectorAt(accessor, at, toward);

  private static bool IsLaunder(
    IReadOnlyList<LaunderFace>? launders,
    BlockPos origin,
    BlockPos cell,
    BlockFacing face
  ) =>
    launders == null
    || launders.Any(l =>
      l.Facing == face
      && l.Offset.X == cell.X - origin.X
      && l.Offset.Y == cell.Y - origin.Y
      && l.Offset.Z == cell.Z - origin.Z
    );

  private static bool IsCanal(Block block) =>
    block is BlockNetworkNode { NetworkType: "molten" }
    || block.Code?.Path.StartsWith(
      "molten-canal-",
      System.StringComparison.Ordinal
    ) == true;
}
