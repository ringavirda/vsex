using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Structures;

/// <summary>The cells an outline tints round a footprint cell whose tint the part's own drawing hides.</summary>
internal static class BuriedCells {
  // Points tested along each edge of a side face.
  private const int Samples = 8;

  // Blocks a drawing must reach into a cell to count there.
  private const float Least = 0.01f;

  /// <summary>The cells beside the buried cells of <paramref name="part"/> that its shape draws into. A cell is
  /// buried when no other cell of the footprint stands at its four sides and the shape stands in front of every
  /// side face within one block. The whole shape is read, the groups the block hides now included.</summary>
  /// <param name="api">The API the shape is loaded through.</param>
  /// <param name="part">The part's block; a host that is no <see cref="Block"/> has none.</param>
  /// <returns>Offsets from the principal in the north frame of the filler offsets, each once and none in the
  /// footprint; empty when no cell is buried or the shape is absent.</returns>
  internal static IReadOnlyList<Vec3i> Round(ICoreAPI api, IFillerHost part) {
    HashSet<(int X, int Y, int Z)> own =
    [
      (0, 0, 0),
      .. StructureFillers
        .Offsets(part.FillerOffsets)
        .Select(o => (o.Offset.X, o.Offset.Y, o.Offset.Z)),
    ];
    List<(int X, int Y, int Z)> lone =
    [
      .. own.Where(c =>
        BlockFacing.HORIZONTALS.All(f =>
          !own.Contains((c.X + f.Normali.X, c.Y, c.Z + f.Normali.Z))
        )
      ),
    ];
    if (
      lone.Count == 0
      || part is not Block { Shape.Base: not null } block
      || ExMeshCache.SharedShape(api, ExMeshCache.ShapePathOf(block))
        is not { } shape
    )
      return [];

    List<Cuboidf> drawn = Drawn(
      shape,
      (int)block.Shape.rotateY - part.StructureAngle
    );
    var round = new HashSet<(int X, int Y, int Z)>();
    foreach (var cell in lone.Where(c => Buried(c, drawn)))
      for (int dx = -1; dx <= 1; dx++)
        for (int dz = -1; dz <= 1; dz++) {
          var beside = (cell.X + dx, cell.Y, cell.Z + dz);
          if (!own.Contains(beside) && drawn.Any(b => ReachesInto(b, beside)))
            round.Add(beside);
        }
    return [.. round.Select(c => new Vec3i(c.X, c.Y, c.Z))];
  }

  private static bool Buried((int X, int Y, int Z) cell, List<Cuboidf> drawn) =>
    BlockFacing.HORIZONTALS.All(face => {
      var beside = (cell.X + face.Normali.X, cell.Y, cell.Z + face.Normali.Z);
      List<Cuboidf> before = [.. drawn.Where(b => ReachesInto(b, beside))];
      bool alongX = face.Axis == EnumAxis.Z;
      for (int i = 0; i < Samples; i++)
        for (int j = 0; j < Samples; j++) {
          float along = (alongX ? cell.X : cell.Z) + (i + 0.5f) / Samples;
          float up = cell.Y + (j + 0.5f) / Samples;
          if (
            !before.Any(b =>
              up >= b.Y1
              && up <= b.Y2
              && along >= (alongX ? b.X1 : b.Z1)
              && along <= (alongX ? b.X2 : b.Z2)
            )
          )
            return false;
        }
      return true;
    });

  private static bool ReachesInto(Cuboidf box, (int X, int Y, int Z) cell) =>
    box.X2 > cell.X + Least
    && box.X1 < cell.X + 1 - Least
    && box.Y2 > cell.Y + Least
    && box.Y1 < cell.Y + 1 - Least
    && box.Z2 > cell.Z + Least
    && box.Z1 < cell.Z + 1 - Least;

  // The box round every element with a face, in blocks from the principal's corner, the shape turned by angle.
  private static List<Cuboidf> Drawn(Shape shape, int angle) {
    var boxes = new List<Cuboidf>();
    void Walk(ShapeElement[]? elements, float[] parent) {
      foreach (ShapeElement element in elements ?? []) {
        float[] at = Mat4f.Mul(
          Mat4f.Create(),
          parent,
          element.GetLocalTransformMatrix(0)
        );
        if (
          element.FacesResolved?.Any(f => f != null) == true
          && element is { From: not null, To: not null }
        )
          boxes.Add(BoxOf(element, at));
        Walk(element.Children, at);
      }
    }
    Walk(shape.Elements, Mat4f.Create());
    return [.. ExOrientation.RotateBoxes([.. boxes], angle)];
  }

  private static Cuboidf BoxOf(ShapeElement element, float[] at) {
    var box = new Cuboidf(
      float.MaxValue,
      float.MaxValue,
      float.MaxValue,
      float.MinValue,
      float.MinValue,
      float.MinValue
    );
    for (int corner = 0; corner < 8; corner++) {
      float[] p = Mat4f.MulWithVec4(
        at,
        [
          (corner & 1) * (float)(element.To![0] - element.From![0]) / 16f,
          (corner >> 1 & 1) * (float)(element.To[1] - element.From[1]) / 16f,
          (corner >> 2) * (float)(element.To[2] - element.From[2]) / 16f,
          1f,
        ]
      );
      box.X1 = System.MathF.Min(box.X1, p[0]);
      box.Y1 = System.MathF.Min(box.Y1, p[1]);
      box.Z1 = System.MathF.Min(box.Z1, p[2]);
      box.X2 = System.MathF.Max(box.X2, p[0]);
      box.Y2 = System.MathF.Max(box.Y2, p[1]);
      box.Z2 = System.MathF.Max(box.Z2, p[2]);
    }
    return box;
  }
}
