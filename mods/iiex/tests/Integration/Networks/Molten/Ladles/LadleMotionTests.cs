using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Ladle.BlockEntities;
using IronIndustryExpanded.BlockStructures.Ladle.Blocks;
using Newtonsoft.Json;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The static ladle's lever and stopper on the motion layer.</summary>
[Collection("RccSettings")]
public class LadleMotionTests {
  // Each clip's frame at each sixtieth of a second as the game's animator played it over the drive below, "-"
  // where it was not running.
  private const string RecordedOpen =
    "- - - - - - - - - - 0.5 1 1.5 2 2.5 3 3.5 4 4.5 5 5.5 6 6.5 7 7.5 8 8.5 9 9 9 9 9 9 9 9 9 "
    + "9 9 9 9 9 9 9 9 9 9 9 9 9 9 - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - "
    + "- - - - - - - - - 0.5 1 1.5 2 2.5 3 3.5 4 4.5 5 5.5 6 - - - - - - - - - - - - - - - - - - "
    + "- - - - - - - - - - - - - - - - - - - - - - 0.5 1 1.5 2 2.5 3 3.5 4 4.5 5 5.5 6 6.5 7 7.5 "
    + "8 8.5 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9";
  private const string RecordedShut =
    "9 9 9 9 9 9 9 9 9 9 - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - "
    + "- - - - - 0.5 1 1.5 2 2.5 3 3.5 4 4.5 5 5.5 6 6.5 7 7.5 8 8.5 9 9 9 9 9 9 9 9 9 9 9 9 9 9 "
    + "9 9 9 9 9 9 9 9 9 - - - - - - - - - - - - 0.5 1 1.5 2 2.5 3 3.5 4 4.5 5 5.5 6 6.5 7 7.5 8 "
    + "8.5 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 9 - - - - - - - - - - - - - - - - - - - - "
    + "- - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - -";

  // The stopper's bit, then the frames run on it.
  private static readonly (bool Open, int Frames)[] Drive =
  [
    (false, 10),
    (true, 40),
    (false, 40),
    (true, 12),
    (false, 40),
    (true, 58),
  ];

  // Fails when a lever clip moves at another pace or to another frame than the animator played, or the ladle is
  // still drawn by an animator.
  [Fact]
  public void The_stopper_shows_the_recorded_frames() {
    var world = new TestWorld();
    LadleSupportTests.StandInto(world, LadleSupportTests.LadlePos);
    ClientTwin twin = ClientTwin.Stand(
      world,
      world.GetBlockEntity(LadleSupportTests.LadlePos)!
    )[0];
    BEBehaviorClipActions clips =
      twin.Twin.GetBehavior<BEBehaviorClipActions>()!;
    var shown = new List<(float Open, float Shut)>();

    foreach ((bool open, int frames) in Drive) {
      var tree = new TreeAttribute();
      LadleSupportTests.Ladle(world).ToTreeAttributes(tree);
      tree.SetBool("stopperOpen", open);
      twin.Twin.FromTreeAttributes(tree, world.World);
      for (int i = 0; i < frames; i++) {
        twin.Frames(1f / 60f, 1);
        shown.Add((Frame(clips, "open"), Frame(clips, "shut")));
      }
    }

    Assert.Null(twin.Animator);
    Assert.NotNull(clips.Motion);
    float[] recordedOpen = Read(RecordedOpen);
    float[] recordedShut = Read(RecordedShut);
    Assert.Equal(recordedOpen.Length, shown.Count);
    for (int i = 0; i < shown.Count; i++)
      Assert.True(
        Math.Abs(recordedOpen[i] - shown[i].Open) < 0.25f
          && Math.Abs(recordedShut[i] - shown[i].Shut) < 0.25f,
        $"step {i}: recorded {recordedOpen[i]} and {recordedShut[i]}, shown {shown[i]}"
      );
  }

