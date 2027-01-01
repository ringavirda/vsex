using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.BlastFurnace;

/// <summary>A cell of a cold blast furnace's wall that leans.</summary>
/// <param name="Course">0 to 4, counted up from <see cref="LeaningWall.FirstCourse"/>.</param>
/// <param name="Outward">The horizontal sides of the cell that face out of the furnace.</param>
internal sealed record LeaningPlace(
  int Course,
  IReadOnlyList<BlockFacing> Outward
);

/// <summary>The register of leaning places: a cold blast furnace's hearth part claims the cells of its wall that
/// lean. <see cref="At"/> takes no lock and is safe on the tesselation thread.</summary>
internal static class LeaningWall {
  /// <summary>The lowest course that leans, over the hearth part's principal.</summary>
  public const int FirstCourse = 4;

  private const int LastCourse = 8;

  private static readonly Lazy<(Vec3i At, BlockFacing[] Outward)[]> Drawn = new(
    Places
  );

  private static readonly HearthClaims<LeaningPlace> Claims = new();

  /// <summary>The cells over the second leaning course's ring, as offsets from the principal of a north-facing
  /// hearth part: the ledges weather snow would lie on.</summary>
  public static IEnumerable<Vec3i> Ledges =>
    Drawn
      .Value.Where(p => p.At.Y == FirstCourse + 1)
      .Select(p => new Vec3i(p.At.X, p.At.Y + 1, p.At.Z));

  /// <summary>Claims the leaning places of the furnace on the hearth part at <paramref name="hearth"/> on
  /// <paramref name="api"/>'s side, replacing that hearth's earlier claim. On the client the places are marked for
  /// a redraw.</summary>
  /// <param name="angle">The structure's turn in degrees, a quarter turn.</param>
  public static void Claim(ICoreAPI api, BlockPos hearth, int angle) {
    (Vec3i At, LeaningPlace Place)[] places =
    [
      .. Drawn.Value.Select(p =>
        (
          ExOrientation.RotateOffset(p.At, angle),
          new LeaningPlace(
            p.At.Y - FirstCourse,
            [.. p.Outward.Select(f => ExOrientation.RotateFacing(f, angle))]
          )
        )
      ),
    ];
    Claims.Claim(api.Side, hearth, places);
    Redraw(api, hearth, places.Select(p => p.At));
  }

  /// <summary>Lets go of the places claimed by the hearth part at <paramref name="hearth"/> on
  /// <paramref name="api"/>'s side and, on the client, marks them for a redraw. Does nothing for a hearth that
  /// claimed none.</summary>
  public static void Release(ICoreAPI api, BlockPos hearth) =>
    Redraw(api, hearth, Claims.Release(api.Side, hearth));

  /// <summary>The leaning place at <paramref name="pos"/> on <paramref name="side"/>.</summary>
  /// <returns>Null where no hearth claims the cell, or where more than one does.</returns>
  public static LeaningPlace? At(EnumAppSide side, BlockPos pos) =>
    Claims.At(side, pos).ToArray() is [var only] ? only : null;

  /// <summary>Drops every claim of <paramref name="side"/>.</summary>
  public static void Clear(EnumAppSide side) => Claims.Clear(side);

  private static void Redraw(
    ICoreAPI api,
    BlockPos hearth,
    IEnumerable<Vec3i> places
  ) {
    if (api.Side != EnumAppSide.Client)
      return;
    foreach (Vec3i at in places)
      api.World.BlockAccessor.MarkBlockDirty(hearth.AddCopy(at.X, at.Y, at.Z));
  }

  // The cells of the north-facing layout on the leaning courses with a side the layout does not reach at
  // their height.
  private static (Vec3i At, BlockFacing[] Outward)[] Places() {
    var attributes = ExBlockDef
      .Create("iiex", "layoutprobe")
      .MultiblockLayout(ColdBlastFurnaceLayout.Draw)
      .ToJson()["attributes"]!;
    HashSet<(int X, int Y, int Z)> cells =
    [
      .. attributes["multiblockStructure"]!["offsets"]!.Select(o =>
        ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!)
      ),
    ];
    return
    [
      .. from cell in cells
      where cell.Y is >= FirstCourse and <= LastCourse
      let outward = BlockFacing
        .HORIZONTALS.Where(f =>
          !cells.Contains((cell.X + f.Normali.X, cell.Y, cell.Z + f.Normali.Z))
        )
        .ToArray()
      where outward.Length > 0
      select (new Vec3i(cell.X, cell.Y, cell.Z), outward),
    ];
  }
}
