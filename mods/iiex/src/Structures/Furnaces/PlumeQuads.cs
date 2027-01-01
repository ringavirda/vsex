using System;
using ExpandedLib.FastForwarding;
using ExpandedLib.Industry.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces;

/// <summary>Flame and smoke quads spawn small and many: a quad is capped at <see cref="ExParticles.MaxPlumeQuadSize"/>
/// and the quantity grows by the cap ratio.</summary>
internal static class PlumeQuads {
  /// <summary>The most a plume's quantity grows by when its sizes are capped.</summary>
  internal const float MaxScale = 6f;

  /// <summary>Side in blocks of the largest quad of a stack's smoke, before <see cref="Cap"/>.</summary>
  internal const float StackSmokeMaxSize = 1.6f;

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
  /// world coordinates, velocities blocks per second, <paramref name="life"/> seconds of which a quad lives
  /// <see cref="GapVent.LifeFactor"/> times as many, sizes blocks and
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

  // Quads at most a call, before Cap, by the blast on the fire: unblown, up to a third of the full blast, up to two thirds, over it.
  private static readonly float[] BlastSteps = [1f, 2f, 3f, 4f];

  /// <summary>Quads at most a call of a hollow fire's smoke, before <see cref="Cap"/>.</summary>
  /// <param name="blast">The blast on the fire as a share of the full one, 0 to 1.</param>
  internal static float ByBlast(float blast) =>
    BlastSteps[
      Math.Clamp((int)MathF.Ceiling(blast * 3f), 0, BlastSteps.Length - 1)
    ];

  /// <summary>Side in blocks of the channel of a brick flue.</summary>
  internal const double FlueSide = 11.0 / 16.0;

  /// <summary>How far behind the open end of a flue its smoke starts at most, in blocks.</summary>
  internal const double EndDepth = 0.9;

  // Quads start over this many blocks of the channel's length.
  private const double StartLong = 0.5;

  /// <summary>Side in blocks of the largest quad of a flue end's smoke.</summary>
  internal const float EndQuadSize = 0.35f;

  /// <summary>How far under the rim of an open bore its plume starts at most, in blocks.</summary>
  internal const double BoreDepth = 2.5;

  // A quad of the plume starts within BoreHalf of the bore's axis and up to BoreStartHigh over its depth, in blocks.
  private const double BoreHalf = 0.12;
  private const double BoreStartHigh = 0.4;

  // Blocks per second a quad of the plume rises, before the depth it starts at is added over its life.
  private const float SlowRise = 0.56f;
  private const float FastRise = 1.26f;

  // The most a quad of the plume has drifted aside by the end of its life, in blocks for each second of it.
  private const float Aside = 0.1f;

  // The plume's sideways speed grows as sin(Spreading * share of the life lived), so a quad clears the rim before it spreads.
  private const float Spreading = 2.4f;

  // The fastest rise of a quad under the plume in blocks per second, and its life as CurvedQuads takes it. Their product
  // times GapVent.LifeFactor stays under BoreDepth less a quad's reach.
  private const float ShaftRise = 0.25f;
  private const float ShaftLife = 1.2f;

  // The slowest quad's speed as a share of the fastest's.
  private const float Slowest = 0.85f;

  // The speed out of a level end falls as cos(factor * share of the life lived).
  private const float Stopping = 1.5707964f;

  // The most a quad has drifted aside by the end of its life, in blocks.
  private const double MostAside = 1.25;

  // The way out of a level end and the rise beside it over a quad's whole life, in blocks.
  private const float EndReach = 3f;
  private const float EndRise = 8f;

  private static readonly EvolvingNatFloat Spread = new(
    EnumTransformFunction.SINUS,
    Spreading
  );

  private static readonly EvolvingNatFloat Steady = new(
    EnumTransformFunction.COSINUS,
    0f
  );

  private static readonly EvolvingNatFloat Stop = new(
    EnumTransformFunction.COSINUS,
    Stopping
  );

  // 3 s^2 over the life adds up to 1, and to s^3 on the way, so a quad clears the channel before it spreads.
  private static readonly EvolvingNatFloat Late = new(
    EnumTransformFunction.QUADRATIC,
    1.7320508f
  );

  // Life of a quad of a stack's plume as CurvedQuads takes it.
  private const float StackSmokeLife = 2.5f;

