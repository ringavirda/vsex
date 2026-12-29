using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>How the diagrams and the charging box are held: every diagram one-handed and clear of the view, the box
/// across the body by both grips.</summary>
[Collection(SharedIiex.Name)]
public class CastingHoldTests(SharedIiex shared) {
  private const double ClearDegrees = 8;
  private const double LevelDegrees = 15;
  private const double AcrossLimit = 0.2;
  private const double ClearVoxels = 0.4;
  private const string SeraphShape = "game:entity/humanoid/seraph-faceless";

  private readonly TestWorld _world = shared.World;

  private static bool Same(ModelTransform a, ModelTransform b) =>
    a.Translation.Equals(b.Translation)
    && a.Rotation.Equals(b.Rotation)
    && a.Origin.Equals(b.Origin)
    && a.ScaleXYZ.Equals(b.ScaleXYZ);

  private ViewGroup Group(string code) =>
    ViewGates.GroupOf(_world, _world.World.GetItem(new AssetLocation(code)))!;

  private Mat4 HandOf(ViewGroup group, bool firstPerson) {
    SeraphPose pose = SeraphPose.At(
      _world.Api,
      ViewGates.HeldClip(_world, group.Held, firstPerson)
    );
    return firstPerson
      ? ViewMatrices.HandFp(group.Hand, pose)
      : ViewMatrices.Hand(group.Hand, pose);
  }

  // Fails when the diagram itemtype names a held clip (the two-handed hold), or when a type's hand transform differs
  // from the itemtype's: the hold is one for every diagram.
  [Fact]
  public void Every_diagram_shares_one_one_handed_hold() {
    Item[] diagrams =
    [
      .. _world.World.Items.Where(i =>
        i.Code?.Domain == "iiex"
        && i.Code.Path.StartsWith("diagram-", StringComparison.Ordinal)
      ),
    ];
    Assert.NotEmpty(diagrams);
    ModelTransform first = diagrams[0].TpHandTransform;
    foreach (Item d in diagrams) {
      Assert.True(
        string.IsNullOrEmpty(d.HeldRightTpIdleAnimation)
          && d.HeldRightReadyAnimation is null or "" or "helditemready",
        $"{d.Code} names a held clip, so it is not carried one-handed"
      );
      Assert.True(
        Same(d.TpHandTransform, first),
        $"{d.Code} has a hand transform of its own"
      );
    }
  }

  // Fails when a sheet corner rises above ClearDegrees below the level gaze in first person (mutant: the scale back at
  // 0.75, which lifts the sheet into the lower screen).
  [Theory]
  [InlineData("iiex:diagram-molten-canal")]
  [InlineData("iiex:diagram-item-plate")]
  public void A_diagram_is_held_clear_of_the_first_person_view(string code) {
    ViewGroup group = Group(code);
    Mat4 hand = HandOf(group, true);
    Vec3d eye = new(0, ViewMatrices.EyeHeight, 0);
    double nearest = ViewGates
      .Corners(group.Box)
      .Select(c => hand.Apply(c))
      .Min(p =>
        Math.Atan2(eye.Y - p.Y, Math.Sqrt(p.X * p.X + p.Z * p.Z))
        * 180
        / Math.PI
      );
    Assert.True(
      nearest >= ClearDegrees,
      $"{code}'s sheet reaches {nearest:F1} degrees below the level gaze, above {ClearDegrees}"
    );
  }

  // Fails when the box's grip line runs along the player's facing (mutant: the item's own hand transform removed) or
  // its up axis leans more than LevelDegrees, in third person or first.
  [Fact]
  public void The_charging_box_is_carried_across_the_body_and_level() {
    ViewGroup group = Group("iiex:chargingbox");
    foreach (bool firstPerson in new[] { false, true }) {
      Mat4 hand = HandOf(group, firstPerson);
      Vec3d origin = hand.Apply(new Vec3d());
      Vec3d grips = hand.Apply(new Vec3d(1, 0, 0)) - origin;
      Vec3d up = hand.Apply(new Vec3d(0, 1, 0)) - origin;
      string view = firstPerson ? "first" : "third";
      Assert.True(
        Math.Abs(grips.X) / grips.Length() <= AcrossLimit,
        $"the grip line is {Math.Abs(grips.X) / grips.Length():F2} along the facing in {view} person"
      );
      double tilt =
        Math.Acos(Math.Clamp(up.Y / up.Length(), -1, 1)) * 180 / Math.PI;
      Assert.True(
        tilt <= LevelDegrees,
        $"the box leans {tilt:F1} degrees in {view} person"
      );
    }
  }

