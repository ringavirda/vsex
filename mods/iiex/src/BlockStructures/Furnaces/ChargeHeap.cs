using System;
using System.Collections.Generic;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using IronIndustryExpanded.BlockStructures.OreProcessing.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>
/// A tank's load drawn on the surface under it as a heap in the bed form of its stock
/// (<see cref="BeddingGeometry"/>), its height in <see cref="Steps"/> levels. Positions are vx; the heap frame
/// has its origin at the surface's low end, x across, z up the slope and y above the top face.
/// </summary>
public static class ChargeHeap {
  /// <summary>Where a heap lies, in the shape space of the block that draws it.</summary>
  /// <param name="Width">The surface's width across, in vx.</param>
  /// <param name="Length">The surface's length up its slope, in vx.</param>
  /// <param name="X">The x of the west edge.</param>
  /// <param name="TopY">The y of the top face at the pivot.</param>
  /// <param name="LowZ">The z of the low end before the tilt.</param>
  /// <param name="PivotZ">The z of the pivot the tilt turns about.</param>
  /// <param name="TiltX">The tilt about the x axis through the pivot, in degrees; 0 for a level surface.</param>
  public readonly record struct Surface(
    double Width,
    double Length,
    double X,
    double TopY,
    double LowZ,
    double PivotZ,
    float TiltX
  );

  /// <summary>The sloped charge plate of a tunnel head, in the shape of the cold blast and cupola tops.</summary>
  public static readonly Surface Plate = new(
    10,
    16.9,
    3,
    9.8415,
    -1.2867,
    15.6173,
    -22.5f
  );

  /// <summary>The floor of the top hopper's funnel, its 6 x 6 throat.</summary>
  public static readonly Surface Funnel = new(6, 6, 5, 1, 5, 11, 0f);

  /// <summary>The number of heap heights; the mesh changes only when the step does.</summary>
  public const int Steps = 6;

  /// <summary>The share of a heap's height the slope's run adds to its depth, in vx per vx.</summary>
  private const double DepthPerHeight = 4.3;

  private const double MinHeight = 1;
  private const double MaxHeight = 4;
  private const double Edge = 0.5;
  private const double BedToeZ = BeddingGeometry.FrontToeZ;

  /// <summary>The step a tank of <paramref name="count"/> items in <paramref name="capacity"/> draws at.</summary>
  /// <returns>0 for an empty tank, else 1 to <see cref="Steps"/>; <see cref="Steps"/> at capacity.</returns>
  public static int StepOf(int count, int capacity) {
    if (count <= 0)
      return 0;
    double filled = Math.Clamp((count - 1.0) / Math.Max(1, capacity - 1), 0, 1);
    return 1 + (int)Math.Round((Steps - 1) * filled);
  }

  /// <summary>The heap's height in vx at <paramref name="step"/>, 1 vx at the first to 4 vx at the last.</summary>
  public static double HeightOf(int step) =>
    MinHeight
    + (MaxHeight - MinHeight) * (Math.Clamp(step, 1, Steps) - 1) / (Steps - 1);

  /// <summary>The heap's depth up <paramref name="surface"/> in vx at <paramref name="step"/>, at most its length.</summary>
  public static double DepthOf(int step, Surface surface) =>
    Math.Min(surface.Length, HeightOf(step) * DepthPerHeight);

  /// <summary>The role a tank's stock is drawn as: fuel as kiln fuel, burden as burden, kiln charge as kiln charge,
  /// every other charge as lumps.</summary>
  public static BedRole RoleOf(ItemStack stack) =>
    BlockEntityFurnaceCore.IsFuelStack(stack) ? BedRole.KilnFuel
    : Burden.Is(stack) ? BedRole.Burden
    : KilnCharge.Is(stack) ? BedRole.KilnCharge
    : BedRole.Lump;

  /// <summary>Whether the stock draws as separate pieces (lumps, bits, bars) rather than a surface; such a heap
  /// spreads over the whole surface length at every step.</summary>
  public static bool IsLoose(string code, BedRole role) =>
    BeddingGeometry.FormOf(new BedLayer(code, 1, role))
      is BedForm.Lumps
        or BedForm.Bits
        or BedForm.Bars;

