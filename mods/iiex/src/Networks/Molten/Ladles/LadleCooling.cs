using System;
using ExpandedLib.Industry.Molten;

namespace IronIndustryExpanded.Networks.Molten.Ladles;

/// <summary>
/// The cooling rate of a ladle's bath, from the bath's surface over volume (<see cref="MoltenCooling"/>): the shank ladle's
/// round tapered pot and the static ladle's 16-sided vessel, each filled to the depth its units give. A cover multiplies
/// the rate by <c>IiexConfig.LadleCoverCooldownFactor</c>.
/// </summary>
public static class LadleCooling {
  /// <summary>Radius, in voxels, of the shank ladle bowl's bottom.</summary>
  public const float BowlBottomRadius = 3.5f;

  /// <summary>Radius, in voxels, of the shank ladle bowl's top.</summary>
  public const float BowlTopRadius = 4f;

  /// <summary>Depth, in voxels, of the shank ladle bowl.</summary>
  public const float BowlDepth = 8f;

  /// <summary>Floor area, in voxel^2, of the static ladle's bath: a 16-gon 32 across the flats.</summary>
  public const float BathFloorArea = 16f * 16f * 16f * 0.19891237f;

  /// <summary>Perimeter, in voxels, of the static ladle's bath floor.</summary>
  public const float BathPerimeter = 16f * 2f * 16f * 0.19891237f;

  /// <summary>Surface over volume (1 per voxel) of <paramref name="units"/> of metal in the shank ladle's bowl: its floor,
  /// the wetted wall and the metal line. Units past what the bowl holds read as the brimful bowl; at most 0 reads as
  /// the same.</summary>
  public static float BowlSurfaceOverVolume(int units) {
    float volume = Math.Clamp(
      units / MoltenCooling.UnitsPerVoxel,
      1e-3f,
      BowlVolumeAt(BowlDepth)
    );
    float low = 0f;
    float high = BowlDepth;
    for (int i = 0; i < 40; i++) {
      float mid = (low + high) / 2f;
      if (BowlVolumeAt(mid) < volume)
        low = mid;
      else
        high = mid;
    }
    float depth = (low + high) / 2f;
    float top = RadiusAt(depth);
    float slant = MathF.Sqrt(
      depth * depth + (top - BowlBottomRadius) * (top - BowlBottomRadius)
    );
    float area =
      MathF.PI * BowlBottomRadius * BowlBottomRadius
      + MathF.PI * (BowlBottomRadius + top) * slant
      + MathF.PI * top * top;
    return area / volume;
  }

  /// <summary>Surface over volume (1 per voxel) of <paramref name="units"/> of metal in the static ladle's bath; an
  /// empty bath reads as the full one.</summary>
  public static float BathSurfaceOverVolume(int units, int capacity) =>
    MoltenCooling.OpenVessel(
      units > 0 ? Math.Min(units, capacity) : capacity,
      BathFloorArea,
      BathPerimeter
    );

  /// <summary>Cooling rate ( deg C per game hour) of <paramref name="units"/> in a shank ladle under
  /// <paramref name="cover"/>.</summary>
  /// <param name="units">Metal the bowl holds.</param>
  /// <param name="cover">The cover's fuel, or <c>null</c> for a bare bath (<see cref="LadleCover"/>).</param>
  public static float ShankRate(int units, string? cover) =>
    MoltenCooling.Rate(BowlSurfaceOverVolume(units)) * LadleCover.Factor(cover);

  /// <summary>Cooling rate ( deg C per game hour) of <paramref name="units"/> in the static ladle under
  /// <paramref name="cover"/>: the bath's depth rule, and never above <see cref="ShankRate"/> of the same units, up to
  /// what a shank ladle holds (<c>IiexConfig.ShankLadleMaxUnits</c>); a shallow bath would otherwise pass it.</summary>
  /// <param name="units">Metal the bath holds; at most 0 reads as the full bath.</param>
  /// <param name="cover">The cover's fuel, or <c>null</c> for a bare bath (<see cref="LadleCover"/>).</param>
  public static float BathRate(int units, string? cover) {
    float rate = MoltenCooling.Rate(
      BathSurfaceOverVolume(units, IiexValues.LadleCapacity)
    );
    if (units > 0)
      rate = Math.Min(
        rate,
        MoltenCooling.Rate(
          BowlSurfaceOverVolume(Math.Min(units, IiexValues.ShankLadleMaxUnits))
        )
      );
    return rate * LadleCover.Factor(cover);
  }

  private static float RadiusAt(float depth) =>
    BowlBottomRadius + (BowlTopRadius - BowlBottomRadius) * depth / BowlDepth;

  private static float BowlVolumeAt(float depth) =>
    MathF.PI
    * depth
    / 3f
    * (
      BowlBottomRadius * BowlBottomRadius
      + BowlBottomRadius * RadiusAt(depth)
      + RadiusAt(depth) * RadiusAt(depth)
    );
}
