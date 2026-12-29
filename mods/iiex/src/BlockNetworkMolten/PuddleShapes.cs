using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Rendering;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkMolten;

/// <summary>
/// The sixteen puddle shapes, one per neighbour mask, and the mask itself: bit 1 north, 2 east, 4 south, 8 west, set
/// when that horizontal neighbour is the same block, an <c>iiex:moltenpuddle</c> beside a puddle or an <c>iiex:slagheap</c> beside a heap.
/// </summary>
public static class PuddleShapes {
  // One surface file serves all sixteen shapes.
  private static readonly AssetLocation SurfaceFile = new(
    "iiex:surfaces/molten/puddle/puddle.json"
  );

  // The element path of each level of the metal's surface, the least full first.
  private static IReadOnlyList<string> Steps =>
    ShapeSurfaces
      .For(PathOf(0), SurfaceFile)
      .Region(MoltenSurfaces.Metal)
      .Fill!.Steps;

  /// <summary>Fill levels each shape draws.</summary>
  public static int LevelCount => Steps.Count;

  /// <summary>The surfaces a puddle of <paramref name="mask"/> reads.</summary>
  internal static SurfaceUse Use(int mask) =>
    MoltenSurfaces.Use(PathOf(mask), MoltenSurfaces.Metal) with {
      File = SurfaceFile,
    };

  /// <summary>A mask's shape file with its level boxes parsed.</summary>
  /// <param name="Shape">The shape as the asset system loaded it.</param>
  /// <param name="Levels">Per level (index k - 1) the boxes in 0-16 pixel space, y included.</param>
  /// <param name="Sides">Per level and box the side faces the file enables, bit 1 north, 2 east, 4 south, 8 west.</param>
  public sealed record Entry(Shape Shape, Cuboidf[][] Levels, int[][] Sides);

  private static readonly ConcurrentDictionary<int, Entry> Cache = new();

  /// <summary>The file code of <paramref name="mask"/>: its set bits as <c>n</c>, <c>e</c>, <c>s</c>, <c>w</c> in that order, <c>none</c> for 0.</summary>
  public static string CodeOf(int mask) =>
    mask == 0
      ? "none"
      : string.Concat(
        BlockFacing
          .HORIZONTALS.Where((_, i) => (mask & (1 << i)) != 0)
          .Select(f => f.Code[..1])
      );

  /// <summary>The asset path of the shape file for <paramref name="mask"/>.</summary>
  public static AssetLocation PathOf(int mask) =>
    new("iiex", $"shapes/molten/puddle/puddle-{CodeOf(mask)}.json");

  /// <summary>The neighbour mask of the cell at <paramref name="pos"/>, read from the world.</summary>
  public static int MaskAt(IBlockAccessor blocks, BlockPos pos) {
    int mask = 0;
    AssetLocation own = blocks.GetBlock(pos).Code;
    for (int i = 0; i < BlockFacing.HORIZONTALS.Length; i++)
      if (blocks.GetBlock(pos.AddCopy(BlockFacing.HORIZONTALS[i])).Code == own)
        mask |= 1 << i;
    return mask;
  }

  /// <summary>Level (1 to <see cref="LevelCount"/>) a fill of <paramref name="ratio"/> in [0, 1] shows: level k for [(k - 1) / n, k / n) of n levels, level n also at 1.</summary>
  public static int LevelOf(float ratio) =>
    Math.Clamp((int)(ratio * LevelCount) + 1, 1, LevelCount);

  /// <summary>The shape of <paramref name="mask"/>, read once per mask; <c>null</c> when the file is missing or lacks a level,
  /// and then read again at the next call.</summary>
  public static Entry? Get(ICoreAPI api, int mask) {
    if (Cache.TryGetValue(mask, out Entry? held))
      return held;
    return
      Shape.TryGet(api, PathOf(mask)) is { } shape && Parse(shape) is { } entry
      ? Cache.GetOrAdd(mask, entry)
      : null;
  }