  // Fails when either grip lies over half a voxel from its hand's anchor (mutant: scale 1.2754 to 1.0) or the box is
  // drawn below true size (mutant: scale 0.8).
  [Fact]
  public void The_charging_box_is_held_by_both_grips() {
    ViewGroup group = Group("iiex:chargingbox");
    SeraphPose pose = SeraphPose.At(
      _world.Api,
      ViewGates.HeldClip(_world, group.Held, false)
    );
    Assert.True(
      group.Hand.ScaleXYZ.X >= 1,
      $"the box is held at {group.Hand.ScaleXYZ.X:F2} of its size"
    );
    Mat4 hand = ViewMatrices.Hand(group.Hand, pose);
    (Vec3d grip, Vec3d anchor)[] pairs =
    [
      (new Vec3d(12.7, 4.85, 8), pose.ItemAnchor.Position),
      (new Vec3d(3.3, 4.85, 8), pose.LeftAnchor.Position),
    ];
    foreach ((Vec3d grip, Vec3d anchor) in pairs) {
      double miss = 16 * (hand.Apply(grip / 16) - anchor).Length();
      Assert.True(miss <= 0.5, $"a grip is {miss:F2} voxels from its hand");
    }
  }

  // Fails when the box's back face lies less than ClearVoxels in front of the seraph's torso in third person or first
  // (mutant: the hand transform's x translation -0.4235 moved to +0.2 sinks the box into the torso).
  [Fact]
  public void The_charging_box_clears_the_torso() {
    ViewGroup group = Group("iiex:chargingbox");
    List<string> tight = [];
    foreach (bool firstPerson in new[] { false, true }) {
      Mat4 hand = HandOf(group, firstPerson);
      double shift = firstPerson ? -0.5 : 0;
      Vec3d[] box =
      [
        .. ViewGates.Corners(group.Box).Select(c => hand.Apply(c)),
      ];
      foreach (string element in new[] { "LowerTorso", "UpperTorso" }) {
        (Vec3d origin, Vec3d normal) = ChestFront(element);
        double gap = box.Min(p =>
          ((p.X - shift - origin.X) * normal.X)
          + ((p.Y - origin.Y) * normal.Y)
          + ((p.Z - shift - origin.Z) * normal.Z)
        );
        if (gap * 16 < ClearVoxels)
          tight.Add(
            $"{gap * 16:F2} voxels in front of the {element} in {(firstPerson ? "first" : "third")} person"
          );
      }
    }
    Assert.True(
      tight.Count == 0,
      $"the box's back face is below {ClearVoxels} voxels clear: {string.Join(", ", tight)}"
    );
  }

  private static Vec3d Cross(Vec3d a, Vec3d b) =>
    new(
      (a.Y * b.Z) - (a.Z * b.Y),
      (a.Z * b.X) - (a.X * b.Z),
      (a.X * b.Y) - (a.Y * b.X)
    );

  // A point of the named torso element's front face at rest and the face's outward unit normal, in the seraph shape's
  // frame in blocks; the seraph faces along -x.
  private (Vec3d Origin, Vec3d Normal) ChestFront(string element) {
    Shape shape = Shape.TryGet(
      _world.Api,
      new AssetLocation(SeraphShape)
        .WithPathPrefixOnce("shapes/")
        .WithPathAppendixOnce(".json")
    )!;
    shape.InitForAnimations(_world.Api.Logger, SeraphShape);
    foreach (Animation a in shape.Animations)
      a.GenerateAllFrames(shape.Elements, shape.JointsById);
    var animator = new ServerAnimator(
      () => 1,
      shape.Animations,
      shape.Elements,
      shape.JointsById
    );
    animator.OnFrame(new Dictionary<string, AnimationMetaData>(), 1e-6f);
    Mat4 m = Mat4.FromColumnMajor(
      animator.GetPosebyName(element).AnimModelMatrix
    );
    Vec3d origin = m.Apply(new Vec3d());
    Vec3d up = m.Apply(new Vec3d(0, 1, 0)) - origin;
    Vec3d across = m.Apply(new Vec3d(0, 0, 1)) - origin;
    Vec3d normal = Cross(up, across);
    normal *= (normal.X > 0 ? -1 : 1) / normal.Length();
    return (origin, normal);
  }
}
