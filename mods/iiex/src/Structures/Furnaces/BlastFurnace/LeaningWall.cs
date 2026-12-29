using System;
using System.Collections.Frozen;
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
/// lean, one register a game side, by world position and dimension. Claims are written under a lock, and each
/// write swaps in a new immutable snapshot, so <see cref="At"/> takes no lock and is safe on the tesselation
/// thread.</summary>
internal static class LeaningWall {
  /// <summary>The lowest course that leans, over the hearth part's principal.</summary>
  public const int FirstCourse = 4;

  private const int LastCourse = 8;

  private static readonly Lazy<(Vec3i At, BlockFacing[] Outward)[]> Drawn = new(
    Places
  );

  private static readonly object Gate = new();

  /// <summary>The cells over the second leaning course's ring, as offsets from the principal of a north-facing
  /// hearth part: the ledges weather snow would lie on.</summary>
  public static IEnumerable<Vec3i> Ledges =>
    Drawn
      .Value.Where(p => p.At.Y == FirstCourse + 1)
      .Select(p => new Vec3i(p.At.X, p.At.Y + 1, p.At.Z));

  private static readonly Dictionary<
    (EnumAppSide Side, int X, int Y, int Z),
    int
  > Claims = [];

  private static volatile FrozenDictionary<
    (EnumAppSide Side, int X, int Y, int Z),
    LeaningPlace?
  > _places = FrozenDictionary<
    (EnumAppSide Side, int X, int Y, int Z),
    LeaningPlace?
  >.Empty;

  /// <summary>Claims the leaning places of the furnace on the hearth part at <paramref name="hearth"/> on
  /// <paramref name="api"/>'s side, replacing that hearth's earlier claim. On the client the places are marked for
  /// a redraw.</summary>
  /// <param name="angle">The structure's turn in degrees, a quarter turn.</param>
  public static void Claim(ICoreAPI api, BlockPos hearth, int angle) {
    lock (Gate) {
      Claims[Key(api.Side, hearth)] = angle;
      Publish();
    }
    Redraw(api, hearth, angle);
  }

  /// <summary>Lets go of the places claimed by the hearth part at <paramref name="hearth"/> on
  /// <paramref name="api"/>'s side and, on the client, marks them for a redraw. Does nothing for a hearth that
  /// claimed none.</summary>
  public static void Release(ICoreAPI api, BlockPos hearth) {
    int angle;
    lock (Gate) {
      if (!Claims.Remove(Key(api.Side, hearth), out angle))
        return;
      Publish();
    }
    Redraw(api, hearth, angle);
  }

  /// <summary>The leaning place at <paramref name="pos"/> on <paramref name="side"/>.</summary>
  /// <returns>Null where no hearth claims the cell, or where more than one does.</returns>
  public static LeaningPlace? At(EnumAppSide side, BlockPos pos) =>
    _places.GetValueOrDefault(Key(side, pos));

  /// <summary>Drops every claim of <paramref name="side"/>.</summary>
  public static void Clear(EnumAppSide side) {
    lock (Gate) {
      foreach (var key in Claims.Keys.Where(k => k.Side == side).ToList())
        Claims.Remove(key);
      Publish();
    }
  }

  private static (EnumAppSide Side, int X, int Y, int Z) Key(
    EnumAppSide side,
    BlockPos pos
  ) => (side, pos.X, pos.InternalY, pos.Z);

  private static void Publish() {
    var places =
      new Dictionary<(EnumAppSide Side, int X, int Y, int Z), LeaningPlace?>();
    foreach (((EnumAppSide side, int x, int y, int z), int angle) in Claims)
      foreach ((Vec3i at, BlockFacing[] outward) in Drawn.Value) {
        Vec3i turned = ExOrientation.RotateOffset(at, angle);
        var key = (side, x + turned.X, y + turned.Y, z + turned.Z);
        places[key] = places.ContainsKey(key)
          ? null
          : new LeaningPlace(
            at.Y - FirstCourse,
            [.. outward.Select(f => ExOrientation.RotateFacing(f, angle))]
          );
      }
    _places = places.ToFrozenDictionary();
  }

  private static void Redraw(ICoreAPI api, BlockPos hearth, int angle) {
    if (api.Side != EnumAppSide.Client)
      return;
    foreach ((Vec3i at, _) in Drawn.Value) {
      Vec3i turned = ExOrientation.RotateOffset(at, angle);
      api.World.BlockAccessor.MarkBlockDirty(
        hearth.AddCopy(turned.X, turned.Y, turned.Z)
      );
    }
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