  // Seconds a quad out of a level or downward flue end lives.
  private const float EndSeconds = 8f;

  /// <summary>One puff of smoke up an uncapped bore of one block and over its rim.</summary>
  /// <param name="rim">The west north corner of the bore's block at the height of the rim.</param>
  /// <param name="depth">From the rim down to the foot of the bore, in blocks.</param>
  /// <param name="quantity">Quads at most, before <see cref="Cap"/>; half as many at least.</param>
  internal static void StackSmoke(
    IWorldAccessor world,
    Vec3d rim,
    double depth,
    float quantity
  ) =>
    BoreSmoke(
      world,
      rim,
      depth,
      ExParticles.Smoke,
      quantity * 0.5f,
      quantity,
      StackSmokeLife,
      0.6f,
      StackSmokeMaxSize,
      new EvolvingNatFloat(EnumTransformFunction.LINEAR, -80f),
      new EvolvingNatFloat(EnumTransformFunction.LINEAR, 1.5f)
    );

  /// <summary>Smoke of an open bore of one block, as a plume that starts <see cref="BoreDepth"/> under the rim near the axis,
  /// or at the foot of a shallower bore, rises over the rim and spreads. A bore deeper than that also gets slow, short lived
  /// quads from its foot up to the plume's start, over its whole width, which never reach the rim; the two share the quantity
  /// evenly. Nothing while replaying. Quantities and sizes (blocks) are those before <see cref="Cap"/>.</summary>
  /// <param name="rim">The west north corner of the bore's block at the height of the rim.</param>
  /// <param name="depth">From the rim down to the foot, in blocks.</param>
  /// <param name="life">Of a quad of the plume, seconds of which it lives <see cref="GapVent.LifeFactor"/> times as
  /// many.</param>
  /// <param name="sizeEvolve">Of the plume; a quad under it keeps its size.</param>
  internal static void BoreSmoke(
    IWorldAccessor world,
    Vec3d rim,
    double depth,
    int color,
    float minQuantity,
    float maxQuantity,
    float life,
    float minSize,
    float maxSize,
    EvolvingNatFloat opacityEvolve,
    EvolvingNatFloat sizeEvolve
  ) {
    if (FastForward.Replaying)
      return;
    Cap(ref minQuantity, ref maxQuantity, ref minSize, ref maxSize);
    if (depth > BoreDepth) {
      minQuantity /= 2f;
      maxQuantity /= 2f;
      double half = StartHalf(1.0, maxSize);
      world.SpawnParticles(
        new CurvedQuads(
          minQuantity,
          maxQuantity,
          color,
          rim.AddCopy(0.5 - half, -depth, 0.5 - half),
          rim.AddCopy(0.5 + half, -BoreDepth, 0.5 + half),
          new Vec3f(0f, ShaftRise * Slowest, 0f),
          new Vec3f(0f, ShaftRise, 0f),
          ShaftLife,
          minSize,
          maxSize,
          Steady,
          Steady,
          Steady
        ) {
          WithTerrainCollision = false,
          OpacityEvolve = opacityEvolve,
        }
      );
    }
    double start = Math.Min(depth, BoreDepth);
    float seconds = life * GapVent.LifeFactor;
    float through = (float)start / seconds;
    float aside = Aside * Spreading / (1f - MathF.Cos(Spreading));
    world.SpawnParticles(
      new CurvedQuads(
        minQuantity,
        maxQuantity,
        color,
        rim.AddCopy(0.5 - BoreHalf, -start, 0.5 - BoreHalf),
        rim.AddCopy(
          0.5 + BoreHalf,
          Math.Min(BoreStartHigh, start / 2) - start,
          0.5 + BoreHalf
        ),
        new Vec3f(-aside, SlowRise + through, -aside),
        new Vec3f(aside, FastRise + through, aside),
        life,
        minSize,
        maxSize,
        Spread,
        Steady,
        Spread
      ) {
        WithTerrainCollision = false,
        OpacityEvolve = opacityEvolve,
        SizeEvolve = sizeEvolve,
      }
    );
  }

  // How far from the axis of a channel of `side` a quad of `size` starts so that it does not reach into the brick.
  private static double StartHalf(double side, float size) =>
    (side / 2) - (GapVent.QuadReach * size) - 0.03;

