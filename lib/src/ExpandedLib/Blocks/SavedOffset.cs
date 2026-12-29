using System.Collections.Generic;
using ExpandedLib.Networks;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Blocks;

/// <summary>Positions saved as offsets from the block entity that saves them, so a copy of the
/// entity at another place names the cells beside itself. Each offset is three ints, dx, dy and dz
/// in blocks, dy the difference of <see cref="BlockPos.InternalY"/>.</summary>
/// <remarks>In a block entity or behaviour the origin is its <c>Pos</c>, which
/// <c>BlockEntity.FromTreeAttributes</c> sets from the tree before any behaviour reads
/// it; an entity reads after its base call.</remarks>
public static class SavedOffset {
  /// <summary>Writes <paramref name="pos"/> under <paramref name="key"/> as one int array of three.</summary>
  /// <param name="tree">The tree written to.</param>
  /// <param name="key">The attribute key; an attribute already there is replaced.</param>
  /// <param name="origin">The cell the offset is measured from.</param>
  /// <param name="pos">The position saved.</param>
  public static void Write(
    ITreeAttribute tree,
    string key,
    BlockPos origin,
    BlockPos pos
  ) => Write(tree, key, origin, [pos]);

  /// <summary>Writes every one of <paramref name="positions"/> under <paramref name="key"/> as one
  /// int array, three for each in order; none writes an empty array.</summary>
  /// <param name="tree">The tree written to.</param>
  /// <param name="key">The attribute key; an attribute already there is replaced.</param>
  /// <param name="origin">The cell the offsets are measured from.</param>
  /// <param name="positions">The positions saved.</param>
  public static void Write(
    ITreeAttribute tree,
    string key,
    BlockPos origin,
    IEnumerable<BlockPos> positions
  ) {
    var flat = new List<int>();
    foreach (BlockPos pos in positions) {
      flat.Add(pos.X - origin.X);
      flat.Add(pos.InternalY - origin.InternalY);
      flat.Add(pos.Z - origin.Z);
    }
    tree[key] = new IntArrayAttribute(flat.ToArray());
  }

  /// <summary>Reads the position <see cref="Write(ITreeAttribute, string, BlockPos, BlockPos)"/>
  /// left under <paramref name="key"/>.</summary>
  /// <param name="tree">The tree read from.</param>
  /// <param name="key">The attribute key.</param>
  /// <param name="origin">The cell the offset is measured from.</param>
  /// <returns>The position, in the dimension of <paramref name="origin"/>; null when the key is
  /// absent or holds no whole offset.</returns>
  public static BlockPos? Read(
    ITreeAttribute tree,
    string key,
    BlockPos origin
  ) => ReadAll(tree, key, origin) is { Count: > 0 } all ? all[0] : null;

  /// <summary>Reads the positions
  /// <see cref="Write(ITreeAttribute, string, BlockPos, IEnumerable{BlockPos})"/> left under
  /// <paramref name="key"/>.</summary>
  /// <param name="tree">The tree read from.</param>
  /// <param name="key">The attribute key.</param>
  /// <param name="origin">The cell the offsets are measured from.</param>
  /// <returns>The positions in the order written, each in the dimension of
  /// <paramref name="origin"/>, a last incomplete offset left out; null when the key is absent or
  /// holds no int array.</returns>
  public static IReadOnlyList<BlockPos>? ReadAll(
    ITreeAttribute tree,
    string key,
    BlockPos origin
  ) {
    if (tree[key] is not IntArrayAttribute { value: { } flat })
      return null;
    var positions = new List<BlockPos>();
    for (int i = 0; i + 2 < flat.Length; i += 3)
      positions.Add(
        new BlockPos(
          origin.X + flat[i],
          origin.Y + flat[i + 1],
          origin.Z + flat[i + 2],
          origin.dimension
        )
      );
    return positions;
  }

  // A node's cell as an offset under {name}Off, its slot under {name}Slot.
  internal static void WriteNode(
    ITreeAttribute tree,
    string name,
    BlockPos origin,
    NodeKey node
  ) {
    Write(tree, name + "Off", origin, node.Pos);
    tree.SetInt(name + "Slot", node.Slot);
  }

  // A node with no cell saved is read at the zero cell.
  internal static NodeKey ReadNode(
    ITreeAttribute tree,
    string name,
    BlockPos origin
  ) =>
    new(
      ReadCell(tree, name, origin) ?? new BlockPos(0, 0, 0, origin.dimension),
      (byte)tree.GetInt(name + "Slot")
    );

  // The cell under {name}Off, or under the ints {name}X, {name}Y and {name}Z of an older save, which hold no
  // dimension and take the origin's; null when neither is there.
  internal static BlockPos? ReadCell(
    ITreeAttribute tree,
    string name,
    BlockPos origin
  ) =>
    Read(tree, name + "Off", origin)
    ?? (
      tree.HasAttribute(name + "X")
        ? new BlockPos(
          tree.GetInt(name + "X"),
          tree.GetInt(name + "Y"),
          tree.GetInt(name + "Z"),
          origin.dimension
        )
        : null
    );
}