  /// <summary>Reads the boxes of each level element the surface file names from <paramref name="shape"/>;
  /// <c>null</c> when one is missing or has no box.</summary>
  public static Entry? Parse(Shape shape) {
    IReadOnlyList<string> steps = Steps;
    var levels = new Cuboidf[steps.Count][];
    var sides = new int[steps.Count][];
    for (int k = 1; k <= steps.Count; k++) {
      string name = steps[k - 1].Replace("/*", "");
      ShapeElement? level = shape.Elements?.FirstOrDefault(e => e.Name == name);
      if (level?.Children is not { Length: > 0 } children)
        return null;
      levels[k - 1] =
      [
        .. children.Select(c => new Cuboidf(
          (float)c.From[0],
          (float)c.From[1],
          (float)c.From[2],
          (float)c.To[0],
          (float)c.To[1],
          (float)c.To[2]
        )),
      ];
      sides[k - 1] = [.. children.Select(SidesOf)];
    }
    return new Entry(shape, levels, sides);
  }

  private const int Grid = 4;

  private static readonly ConditionalWeakTable<
    Entry,
    (float Floor, float Wall, float Height)[]
  > Footprints = new();

  /// <summary>Surface over volume (1 per voxel) of the metal a mask's shape draws at fill <paramref name="level"/>: the
  /// level's footprint as floor and metal line, the footprint's outline as wall, and the level's top as the depth. The
  /// metal cools as the drawn slab does, whatever units it holds. An outline edge on the cell's border faces a neighbouring
  /// puddle and is no wall.</summary>
  /// <param name="entry">The shape of the puddle's neighbour mask.</param>
  /// <param name="level">The fill level, 1 to <see cref="LevelCount"/>.</param>
  public static float SurfaceOverVolume(Entry entry, int level) {
    (float floor, float wall, float height) = Footprints.GetValue(
      entry,
      MeasureFootprints
    )[level - 1];
    return MoltenCooling.OpenVessel(
      height * floor * MoltenCooling.UnitsPerVoxel,
      floor,
      wall
    );
  }

  private static (float Floor, float Wall, float Height)[] MeasureFootprints(
    Entry entry
  ) {
    var result = new (float, float, float)[entry.Levels.Length];
    int size = 16 * Grid;
    for (int k = 0; k < result.Length; k++) {
      var covered = new bool[size, size];
      foreach (Cuboidf box in entry.Levels[k])
        for (
          int x = (int)MathF.Round(box.X1 * Grid);
          x < (int)MathF.Round(box.X2 * Grid);
          x++
        )
          for (
            int z = (int)MathF.Round(box.Z1 * Grid);
            z < (int)MathF.Round(box.Z2 * Grid);
            z++
          )
            covered[x, z] = true;
      int cells = 0;
      int edges = 0;
      for (int x = 0; x < size; x++)
        for (int z = 0; z < size; z++) {
          if (!covered[x, z])
            continue;
          cells++;
          if (x > 0 && !covered[x - 1, z])
            edges++;
          if (x < size - 1 && !covered[x + 1, z])
            edges++;
          if (z > 0 && !covered[x, z - 1])
            edges++;
          if (z < size - 1 && !covered[x, z + 1])
            edges++;
        }
      result[k] = (
        cells / (float)(Grid * Grid),
        edges / (float)Grid,
        entry.Levels[k].Max(b => b.Y2)
      );
    }
    return result;
  }

  /// <summary>The bounding box, in block units, of the boxes <paramref name="boxes"/> cover.</summary>
  public static Cuboidf Bounds(Cuboidf[] boxes) =>
    new(
      boxes.Min(b => b.X1) / 16f,
      boxes.Min(b => b.Y1) / 16f,
      boxes.Min(b => b.Z1) / 16f,
      boxes.Max(b => b.X2) / 16f,
      boxes.Max(b => b.Y2) / 16f,
      boxes.Max(b => b.Z2) / 16f
    );

  private static int SidesOf(ShapeElement element) {
    int sides = 0;
    for (int i = 0; i < BlockFacing.HORIZONTALS.Length; i++)
      if (element.FacesResolved?[BlockFacing.HORIZONTALS[i].Index] != null)
        sides |= 1 << i;
    return sides;
  }
}
