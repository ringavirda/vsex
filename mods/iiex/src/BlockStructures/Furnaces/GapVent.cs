using System;
using ExpandedLib.FastForwarding;
using ExpandedLib.Industry.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>One side of the gap between a flue's mouth and the plate or hat that covers it: smoke leaves the mouth,
/// moves out under the plate and rises once it is past the plate's edge.</summary>
/// <param name="Mouth">The centre of the mouth, world coordinates.</param>
/// <param name="Side">The horizontal side the smoke leaves by.</param>
/// <param name="HalfWidth">From the mouth's axis to the plate's edge on this side, in blocks.</param>
/// <param name="Underside">The height of the plate's underside over the mouth, in blocks; over 0.25.</param>
public readonly record struct GapVent(
  Vec3d Mouth,
  BlockFacing Side,
  double HalfWidth,
  double Underside
) {
  /// <summary>How many times longer than its given life a quad lives with the clock at its normal speed.</summary>
  internal const float LifeFactor = 5f;

  /// <summary>The most a quad reaches from its position, as a share of its size.</summary>
  internal const float QuadReach = 0.25f;

  // Blocks from the mouth's axis, and over the mouth.
  private const double StartMin = 0.2;
  private const double StartMax = 0.4;
  private const double StartWide = 0.3;
  private const double StartLow = 0.02;
  private const double StartHigh = 0.06;

  private const float SmokeMinSize = 0.3f;
  private const float SmokeMaxSize = 0.4f;
  private const float SmokeGrowth = 0.8f;
  private const float SmokeLife = 2.5f;
  private const double SmokeRise = 8.0;

  // The outward speed falls as cos(Turning * share of the life lived), so late in its life the smoke draws in again.
  private const float Turning = 2.4f;

  // The share of its life a quad has lived when it clears the edge.
  private const double SmokeClears = 0.24;

  // Opacity lost by the end of the life is the square of this, of 255.
  private const float SmokeFading = 15f;

  private const float AirMinSize = 0.2f;
  private const float AirMaxSize = 0.3f;
  private const float AirGrowth = 0.4f;
  private const float AirLife = 1.2f;
  private const double AirRise = 3.0;

  // As SmokeFading, for a quad that starts at the 70 of ExParticles.AirTint.
  private const float AirFading = 8f;

  private const float LickSize = 0.3f;
  private const float LickLife = 0.25f;
  private const double LickPastEdge = 0.2;

  // The lick's outward speed falls as 1 / (1 + Slowing * share of the life lived).
  private const float Slowing = 20f;

  /// <summary>Spawns smoke that leaves by this side and rises beside the plate. Nothing while replaying.</summary>
  internal void Smoke(
    IWorldAccessor world,
    int color,
    float minQuantity,
    float maxQuantity
  ) =>
    Spawn(
      world,
      color,
      PastEdge(SmokeMaxSize + SmokeGrowth),
      new EvolvingNatFloat(EnumTransformFunction.COSINUS, Turning),
      SmokeRise,
      (minQuantity, maxQuantity),
      SmokeLife,
      (SmokeMinSize, SmokeMaxSize),
      new EvolvingNatFloat(EnumTransformFunction.LINEAR, SmokeGrowth),
      new EvolvingNatFloat(EnumTransformFunction.QUADRATIC, -SmokeFading),
      0
    );

  /// <summary>Spawns faint air that leaves by this side the way the smoke does and rises a little beside the plate.
  /// Nothing while replaying.</summary>
  internal void Air(
    IWorldAccessor world,
    float minQuantity,
    float maxQuantity
  ) =>
    Spawn(
      world,
      ExParticles.AirTint,
      PastEdge(AirMaxSize + AirGrowth),
      new EvolvingNatFloat(EnumTransformFunction.COSINUS, Turning),
      AirRise,
      (minQuantity, maxQuantity),
      AirLife,
      (AirMinSize, AirMaxSize),
      new EvolvingNatFloat(EnumTransformFunction.LINEAR, AirGrowth),
      new EvolvingNatFloat(EnumTransformFunction.QUADRATIC, -AirFading),
      0
    );

  // The way out, in blocks a life, that brings a quad of `size` past the edge at SmokeClears.
  private double PastEdge(float size) =>
    (HalfWidth + (QuadReach * size) - StartMin)
    * Turning
    / Math.Sin(Turning * SmokeClears);

  /// <summary>Spawns flame that licks out under the plate's edge and never rises to its underside. Nothing while
  /// replaying.</summary>
  internal void Lick(
    IWorldAccessor world,
    float minQuantity,
    float maxQuantity
  ) =>
    Spawn(
      world,
      ExParticles.GlowSpark,
      (HalfWidth + LickPastEdge - StartMax) * Slowing / Math.Log(1 + Slowing),
      new EvolvingNatFloat(EnumTransformFunction.INVERSELINEAR, Slowing),
      Underside - StartHigh - (QuadReach * LickSize) - 0.02,
      (minQuantity, maxQuantity),
      LickLife,
      (LickSize, LickSize),
      new EvolvingNatFloat(EnumTransformFunction.LINEAR, 0f),
      new EvolvingNatFloat(EnumTransformFunction.LINEAR, -200f),
      128
    );

  private void Spawn(
    IWorldAccessor world,
    int color,
    double outward,
    EvolvingNatFloat along,
    double rise,
    (float Min, float Max) quantity,
    float life,
    (float Min, float Max) size,
    EvolvingNatFloat growth,
    EvolvingNatFloat opacity,
    byte glow
  ) {
    if (FastForward.Replaying)
      return;
    (Vec3i n, Vec3d mouth) = (Side.Normali, Mouth);
    double seconds = life * LifeFactor;
    float speed = (float)(outward / seconds);
    float aside = speed * 0.9f;
    float up = (float)(rise / seconds);
    world.SpawnParticles(
      new CurvedQuads(
        quantity.Min,
        quantity.Max,
        color,
        Corner(StartMin, -StartWide, StartLow),
        Corner(StartMax, StartWide, StartHigh),
        Drift(speed, -aside, up * 0.6f),
        Drift(speed * 1.3f, aside, up),
        life,
        size.Min,
        size.Max,
        along
      ) {
        WithTerrainCollision = false,
        VertexFlags = glow,
        OpacityEvolve = opacity,
        SizeEvolve = growth,
      }
    );

    Vec3d Corner(double along, double across, double high) =>
      new(
        mouth.X + (n.X * along) + (n.Z * across),
        mouth.Y + high,
        mouth.Z + (n.Z * along) + (n.X * across)
      );
    Vec3f Drift(float along, float across, float high) =>
      new((n.X * along) + (n.Z * across), high, (n.Z * along) + (n.X * across));
  }

  // Every quad's outward speed follows `along` over its life while its rise gathers; the interface is listed again so that the
  // evolution here answers it.
  private sealed class CurvedQuads(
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
    EvolvingNatFloat along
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
    // 3 s^2 over the life adds up to 1.
    private static readonly EvolvingNatFloat Up = new(
      EnumTransformFunction.QUADRATIC,
      1.7320508f
    );

    EvolvingNatFloat[] IParticlePropertiesProvider.VelocityEvolve =>
      [along, Up, along];
  }
}
