using System;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The castings and patterns carried flat on both hands: their thin side stands vertical in third
/// person.</summary>
[Collection(SharedIiex.Name)]
public class FlatCarryTests(SharedIiex shared) {
  private const double LevelDegrees = 15;
  private readonly TestWorld _world = shared.World;

  // Fails when the flat face leans past LevelDegrees in third person (mutant: its own hand transform removed, which
  // stands the puddling castings and their patterns on edge at 81 degrees).
  [Theory]
  [InlineData("iiex:cast-puddlingchimneytop")]
  [InlineData("iiex:pattern-castpuddlingchimneytop")]
  public void A_flat_carry_is_level_in_third_person(string code) {
    CollectibleObject collectible =
      (CollectibleObject?)_world.World.GetItem(new AssetLocation(code))
      ?? _world.World.GetBlock(new AssetLocation(code));
    ViewGroup group = ViewGates.GroupOf(_world, collectible)!;
    SeraphPose pose = SeraphPose.At(
      _world.Api,
      ViewGates.HeldClip(_world, group.Held, false)
    );
    Mat4 hand = ViewMatrices.Hand(group.Hand, pose);
    Vec3d up = hand.Apply(new Vec3d(0, 1, 0)) - hand.Apply(new Vec3d());
    double tilt =
      Math.Acos(Math.Clamp(up.Y / up.Length(), -1, 1)) * 180 / Math.PI;
    Assert.True(
      tilt <= LevelDegrees,
      $"{code} leans {tilt:F1} degrees from level in third person"
    );
  }
}
