using System;
using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkEnergy.Blocks;

/// <summary>The selection and collision boxes of a fitted pulley or line gear, from the layout
/// <c>iiex:mpenergy/shaft-{fit}</c>. A layout is in the <c>ns</c> frame: its cell (0, 0, 0) is the shaft cell, the
/// others the ring about it. A fit is the block's <c>fit</c> variant, <c>pulley1</c> or <c>linegear21</c>.</summary>
internal static class ShaftFittings {
  /// <summary>Gives <paramref name="block"/> the boxes of its shaft cell, in the <c>ns</c> frame. A layout that is
  /// missing or fails its check is logged as an error, and the block keeps the boxes it has.</summary>
  /// <param name="api">The side the block loads on.</param>
  /// <param name="block">The variant of a fitted shaft.</param>
  /// <param name="fit">Its <c>fit</c> variant.</param>
  internal static void Apply(ICoreAPI api, Block block, string fit) {
    try {
      if (Layout(fit).TryGetValue((0, 0, 0), out CellBoxes? centre)) {
        block.CollisionBoxes = centre.Collision;
        block.SelectionBoxes = centre.Selection;
      }
    } catch (LayoutException ex) {
      api.Logger.Error("[iiex] " + ex.Message);
    }
  }

  /// <summary>The boxes of one ring cell of a fitting, turned to its orientation.</summary>
  /// <param name="fit"><c>pulley2</c> or <c>linegear21</c>; another has no ring.</param>
  /// <param name="orientation">The shaft's orientation, <c>ns</c>, <c>we</c> or <c>ud</c>.</param>
  /// <param name="offset">The ring cell's offset from the shaft cell, each component -1 to 1, not all 0.</param>
  /// <returns>Cell-local collision boxes, 0 to 1; empty for an offset the layout has no cell for, and for a layout
  /// that <see cref="Apply"/> logged.</returns>
  internal static Cuboidf[] Ring(string fit, string orientation, Vec3i offset) {
    (float rotX, float rotY) = orientation switch {
      "we" => (0f, 90f),
      "ud" => (90f, 0f),
      _ => (0f, 0f),
    };
    IReadOnlyDictionary<(int X, int Y, int Z), CellBoxes> cells;
    try {
      cells = Layout(fit);
    } catch (LayoutException) {
      return [];
    }
    Vec3d pivot = new(0.5, 0.5, 0.5);
    List<Cuboidf> boxes = [];
    foreach (((int X, int Y, int Z) at, CellBoxes cell) in cells)
      foreach (Cuboidf box in cell.Collision ?? []) {
        Cuboidf turned = box.OffsetCopy(at.X, at.Y, at.Z)
          .RotatedCopy(rotX, rotY, 0f, pivot);
        Vec3i into = new(
          (int)Math.Floor((turned.X1 + turned.X2) / 2),
          (int)Math.Floor((turned.Y1 + turned.Y2) / 2),
          (int)Math.Floor((turned.Z1 + turned.Z2) / 2)
        );
        if (into.Equals(offset))
          boxes.Add(turned.OffsetCopy(-into.X, -into.Y, -into.Z));
      }
    return [.. boxes];
  }

  private static IReadOnlyDictionary<(int X, int Y, int Z), CellBoxes> Layout(
    string fit
  ) => BlockLayouts.ReadFile($"iiex:mpenergy/shaft-{fit}").ToCellBoxes();
}