  // Fails when the surface renderer built for the old block stays after an exchange, turned as that block was.
  [Fact]
  public void An_exchange_builds_the_surface_again() {
    var world = new TestWorld();
    LadleSupportTests.StandInto(world, LadleSupportTests.LadlePos);
    var drawn = (BlockEntityLadle)
      ClientTwin.Stand(world, LadleSupportTests.Ladle(world))[0].Twin;
    object before = ReflectionHelpers.GetField(drawn, "_surface")!;

    drawn.OnExchanged(drawn.Block);

    object after = ReflectionHelpers.GetField(drawn, "_surface")!;
    Assert.NotSame(before, after);
    world
      .ClientApi.Event.Received(1)
      .UnregisterRenderer((IRenderer)before, EnumRenderStage.Opaque);
    world
      .ClientApi.Event.Received(1)
      .RegisterRenderer((IRenderer)after, EnumRenderStage.Opaque);
  }

  // Fails when the motion layer draws the bath's surface panels, which the surface renderer draws at the
  // bath's height.
  [Fact]
  public void The_motion_layer_leaves_the_surface_panels_out() {
    var world = new TestWorld();
    LadleSupportTests.StandInto(world, LadleSupportTests.LadlePos);
    BlockEntityLadle ladle = LadleSupportTests.Ladle(world);
    world.RegisterItem("game:ingot-iron", 1500f);
    int taken = ladle.Receive(
      ExpandedLib.Industry.Molten.MoltenMetal.CreateStack(
        world.World,
        "game:ingot-iron",
        1500f
      )!,
      28400,
      1500f
    );
    Assert.True(taken > 0);
    ClientTwin twin = ClientTwin.Stand(world, ladle)[0];
    var drawn = (BlockEntityLadle)twin.Twin;

    string[] composed = drawn
      .GetBehavior<BEBehaviorClipActions>()!
      .Compose!(null)!;

    Assert.NotEmpty(BlockLadle.MetalSurfaceElements);
    Assert.Subset(
      drawn.DrawnNow.ToHashSet(),
      BlockLadle.MetalSurfaceElements.ToHashSet()
    );
    Assert.Empty(composed.Intersect(BlockLadle.MetalSurfaceElements));
    Assert.Empty(composed.Intersect(BlockLadle.SlagSurfaceElements));
    Assert.Equal(
      drawn.DrawnNow.Length - BlockLadle.MetalSurfaceElements.Count,
      composed.Length
    );
  }

  // Fails when the motion layer poses the lever or the stopper elsewhere than the animator does at the same
  // frame.
  [Fact]
  public void The_lever_and_stopper_poses_are_the_animators() {
    Shape shape = Read();
    var elements = shape.CollectAndResolveReferences(null, "ladle");
    shape.ResolveAndFindJoints(null, "ladle", elements);
    ShapeMotion motion = ShapeMotion.From(Read());

    foreach (string clip in new[] { "open", "shut" }) {
      var animator = new ClientAnimator(
        () => 1,
        shape.Animations,
        shape.Elements,
        shape.JointsById
      );
      var playing = new Dictionary<string, AnimationMetaData> {
        [clip] = new AnimationMetaData {
          Code = clip,
          Animation = clip,
          AnimationSpeed = 0,
        }.Init(),
      };
      for (float frame = 0f; frame <= 9f; frame += 0.5f) {
        animator.OnFrame(playing, 0f);
        animator.GetAnimationState(clip).BlendedWeight = 1f;
        animator.GetAnimationState(clip).CurrentFrame = frame;
        animator.OnFrame(playing, 0f);
        MotionState state = MotionState.At(clip, frame);

        foreach (
          string name in new[]
          {
            "Lever",
            "LeverGrip",
            "Stopper",
            "StopperHead",
          }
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
            Vector3 at = Vector3.Transform(point, motion.Pose(state, name));
            Assert.True(
              Vector3.Distance(expected, at) < 0.01f,
              $"{name} at {clip} {frame}: the animator puts {point} at {expected}, we at {at}"
            );
          }
        }
      }
    }
  }

  private static Shape Read() =>
    JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes", "molten", "ladle.json")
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

  // -1 for a clip not drawn.
  private static float Frame(BEBehaviorClipActions clips, string clip) =>
    clips.Drawn.Any(c => c.Clip == clip)
      ? clips.Drawn.First(c => c.Clip == clip).Frame
      : -1f;

  private static float[] Read(string recorded) =>
    [
      .. recorded
        .Split(' ')
        .Select(f =>
          f == "-" ? -1f : float.Parse(f, CultureInfo.InvariantCulture)
        ),
    ];
}