  /// <summary>One puff of smoke out of a flue's open end: from inside the flue over the whole of its channel, out through
  /// the mouth, then up. Nothing while replaying.</summary>
  /// <param name="cell">The cell that ends open.</param>
  /// <param name="face">The side of <paramref name="cell"/> the smoke leaves by.</param>
  /// <param name="quantity">Quads at most, before the factor of <see cref="Cap"/>; half as many at least.</param>
  internal static void EndSmoke(
    IWorldAccessor world,
    BlockPos cell,
    BlockFacing face,
    float quantity
  ) {
    if (FastForward.Replaying)
      return;
    quantity *= Scale(StackSmokeMaxSize);
    var opacity = new EvolvingNatFloat(EnumTransformFunction.LINEAR, -80f);
    var size = new EvolvingNatFloat(
      EnumTransformFunction.QUADRATIC,
      1.2247449f
    );
    if (face == BlockFacing.UP) {
      BoreSmoke(
        world,
        cell.ToVec3d().Add(0, 1, 0),
        EndDepth,
        ExParticles.Smoke,
        quantity * 0.5f,
        quantity,
        StackSmokeLife,
        EndQuadSize,
        EndQuadSize,
        opacity,
        size
      );
      return;
    }
    Vec3i n = face.Normali;
    double half = StartHalf(FlueSide, EndQuadSize);
    float seconds = EndSeconds;
    float along = EndReach * Stopping / seconds;
    float aside = (float)MostAside / seconds;
    float up = n.Y == 0 ? EndRise / seconds : 0f;
    Vec3d mouth = cell.ToVec3d()
      .Add(0.5 + (n.X * 0.5), 0.5 + (n.Y * 0.5), 0.5 + (n.Z * 0.5));
    (double Min, double Max) x = Across(n.X),
      y = Across(n.Y),
      z = Across(n.Z);
    (float Min, float Max) vx = Speeds(n.X),
      vy = n.Y == 0 ? (up * Slowest, up) : Speeds(n.Y),
      vz = Speeds(n.Z);
    world.SpawnParticles(
      new CurvedQuads(
        quantity * 0.5f,
        quantity,
        ExParticles.Smoke,
        mouth.AddCopy(x.Min, y.Min, z.Min),
        mouth.AddCopy(x.Max, y.Max, z.Max),
        new Vec3f(vx.Min, vy.Min, vz.Min),
        new Vec3f(vx.Max, vy.Max, vz.Max),
        seconds / GapVent.LifeFactor,
        EndQuadSize,
        EndQuadSize,
        n.X == 0 ? Late : Stop,
        n.Y == 0 ? Late : Stop,
        n.Z == 0 ? Late : Stop
      ) {
        WithTerrainCollision = false,
        OpacityEvolve = opacity,
        SizeEvolve = size,
      }
    );

    (double Min, double Max) Across(int toward) =>
      toward switch {
        0 => (-half, half),
        > 0 => (-EndDepth, StartLong - EndDepth),
        _ => (EndDepth - StartLong, EndDepth),
      };
    (float Min, float Max) Speeds(int toward) =>
      toward switch {
        0 => (-aside, aside),
        > 0 => (along * Slowest, along),
        _ => (-along, -along * Slowest),
      };
  }

  /// <summary>One puff of a stack's smoke between two world points, at velocities in blocks per second.</summary>
  /// <param name="quantity">Quads at most, before <see cref="Cap"/>; half as many at least.</param>
  internal static void StackSmoke(
    IWorldAccessor world,
    Vec3d min,
    Vec3d max,
    Vec3f minVelocity,
    Vec3f maxVelocity,
    float quantity,
    int color
  ) {
    float minQuantity = quantity * 0.5f;
    float minSize = 0.6f;
    float maxSize = StackSmokeMaxSize;
    Cap(ref minQuantity, ref quantity, ref minSize, ref maxSize);
    Spawn(
      world,
      color,
      min,
      max,
      minVelocity,
      maxVelocity,
      minQuantity,
      quantity,
      2.5f,
      -0.04f,
      minSize,
      maxSize,
      new EvolvingNatFloat(EnumTransformFunction.LINEAR, -80f),
      new EvolvingNatFloat(EnumTransformFunction.LINEAR, 1.5f),
      0
    );
  }
}
