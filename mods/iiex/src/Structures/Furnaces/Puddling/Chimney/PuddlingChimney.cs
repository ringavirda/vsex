using System;
using System.Collections.Generic;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;

/// <summary>The chimney over a puddling hearth, read from the blocks that stand.</summary>
internal static class PuddlingChimney {
  /// <summary>What a walk up the chimney found.</summary>
  /// <param name="Metres">Height of the stack in m; 0 when unfinished.</param>
  /// <param name="StackTop">The highest cell of the flue; null when unfinished.</param>
  /// <param name="Top">The principal of the chimney top; null when unfinished.</param>
  /// <param name="Missing">Every cell the chimney lacks, up to its top at the least height or the height that
  /// stands.</param>
  internal readonly record struct Reading(
    int Metres,
    BlockPos? StackTop,
    BlockPos? Top,
    IReadOnlyList<Lack> Missing
  );

  /// <summary>One cell the chimney lacks.</summary>
  /// <param name="At">The cell.</param>
  /// <param name="Wanted">A code of the block wanted there.</param>
  /// <param name="Reason">The line the missing-blocks list shows for it; null counts it by its block.</param>
  /// <param name="Unfinished">Whether the wanted block stands there with stages left to build.</param>
  internal readonly record struct Lack(
    BlockPos At,
    AssetLocation Wanted,
    string? Reason = null,
    bool Unfinished = false
  );

  private const int FootCourse = 3;

  /// <summary>The fewest courses over the foot a chimney stands with.</summary>
  internal const int MinCourses = 7;

  /// <summary>The most courses over the foot the lever and chain reach.</summary>
  internal const int MaxCourses = 14;

  // One past the last course, so that a chimney over the limit is seen.
  private const int ScanCourse = FootCourse + MaxCourses;
  private static readonly AssetLocation _ring = new(IiexCodes.PuddlingRing);
  private static readonly AssetLocation _openRing = new(
    IiexCodes.PuddlingRingOpen
  );
  private static readonly AssetLocation _flue = new(
    "*:@(flue-straight-(" + ChimneyBricks.Flue + ")-ud)"
  );

  private static readonly AssetLocation _flueWanted = new(
    "iiex:flue-straight-tier1-ud"
  );

  private static readonly (int X, int Z)[] _ringColumns =
  [
    (2, -2),
    (3, -2),
    (4, -2),
    (2, -1),
    (4, -1),
    (2, 0),
    (3, 0),
    (4, 0),
  ];

  /// <summary>Reads the chimney over the hearth at <paramref name="hearth"/>.</summary>
  /// <param name="blockAt">The block standing at a position.</param>
  /// <param name="hearth">The hearth's principal.</param>
  /// <param name="side">The hearth's <c>side</c> variant.</param>
  /// <param name="built">Whether the chimney top with its principal at a position has every stage built.</param>
  /// <param name="mirrored">Whether the hearth is of the mirrored hand.</param>
  /// <returns>What stands and every cell it lacks. The lowest ring course is the layout's: while it is not laid
  /// the chimney is unfinished and <see cref="Reading.Missing"/> leaves its cells out.</returns>
  internal static Reading Read(
    System.Func<BlockPos, Block> blockAt,
    BlockPos hearth,
    string side,
    System.Func<BlockPos, bool> built,
    bool mirrored = false
  ) {
    PuddlingFrame frame = new(ExOrientation.AngleFromSide(side), mirrored);

    BlockPos At(int x, int y, int z) => frame.At(hearth, new Vec3i(x, y, z));

    bool Course(AssetLocation ring, int y) =>
      Array.TrueForAll(
        _ringColumns,
        c => WildcardUtil.Match(ring, blockAt(At(c.X, y, c.Z)).Code)
      );

    const int lowest = FootCourse + MinCourses - 1;
    const int highest = FootCourse + MaxCourses - 1;

    int ringTop = FootCourse;
    for (int y = FootCourse + 1; y <= ScanCourse; y++)
      if (Course(_ring, y))
        ringTop = y;

    // The course under the highest top standing, else the highest flue block.
    int standing = FootCourse - 1;
    bool topped = false;
    for (int y = FootCourse; y <= ScanCourse + 1; y++) {
      Block block = blockAt(At(3, y, -1));
      if (block is BlockPuddlingTop) {
        topped = true;
        standing = y - 1;
      } else if (!topped && BlockBrickFlue.IsUpright(block)) {
        standing = y;
      }
    }
    int last = Math.Max(lowest, Math.Max(ringTop, standing));

    var missing = new List<Lack>();
    for (int y = FootCourse + 1; y <= ringTop; y++)
      foreach ((int x, int z) in _ringColumns) {
        Block block = blockAt(At(x, y, z));
        if (!WildcardUtil.Match(_ring, block.Code))
          missing.Add(
            new(
              At(x, y, z),
              _ring,
              block.Id == 0 ? null : Lang.Get(IiexLang.PuddlingNoringcourse)
            )
          );
      }

    for (int y = FootCourse; y <= Math.Min(last, highest); y++)
      if (FlueLack(y, y < ringTop, y <= standing) is { } lack)
        missing.Add(lack);

    BlockPos over = At(3, Math.Min(last, highest) + 1, -1);
    Block cap = blockAt(over);
    AssetLocation wantedTop = new($"iiex:furnace-puddlingtop-{side[0]}");
    if (last > highest)
      missing.Add(new(over, wantedTop, Lang.Get(IiexLang.PuddlingToohigh)));
    else if (cap is not BlockPuddlingTop || cap.Variant["side"] != side)
      missing.Add(new(over, wantedTop, Lang.Get(IiexLang.PuddlingNotop)));
    else if (!built(over))
      missing.Add(new(over, wantedTop, Unfinished: true));

    return missing.Count == 0 && Course(_ring, FootCourse)
      ? new(last, At(3, last, -1), over, missing)
      : new(0, null, null, missing);

    // The flue block course y wants; an open ring course wants one only at the ring's end.
    Lack? FlueLack(int y, bool underRing, bool underStanding) {
      BlockPos bore = At(3, y, -1);
      Block block = blockAt(bore);
      if (BlockBrickFlue.IsUpright(block))
        return WildcardUtil.Match(_flue, block.Code)
          ? null
          : new(bore, _flueWanted, Lang.Get(IiexLang.PuddlingFluebrick));
      if (block.Id == 0 && underRing && Course(_openRing, y))
        return null;
      // The layout names any other block in the lowest course's bore.
      if (block.Id != 0 && y == FootCourse)
        return null;
      return new(
        bore,
        _flueWanted,
        underStanding
          ? Lang.Get(IiexLang.PuddlingNoshaftflue, y - FootCourse + 1)
          : null
      );
    }
  }
}