  /// <summary>The heap's pieces in the heap frame: the bed form of the stock's group cut to the surface's width and
  /// the heap's depth, its slope toward the surface's high end. Empty at step 0.</summary>
  /// <param name="code">The stock's item code.</param>
  /// <param name="role">The stock's role, which picks the form.</param>
  /// <param name="step">The height step, 0 to <see cref="Steps"/>.</param>
  /// <param name="seed">Seeds the pieces' place and yaw.</param>
  /// <param name="surface">The surface the heap lies on.</param>
  public static IReadOnlyList<BeddingGeometry.BedPiece> Pieces(
    string code,
    BedRole role,
    int step,
    int seed,
    Surface surface
  ) {
    if (step <= 0)
      return [];
    double height = HeightOf(step);
    bool loose = IsLoose(code, role);
    double depth = loose ? surface.Length : DepthOf(step, surface);
    var bed = new BeddingBed();
    bed.Lay(
      code,
      role,
      (int)Math.Ceiling(height * BeddingGeometry.ItemsPerVoxel),
      1f,
      1f
    );

    double back = BedToeZ - depth;
    var pieces = new List<BeddingGeometry.BedPiece>();
    foreach (var piece in BeddingGeometry.Pieces(bed, seed)) {
      double midX = (piece.X0 + piece.X1) / 2;
      double midZ = (piece.Z0 + piece.Z1) / 2;
      double halfX = (piece.X1 - piece.X0) / 2;
      double halfZ = (piece.Z1 - piece.Z0) / 2;
      double x0 = piece.X0;
      double x1 = piece.X1;
      double z0 = piece.Z0;
      double z1 = piece.Z1;
      if (piece.RotateY != 0) {
        double reach = Math.Sqrt(halfX * halfX + halfZ * halfZ);
        if (
          reach * 2 > surface.Width
          || reach * 2 > depth
          || midX < 0
          || midX > surface.Width
          || midZ < back
          || midZ > BedToeZ
        )
          continue;
        double shiftX = Math.Clamp(midX, reach, surface.Width - reach) - midX;
        double shiftBack =
          Math.Clamp(midZ, back + reach, BedToeZ - reach) - midZ;
        x0 += shiftX;
        x1 += shiftX;
        z0 += shiftBack;
        z1 += shiftBack;
      } else {
        x0 = Math.Max(x0, 0);
        x1 = Math.Min(x1, surface.Width);
        z0 = Math.Max(z0, back);
        z1 = Math.Min(z1, BedToeZ);
        if (x1 - x0 < Edge || z1 - z0 < Edge)
          continue;
      }
      if (x1 <= 0 || x0 >= surface.Width || z1 <= back || z0 >= BedToeZ)
        continue;
      double shiftZ = depth - BedToeZ;
      pieces.Add(
        piece with {
          Cx = 0,
          Cz = 0,
          X0 = x0,
          X1 = x1,
          Y0 = piece.Y0 - 2,
          Y1 = piece.Y1 - 2,
          Z0 = z0 + shiftZ,
          Z1 = z1 + shiftZ,
          Flank = true,
        }
      );
    }
    return pieces;
  }

  /// <summary>The pieces as shape elements in the surface's shape space, before its tilt.</summary>
  /// <param name="pieces">Pieces from <see cref="Pieces"/>.</param>
  /// <param name="code">The stock's item code, the one layer they draw.</param>
  /// <param name="role">The stock's role.</param>
  /// <param name="textures">The atlas position of each code drawn; a code without one draws no faces.</param>
  /// <param name="surface">The surface the pieces lie on.</param>
  public static ShapeElement[] Elements(
    IReadOnlyList<BeddingGeometry.BedPiece> pieces,
    string code,
    BedRole role,
    Dictionary<string, TextureAtlasPosition> textures,
    Surface surface
  ) {
    BedLayer[] layers = [new BedLayer(code, 1, role)];
    var elements = new List<ShapeElement>();
    foreach (var piece in pieces) {
      ShapeElement e = BlockEntityBeddingFloor.Element(piece, layers, textures);
      if (!e.HasFaces())
        continue;
      Shift(e.From, surface);
      Shift(e.To, surface);
      if (e.RotationOrigin != null)
        Shift(e.RotationOrigin, surface);
      elements.Add(e);
    }
    return [.. elements];
  }

  private static void Shift(double[] v, Surface surface) {
    v[0] += surface.X;
    v[1] += surface.TopY;
    v[2] += surface.LowZ;
  }
}
