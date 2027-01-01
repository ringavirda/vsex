using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.BlastFurnace;

/// <summary>The courses of the cold blast furnace: at each height above its hearth part, the cells its layout
/// draws there, part cells and pass-throughs included. A brick beside them is no part of the course.</summary>
internal static class ColdBlastCourse {
  private static readonly HashSet<(int X, int Y, int Z)>[] Turned = Turns();

  // Every offset the layout draws at any turn, nearest first.
  private static readonly (int X, int Y, int Z)[] Offsets =
  [
    .. Turned
      .SelectMany(t => t)
      .Distinct()
      .OrderBy(o => o.Y)
      .ThenBy(o => o.X * o.X + o.Z * o.Z),
  ];

  /// <summary>How many courses the layout draws, from the principal's height up.</summary>
  internal static readonly int Heights = Offsets.Max(o => o.Y) + 1;

  /// <summary>The cells of one course of a furnace, whatever stands in them.</summary>
  /// <param name="hearth">The hearth part's principal cell.</param>
  /// <param name="angle">The hearth's turn in degrees: 0, 90, 180 or 270.</param>
  /// <param name="height">The course's cells above the principal.</param>
  public static List<BlockPos> Cells(BlockPos hearth, int angle, int height) =>
    [
      .. Turned[angle / 90]
        .Where(o => o.Y == height)
        .Select(o => hearth.AddCopy(o.X, o.Y, o.Z)),
    ];

  /// <summary>The course of the nearest hearth whose layout holds <paramref name="cell"/>.</summary>
  /// <returns>The cells of that course, see <see cref="Cells"/>; null when no hearth's layout holds the
  /// cell.</returns>
  public static List<BlockPos>? At(IBlockAccessor blocks, BlockPos cell) {
    foreach ((int X, int Y, int Z) offset in Offsets) {
      BlockPos hearth = cell.AddCopy(-offset.X, -offset.Y, -offset.Z);
      if (blocks.GetBlock(hearth) is not BlockColdBlastHearth block)
        continue;
      int angle = ExOrientation.AngleFromSide(block.Variant["side"]);
      if (Turned[angle / 90].Contains(offset))
        return Cells(hearth, angle, offset.Y);
    }
    return null;
  }

  private static HashSet<(int X, int Y, int Z)>[] Turns() {
    var attributes = (JObject)
      ExBlockDef
        .Create("iiex", "layoutprobe")
        .MultiblockLayout(ColdBlastFurnaceLayout.Draw)
        .ToJson()["attributes"]!;
    BlockPos[] drawn =
    [
      .. attributes["multiblockStructure"]!["offsets"]!.Select(
        o => new BlockPos((int)o["x"]!, (int)o["y"]!, (int)o["z"]!)
      ),
    ];
    return
    [
      .. Enumerable
        .Range(0, 4)
        .Select(turn =>
          drawn
            .Select(d =>
              ExOrientation.GlobalPos(
                new BlockPos(0, 0, 0),
                d.X,
                d.Y,
                d.Z,
                turn * 90
              )
            )
            .Select(p => (p.X, p.Y, p.Z))
            .ToHashSet()
        ),
    ];
  }
}
