using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The way of the smoke and the flame that leave under a cupola's cap and an open puddling damper, followed as
/// the client moves a quad.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class GapVentTests {
  /// <summary>How many times its given life a quad lives in the client with the clock at its normal speed.</summary>
  internal const float ClientLife = 5f;

  private const double Step = 1.0 / 16;

  // Blocks a quad reaches from its position for each block of its size.
  private const double Reach = 0.25;

  internal static bool Curved(SimpleParticleProperties p) =>
    ((IParticlePropertiesProvider)p).VelocityEvolve != null;

  /// <summary>The side the middle of the spawned speeds points to.</summary>
  internal static BlockFacing SideOf(SimpleParticleProperties p) =>
    BlockFacing.FromVector(
      p.MinVelocity.X + (p.AddVelocity.X / 2),
      0,
      p.MinVelocity.Z + (p.AddVelocity.Z / 2)
    );

  // A quad's position from the plate's axis and the mouth's height, and its half extent.
  private readonly record struct Quad(
    double X,
    double Y,
    double Z,
    double Half
  );

  private static IEnumerable<Quad> Way(
    SimpleParticleProperties p,
    Vec3d mouth,
    Vec3d at,
    Vec3d speed,
    float size
  ) {
    EvolvingNatFloat[] curve = ((IParticlePropertiesProvider)p).VelocityEvolve;
    double life = p.LifeLength * ClientLife;
    (double x, double y, double z) = (
      at.X - mouth.X,
      at.Y - mouth.Y,
      at.Z - mouth.Z
    );
    yield return new Quad(x, y, z, Reach * size);
    for (double t = Step; t < life; t += Step) {
      float share = (float)(t / life);
      x += speed.X * curve[0].nextFloat(0f, share) * Step;
      y += speed.Y * curve[1].nextFloat(0f, share) * Step;
      z += speed.Z * curve[2].nextFloat(0f, share) * Step;
      yield return new Quad(
        x,
        y,
        z,
        Reach * p.SizeEvolve.nextFloat(size, share)
      );
    }
  }

  private static IEnumerable<Vec3d> Spread(Vec3d min, Vec3d add) =>
    from x in new[] { 0, 0.5, 1 }
    from y in new[] { 0, 0.5, 1 }
    from z in new[] { 0, 0.5, 1 }
    select new Vec3d(
      min.X + (add.X * x),
      min.Y + (add.Y * y),
      min.Z + (add.Z * z)
    );

  /// <summary>Every way of the burst keeps out of the plate; smoke ends risen beside it, the furthest flame out
  /// under its edge.</summary>
  internal static void PassesRound(
    SimpleParticleProperties p,
    Vec3d mouth,
    double halfWidth,
    double underside,
    bool smoke
  ) {
    Assert.Equal(0f, p.GravityEffect);
    double deepest = 0;
    double nearest = double.MaxValue;
    double furthest = 0;
    foreach (float size in new[] { p.MinSize, p.MaxSize })
      foreach (Vec3d at in Spread(p.MinPos, p.AddPos))
        foreach (
          Vec3d speed in Spread(p.MinVelocity.ToVec3d(), p.AddVelocity.ToVec3d())
        ) {
          Quad last = default;
          foreach (Quad quad in Way(p, mouth, at, speed, size)) {
            last = quad;
            double inside =
              halfWidth + quad.Half - Math.Max(Math.Abs(quad.X), Math.Abs(quad.Z));
            double over = quad.Y + quad.Half - underside;
            deepest = Math.Max(deepest, Math.Min(inside, over));
          }
          double away = Math.Max(Math.Abs(last.X), Math.Abs(last.Z));
          (nearest, furthest) = (Math.Min(nearest, away), Math.Max(furthest, away));
          Assert.Equal(smoke, last.Y > underside + 1);
        }
    Assert.True(
      (smoke ? nearest : furthest) > halfWidth,
      $"ends {nearest} to {furthest} from the axis"
    );
    Assert.True(
      deepest <= 0,
      $"{(smoke ? "smoke" : "flame")} to the {SideOf(p).Code} enters the plate by {deepest:0.###} blocks"
    );
  }

  // Fails when the smoke rises before it is past the edge (mutants: the Up curve linear; SmokeReach 1) or the flame
  // climbs to the brim (mutant: Lick's rise at the whole Underside).
  [Theory]
  [InlineData(-1)]
  [InlineData(0)]
  public void Smoke_and_flame_pass_under_the_cap_on_every_side(int charge) {
    CupolaRig rig = ShaftFlameTests.Capped(charge);
    ReflectionHelpers.SetField(rig.Furnace, "<BlownIn>k__BackingField", true);
    ReflectionHelpers.SetField(rig.Furnace, "_lastBurnFrac", 1f);
    var top = (BlockPos)
      ReflectionHelpers.Invoke(
        rig.Furnace,
        "GlobalOf",
        new Vec3i(0, rig.Furnace.ChimneyTopY, 0)
      )!;
    rig.Structure.World.World.ClearReceivedCalls();

    for (int side = 0; side < 4; side++)
      rig.Furnace.EmitFlame();

    List<SimpleParticleProperties> vented =
    [
      .. FireboxFlameTests.Spawned(rig.Structure).Where(Curved),
    ];
    foreach (
      int color in new[]
      {
        ExParticles.CoalSmoke,
        ExParticles.Smoke,
        ExParticles.GlowSpark,
      }
    )
      Assert.Equal(
        4,
        vented.Where(p => p.Color == color).Select(SideOf).Distinct().Count()
      );
    foreach (SimpleParticleProperties p in vented)
      PassesRound(
        p,
        new Vec3d(top.X + 0.5, top.Y, top.Z + 0.5),
        BlockEntityCupolaFurnace.HatBrimRadius,
        BlockEntityCupolaFurnace.HatBrimHeight,
        p.Color != ExParticles.GlowSpark
      );
  }

  // Fails when the air of an unlit cupola stays under its cap (mutant: LeavingAir's vent branch out), rises through
  // the brim (mutant: PastEdge without the half width) or is as thick as the smoke (mutant: Air at 15 to 25).
  [Theory]
  [InlineData(-1)]
  [InlineData(0)]
  public void Faint_air_goes_round_the_cap_of_an_unlit_cupola(int charge) {
    CupolaRig rig = ShaftFlameTests.Capped(charge);
    ReflectionHelpers.SetField(rig.Furnace, "_blastPassing", true);
    var top = (BlockPos)
      ReflectionHelpers.Invoke(
        rig.Furnace,
        "GlobalOf",
        new Vec3i(0, rig.Furnace.ChimneyTopY, 0)
      )!;
    rig.Structure.World.World.ClearReceivedCalls();

    for (int side = 0; side < 4; side++)
      rig.Furnace.EmitFlame();

    List<SimpleParticleProperties> spawned = FireboxFlameTests.Spawned(
      rig.Structure
    );
    Assert.All(spawned, p => Assert.Equal(ExParticles.AirTint, p.Color));
    List<SimpleParticleProperties> vented = [.. spawned.Where(Curved)];
    Assert.Equal(4, vented.Select(SideOf).Distinct().Count());
    foreach (SimpleParticleProperties p in vented) {
      Assert.InRange(p.MinQuantity + p.AddQuantity, 1f, 4f);
      PassesRound(
        p,
        new Vec3d(top.X + 0.5, top.Y, top.Z + 0.5),
        BlockEntityCupolaFurnace.HatBrimRadius,
        BlockEntityCupolaFurnace.HatBrimHeight,
        smoke: true
      );
    }
  }

  // Fails when the smoke is still under the plate as it rises (mutant: DamperPlateHalfWidthM halved in EmitFlame's
  // vent).
  [Fact]
  public void Smoke_passes_under_the_open_damper_on_every_side() {
    var (furnace, rig) = FireboxFlameTests.Puddler();
    FireboxFlameTests.SetDamper(furnace, open: true);
    BlockPos over = rig.Cell(3, 12, -1);
    rig.World.World.ClearReceivedCalls();

    furnace.EmitFlame();

    List<SimpleParticleProperties> vented =
    [
      .. FireboxFlameTests.Spawned(rig).Where(Curved),
    ];
    Assert.Equal(4, vented.Select(SideOf).Distinct().Count());
    foreach (SimpleParticleProperties p in vented)
      PassesRound(
        p,
        new Vec3d(over.X + 0.5, over.Y, over.Z + 0.5),
        BlockEntityFireboxFurnace.DamperPlateHalfWidthM,
        BlockEntityFireboxFurnace.DamperPlateRestM
          + BlockEntityFireboxFurnace.DamperPlateLiftM,
        smoke: true
      );
  }
}
