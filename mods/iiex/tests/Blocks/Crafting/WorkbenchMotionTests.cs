using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The workbench's face vice on the motion layer: the frames it shows and the poses they draw against
/// the game's animator.</summary>
public class WorkbenchMotionTests {
  private const float Dt = 1f / 60f;

  // The vice clip's frame at each sixtieth of a second, as the game's animator played it, over the drive below.
  private const string Recorded =
    "1 1 1.534 2.067 2.6 3.134 3.667 4.2 4.734 5.267 5.801 6.334 6.867 7.401 7.934 8.467 9.001 9.534 "
    + "10.067 10.601 11.134 11.667 12.201 12.734 13.267 13.801 14.334 14.867 15.401 15.934 16.467 17.001 "
    + "17.534 18.067 18.601 19.134 19.667 20.201 20.734 21.267 21.8 22.334 22.867 23.401 23.934 24.467 25 "
    + "25.534 26.067 26.6 27.134 27.667 28.2 28.734 29.267 29.8 30.334 30.867 31.4 31.934 32.467 33 32.467 "
    + "31.934 31.4 30.867 30.334 29.8 29.267 28.734 28.2 27.667 27.134 26.6 26.067 25.534 25 24.467 23.934 "
    + "23.401 22.867 22.334 21.801 21.267 21 21 21 21 21 21 21 21 21 21 21 21 21 21 21 21 21 21 20.467 "
    + "19.934 19.401 18.867 18.334 17.801 17.267 16.734 16.201 15.667 15.134 14.601 14.067 13.534 13.001 "
    + "12.467 11.934 11.4 10.867 10.334 9.8 9.267 8.734 8.2 7.667 7.134 6.6 6.067 5.534 5 4.467 3.934 3.4 "
    + "2.867 2.334 1.8 1.267 0.734 0.2 0 0.534 1.067 1.601 2.134 2.667 3.2 3.734 4.267 4.801 5.334 5.867 "
    + "6.401 6.934 7.467 8.001 8.534 9.067 9.601 10.134 10.667 11.201 11.734 12.267 12.801 13.334 13.867 "
    + "14.401 14.934 15.467 16.001 16.534 17.067 17.601 18.134 18.667 19.201 19.734 20.267 20.8 21.334 "
    + "21.867 22.401 22.934 23.467 24 24.534 25.067 25.6 26.134 26.667 27.2 27.734 28.267 28.8 29.334 "
    + "29.867 30.4 30.934";

  // The jaw's angle in degrees, then the frames run on it.
  private static readonly (float Jaw, int Frames)[] Drive =
  [
    (0f, 2),
    (24f, 60),
    (10f, 40),
    (-0.5f, 40),
    (22.5f, 58),
  ];

  // Fails when the clip moves at another pace or to another frame than the animator played, or the bench is
  // still drawn by an animator.
  [Fact]
  public void The_vice_shows_the_recorded_frames() {
    TestWorld world = WorkbenchBuildTests.StandPlaced();
    var (_, bench) = WorkbenchBuildTests.PlaceBench(
      world,
      "n",
      new BlockPos(64, 64, 64)
    );
    ClientTwin twin = ClientTwin.Stand(world, bench)[0];
    BEBehaviorClipActions clips =
      twin.Twin.GetBehavior<BEBehaviorClipActions>()!;
    float[] recorded =
    [
      .. Recorded
        .Split(' ')
        .Select(f => float.Parse(f, CultureInfo.InvariantCulture)),
    ];
    var shown = new List<float>();

    foreach ((float jaw, int frames) in Drive) {
      var tree = new TreeAttribute();
      bench.ToTreeAttributes(tree);
      tree.SetFloat("viceJaw", jaw);
      twin.Twin.FromTreeAttributes(tree, world.World);
      for (int i = 0; i < frames; i++) {
        twin.Frames(Dt, 1);
        shown.Add(clips.Drawn.FirstOrDefault(c => c.Clip == "open").Frame);
      }
    }

    Assert.Null(twin.Animator);
    Assert.NotNull(clips.Motion);
    Assert.Equal(recorded.Length, shown.Count);
    for (int i = 0; i < recorded.Length; i++)
      Assert.True(
        Math.Abs(recorded[i] - shown[i]) < 0.5f,
        $"step {i}: recorded frame {recorded[i]}, shown {shown[i]}"
      );
  }

  // Fails when the motion layer poses a part of the vice elsewhere than the animator does at the same frame.
  [Fact]
  public void The_vice_poses_are_the_animators() {
    Shape shape = Read();
    var elements = shape.CollectAndResolveReferences(null, "workbench");
    shape.ResolveAndFindJoints(null, "workbench", elements);
    var animator = new ClientAnimator(
      () => 1,
      shape.Animations,
      shape.Elements,
      shape.JointsById
    );
    ShapeMotion motion = ShapeMotion.From(Read());
    var playing = new Dictionary<string, AnimationMetaData> {
      ["open"] = new AnimationMetaData {
        Code = "open",
        Animation = "open",
        AnimationSpeed = 0,
      }.Init(),
    };

    foreach (string text in Recorded.Split(' ')) {
      float frame = float.Parse(text, CultureInfo.InvariantCulture);
      animator.OnFrame(playing, 0f);
      animator.GetAnimationState("open").BlendedWeight = 1f;
      animator.GetAnimationState("open").CurrentFrame = frame;
      animator.OnFrame(playing, 0f);
      MotionState drawn = MotionState.At("open", frame);

      foreach (
        string name in new[] { "ViceLegMoving", "ViceScrew", "ViceSpring" }
      ) {
        ElementPose pose = All(animator.RootPoses)
          .Single(p => p.ForElement == elements[name]);
        Matrix4x4 game =
          Matrix(elements[name].inverseModelTransform!)
          * Matrix(pose.AnimModelMatrix);
        foreach (
          Vector3 point in new[]
          {
            Vector3.Zero,
            new Vector3(16, 0, 0),
            new Vector3(0, 16, 0),
            new Vector3(0, 0, 16),
          }
        ) {
          Vector3 expected = Vector3.Transform(point / 16f, game) * 16f;
          Vector3 at = Vector3.Transform(point, motion.Pose(drawn, name));
          Assert.True(
            Vector3.Distance(expected, at) < 0.01f,
            $"{name} at frame {frame}: the animator puts {point} at {expected}, we at {at}"
          );
        }
      }
    }
  }

  private static Shape Read() =>
    JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "crafting",
          "workbench.json"
        )
      )
    )!;

  private static IEnumerable<ElementPose> All(List<ElementPose>? poses) =>
    (poses ?? []).SelectMany(p => All(p.ChildElementPoses).Prepend(p));

  private static Matrix4x4 Matrix(float[] m) =>
    new(
      m[0],
      m[1],
      m[2],
      m[3],
      m[4],
      m[5],
      m[6],
      m[7],
      m[8],
      m[9],
      m[10],
      m[11],
      m[12],
      m[13],
      m[14],
      m[15]
    );
}
