using System.Linq;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;

namespace IronIndustryExpanded.Tests;

/// <summary>The smoke and flame a lit hollow fire sends out at its leaves: where, how many and which way it is turned.</summary>
public class HollowFirePlumeTests {
  private static readonly BlockPos Principal = new(10, 4, 20);

  [Fact]
  public void An_unlit_fire_sends_nothing() =>
    Assert.Empty(HollowFireMesh.Puffs(false, false, false, 0.4f));

  [Fact]
  public void Shut_leaves_leak_at_each_leaf_and_at_the_joint() {
    var puffs = HollowFireMesh.Puffs(true, false, false, MaxBlast);

    Assert.Equal(
      [
        HollowFireMesh.LeakWest,
        HollowFireMesh.LeakEast,
        HollowFireMesh.LeakJoint,
      ],
      puffs.Select(p => p.At)
    );
    Assert.All(puffs, p => Assert.False(p.Door));
    Assert.All(puffs, p => Assert.Equal(LeakCounts(MaxBlast).Smoke, p.Smoke));
    Assert.All(
      puffs,
      p => Assert.Equal(LeakCounts(MaxBlast).Tongues, p.Tongues)
    );
    Assert.Equal([8f, 8f, 1f], puffs.Select(p => p.Spread));
  }

  [Fact]
  public void Unblown_the_fire_shows_thin_smoke_and_no_tongue() {
    var puffs = HollowFireMesh.Puffs(true, false, false, 0f);

    Assert.All(puffs, p => Assert.Equal(1, p.Smoke));
    Assert.All(puffs, p => Assert.Equal(0, p.Tongues));
  }

  // Fails when a lifted leaf's tongues are fixed at 2 (mutant: `tongues` set to 2).
  [Theory]
  [InlineData(0f, 0)]
  [InlineData(0.2f, 1)]
  [InlineData(0.4f, 2)]
  [InlineData(0.643f, 2)]
  public void A_lifted_leafs_tongues_grow_with_the_blast(
    float blast,
    int tongues
  ) {
    var puffs = HollowFireMesh.Puffs(true, true, true, blast);

    Assert.All(puffs, p => Assert.Equal((2, tongues), (p.Smoke, p.Tongues)));
  }

  // Fails when both spawn: a lifted leaf also leaks at its own anchor.
  [Fact]
  public void Lifted_leaf_shows_flame_not_leak() {
    var puffs = HollowFireMesh.Puffs(true, true, false, 0.3f);

    Assert.Contains(puffs, p => p.Door && p.Via == HollowFireMesh.FlameWest);
    Assert.DoesNotContain(puffs, p => p.At == HollowFireMesh.LeakWest);
    Assert.Contains(puffs, p => !p.Door && p.At == HollowFireMesh.LeakEast);
    Assert.Contains(puffs, p => p.At == HollowFireMesh.LeakJoint);
  }

  [Fact]
  public void With_both_leaves_lifted_the_joint_is_quiet() {
    var puffs = HollowFireMesh.Puffs(true, true, true, 0.3f);

    Assert.Equal(2, puffs.Count);
    Assert.All(puffs, p => Assert.True(p.Door));
  }

  // Fails when a tongue rises past the mouth in the life the client gives it (mutants: MouthSpeeds without
  // GapVent.LifeFactor; a door's 0.6 to 1.4 for both).
  [Fact]
  public void A_tongue_bound_for_the_mouth_is_spent_at_it() {
    double life = HollowFireMesh.MouthLife * 5.0;
    (float slow, float fast) = HollowFireMesh.MouthSpeeds;
    double centre = HollowFireMesh.FireCentre.Y / 16.0;
    double mouth = HollowFireMesh.FlueMouth.Y / 16.0;

    Assert.Equal(
      mouth,
      centre + HollowFireMesh.BurstRise + (fast * life),
      1e-4
    );
    Assert.InRange(slow, fast * 0.4f, fast * 0.6f);
  }

  // Fails when the anchors are not turned: at 90 degrees the leak stays where the unturned block has it.
  [Theory]
  [InlineData(0)]
  [InlineData(90)]
  [InlineData(180)]
  [InlineData(270)]
  public void Leak_anchors_turn_with_the_block(int angle) {
    Vec3f at = HollowFireMesh.LeakEast;

    Vec3d world = HollowFireMesh.WorldAt(Principal, at, angle);

    (double x, double z) = ExOrientation.RotateXZ(
      at.X / 16.0 - 0.5,
      at.Z / 16.0 - 0.5,
      angle
    );
    Assert.Equal(Principal.X + 0.5 + x, world.X, 6);
    Assert.Equal(Principal.Z + 0.5 + z, world.Z, 6);
    Assert.Equal(Principal.Y + at.Y / 16.0, world.Y, 6);
    if (angle == 90) {
      // East leak at x 18, z 31.75 voxels lies at the block's south-east when unturned and turns to its north-east.
      Assert.True(world.X > Principal.X + 1.0);
      Assert.True(world.Z < Principal.Z + 0.5);
    }
  }

  [Fact]
  public void The_door_burst_leaves_the_face_turned_with_the_block() {
    Vec3d out90 = HollowFireMesh.TurnDir(0, 0, 1, 90);
    Vec3d out0 = HollowFireMesh.TurnDir(0, 0, 1, 0);

    Assert.Equal(1.0, out0.Z, 6);
    Assert.Equal(1.0, out90.X, 6);
    Assert.Equal(0.0, out90.Z, 6);
  }
}
