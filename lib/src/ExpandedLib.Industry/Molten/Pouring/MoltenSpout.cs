using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Molten;

/// <summary>Where a block's pour leaves its lip and where it lands, read from the block's <c>moltenSpout</c> attribute.
/// Every number is in voxels (1/16 block) of the shape's own frame, before the block's rotation.</summary>
/// <param name="Lip">Centre of the spout's opening, where the stream starts.</param>
/// <param name="Landing">Height of the stream's bottom face; may be negative for a receiver in the cell below.</param>
/// <param name="Width">The opening's extent along x; the stream necks from it to 1 voxel.</param>
/// <param name="Depth">The opening's extent along z; the stream necks from it to 1 voxel.</param>
/// <param name="Hole">Centre of the trough floor where it leaves the tap-hole, on the line to the lip; the molten
/// surface of a pour spreads from it to the stream's far face. Null for a spout with no trough drawn under it.</param>
public sealed record MoltenSpout(
  Vec3f Lip,
  float Landing,
  float Width,
  float Depth,
  Vec3f? Hole = null
) {
  /// <summary>The block attribute that declares a spout.</summary>
  public const string AttributeKey = "moltenSpout";

  /// <summary>Reads <paramref name="block"/>'s declaration.</summary>
  /// <returns>Null when the block declares none or its <c>lip</c> is not three numbers.</returns>
  public static MoltenSpout? Of(Block? block) {
    var node = block?.Attributes?[AttributeKey];
    if (node == null || !node.Exists)
      return null;

    float[]? lip = node["lip"].AsArray<float>();
    if (lip == null || lip.Length != 3)
      return null;

    return new MoltenSpout(
      new Vec3f(lip[0], lip[1], lip[2]),
      node["landing"].AsFloat(),
      node["width"].AsFloat(1.5f),
      node["depth"].AsFloat(1f),
      node["hole"].AsArray<float>() is { Length: 3 } hole
        ? new Vec3f(hole[0], hole[1], hole[2])
        : null
    );
  }

  /// <summary>Voxels the pour's molten surface stands over the stream's top face, so the two never share a plane.</summary>
  public const float SurfaceLift = 0.03f;

  /// <summary>Height in voxels of the pour's molten surface: the lip's, lifted by <see cref="SurfaceLift"/>.</summary>
  public float SurfaceY => Lip.Y + SurfaceLift;

  /// <summary>The molten surface a pour lays on its trough: from the hole along z to the stream's far face, which is
  /// half the <see cref="Depth"/> past the lip, as wide as the stream, at <see cref="SurfaceY"/>, in voxels of the
  /// shape's frame before the block's rotation. A hole level with the lip in z and off it in x lays the surface along
  /// x instead, to half the <see cref="Width"/> past the lip, as deep as the stream.</summary>
  /// <returns>Null when the spout names no <see cref="Hole"/>.</returns>
  public Cuboidf? SurfaceBox {
    get {
      if (Hole is not { } hole)
        return null;
      if (hole.Z == Lip.Z && hole.X != Lip.X) {
        float farX = Lip.X + (hole.X <= Lip.X ? Width : -Width) / 2f;
        return new Cuboidf(
          Math.Min(hole.X, farX),
          hole.Y,
          Lip.Z - Depth / 2f,
          Math.Max(hole.X, farX),
          SurfaceY,
          Lip.Z + Depth / 2f
        );
      }
      float far = Lip.Z + (hole.Z <= Lip.Z ? Depth : -Depth) / 2f;
      return new Cuboidf(
        Lip.X - Width / 2f,
        hole.Y,
        Math.Min(hole.Z, far),
        Lip.X + Width / 2f,
        SurfaceY,
        Math.Max(hole.Z, far)
      );
    }
  }
}
