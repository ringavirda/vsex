using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces;

/// <summary>Quads with no gravity on them whose speed changes as they live: at each share of its life, 0 to 1, a quad moves at
/// the speed it started with times the value of <paramref name="alongX"/>, <paramref name="up"/> and <paramref name="alongZ"/> there.
/// Positions are world coordinates, velocities blocks per second, <paramref name="life"/> seconds of which a quad lives
/// <see cref="GapVent.LifeFactor"/> times as many, sizes blocks.</summary>
internal sealed class CurvedQuads(
  float minQuantity,
  float maxQuantity,
  int color,
  Vec3d minPos,
  Vec3d maxPos,
  Vec3f minVelocity,
  Vec3f maxVelocity,
  float life,
  float minSize,
  float maxSize,
  EvolvingNatFloat alongX,
  EvolvingNatFloat up,
  EvolvingNatFloat alongZ
)
  : SimpleParticleProperties(
    minQuantity,
    maxQuantity,
    color,
    minPos,
    maxPos,
    minVelocity,
    maxVelocity,
    life,
    0f,
    minSize,
    maxSize,
    EnumParticleModel.Quad
  ),
    IParticlePropertiesProvider {
  // The interface is listed again so that the evolution here answers it.
  EvolvingNatFloat[] IParticlePropertiesProvider.VelocityEvolve =>
    [alongX, up, alongZ];
}
