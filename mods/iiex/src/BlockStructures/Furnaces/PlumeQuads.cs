using System;
using ExpandedLib.Industry.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>Flame and smoke quads spawn small and many: a quad is capped at <see cref="ExParticles.MaxPlumeQuadSize"/>
/// and the quantity grows by the cap ratio.</summary>
internal static class PlumeQuads {
  /// <summary>The most a plume's quantity grows by when its sizes are capped.</summary>
  internal const float MaxScale = 6f;

  /// <summary>The quantity factor that goes with capping a quad of <paramref name="maxSize"/> blocks: 1 for a quad
  /// already small enough, at most <see cref="MaxScale"/>.</summary>
  internal static float Scale(float maxSize) =>
    maxSize > ExParticles.MaxPlumeQuadSize
      ? Math.Min(maxSize / ExParticles.MaxPlumeQuadSize, MaxScale)
      : 1f;

  /// <summary>Caps both sizes (blocks) at <see cref="ExParticles.MaxPlumeQuadSize"/> and scales both quantities.</summary>
  internal static void Cap(
    ref float minQuantity,
    ref float maxQuantity,
    ref float minSize,
    ref float maxSize
  ) {
    float scale = Scale(maxSize);
    minQuantity *= scale;
    maxQuantity *= scale;
    minSize = Math.Min(minSize, ExParticles.MaxPlumeQuadSize);
    maxSize = Math.Min(maxSize, ExParticles.MaxPlumeQuadSize);
  }

  /// <summary>Spawns a flame or smoke quad cloud that passes through terrain. Nothing while replaying. Positions are
  /// world coordinates, velocities blocks per second, <paramref name="life"/> seconds, sizes blocks and
  /// <paramref name="glow"/> the vertex flags (0 unlit, 128 the brightest).</summary>
  internal static void Spawn(
    IWorldAccessor world,
    int color,
    Vec3d min,
    Vec3d max,
    Vec3f minVelocity,
    Vec3f maxVelocity,
    float minQuantity,
    float maxQuantity,
    float life,
    float gravity,
    float minSize,
    float maxSize,
    EvolvingNatFloat opacityEvolve,
    EvolvingNatFloat sizeEvolve,
    byte glow
  ) {
    ExParticles.Quads(
      world,
      color,
      min,
      max,
      minVelocity,
      maxVelocity,
      minQuantity,
      maxQuantity,
      life,
      gravity,
      minSize,
      maxSize,
      opacityEvolve,
      sizeEvolve,
      glow,
      terrainCollision: false
    );
  }
}
