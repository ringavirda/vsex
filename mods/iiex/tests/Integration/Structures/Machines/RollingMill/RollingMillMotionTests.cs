using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The rolling mill on the motion layer: the poses it draws against the game's animator.</summary>
public class RollingMillMotionTests {
  private static string Json() =>
    File.ReadAllText(
      Path.Combine(
        RepoPaths.Assets("iiex"),
        "shapes",
        "forming",
        "rollingmill.json"
      )
    );

  private static Shape Read() => JsonConvert.DeserializeObject<Shape>(Json())!;

  private static string[] Keyed() =>
    [
      .. JObject.Parse(Json())["animations"]!
        .SelectMany(a => a["keyframes"]!)
        .SelectMany(k => ((JObject)k["elements"]!).Properties())
        .Select(p => p.Name)
        .Distinct(),
    ];

  private static void Turn(
    TestWorld world,
    BlockEntityRollingMill mill,
    float angle
  ) {
    MpRunAngles angles = MpRunAngles.For(world.ClientApi);
    angles.Receive(
      new MpRunAnglePacket {
        X = [mill.Pos.X],
        Y = [mill.Pos.Y],
        Z = [mill.Pos.Z],
        Slot = [0],
        Angle = [angle],
        Speed = [0f],
      },
      0
    );
    angles.Advance(1f / 60f, 0);
  }

  // Fails when the drawn clips leave out the cycle or a gap clip, hold the cycle at another frame than the run's
  // angle gives, or weigh a gap between two rungs as one of them.
  [Fact]
  public void The_drawn_poses_are_the_animators() {
    var (world, server, twin) = MotionMills.MotionTwin();
    using var scope = world;
    var mill = (BlockEntityRollingMill)twin.Twin;
    mill.GetBehavior<BEBehaviorTurningParts>()!
      .SetRun(0, NodeKey.Centre(mill.Pos), 1f);
    BEBehaviorMotion motion = mill.GetBehavior<BEBehaviorMotion>()!;

    Shape shape = Read();
    var elements = shape.CollectAndResolveReferences(null, "rollingmill");
    shape.ResolveAndFindJoints(null, "rollingmill", elements);
    var animator = new ClientAnimator(
      () => 1,
      shape.Animations,
      shape.Elements,
      shape.JointsById
    );
    var playing = new[] { MillPose.Cycle }
      .Concat(MillPose.GapClips)
      .ToDictionary(
        c => c,
        c =>
          new AnimationMetaData {
            Code = c,
            Animation = c,
            AnimationSpeed = 0,
            EaseInSpeed = 0,
            EaseOutSpeed = 0,
            BlendMode = EnumAnimationBlendMode.Add,
          }.Init()
      );
    var weights = new float[MillPose.GapClips.Length];
    string[] names = Keyed();
    bool between = false;

    Assert.True(
      server.TryFitRollSet(
        RollingMillGapTests.RollSet(world, "flatwide"),
        out _
      )
    );
    Assert.True(twin.Sync());
    for (int i = 0; i < 200; i++) {
      // Down to the narrowest rung and back to the widest, travelling between.
      if (i is 10 or 120) {
        for (int s = 0; s < 6; s++)
          server.TryMoveRollGap(i == 10 ? -1 : 1);
        Assert.True(twin.Sync());
      }
      Turn(world, mill, i * 0.13f - 9f);
      ((IRenderer)mill).OnRenderFrame(1f / 60f, EnumRenderStage.Before);
      MillPose.GapWeights(mill.DrawnGap, weights);
      between |= weights.Count(w => w > 0.1f) == 2;

      animator.OnFrame(playing, 0f);
      foreach (string code in playing.Keys)
        animator.GetAnimationState(code).BlendedWeight = 1f;
      animator.GetAnimationState(MillPose.Cycle).CurrentFrame =
        MillPose.CycleFrame(mill.ShapeAngleRad());
      for (int g = 0; g < weights.Length; g++)
        animator.GetAnimationState(MillPose.GapClips[g]).BlendedWeight =
          weights[g];
      animator.OnFrame(playing, 0f);

      var posed = new Dictionary<string, ElementPose>();
      void Walk(IEnumerable<ElementPose>? level) {
        foreach (ElementPose pose in level ?? []) {
          posed[pose.ForElement.Name] = pose;
          Walk(pose.ChildElementPoses);
        }
      }
      Walk(animator.RootPoses);

      foreach (string name in names) {
        Matrix4x4 game =
          Matrix(posed[name].ForElement.inverseModelTransform!)
          * Matrix(posed[name].AnimModelMatrix);
        Matrix4x4 ours = motion.PoseOf(name);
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
          Vector3 at = Vector3.Transform(point, ours);
          Assert.True(
            Vector3.Distance(expected, at) < 0.01f,
            $"{name} at {i}: the animator puts {point} at {expected}, we at {at}"
          );
        }
      }
    }
    Assert.True(between, "no frame stood between two rungs");
  }

  // Fails when a mill at rest is posed again, or its drawn state is made anew each frame.
  [Fact]
  public void A_mill_at_rest_computes_no_pose_and_makes_no_state() {
    var (world, _, twin) = MotionMills.MotionTwin();
    using var scope = world;
    var mill = (BlockEntityRollingMill)twin.Twin;
    BEBehaviorMotion motion = mill.GetBehavior<BEBehaviorMotion>()!;
    MotionRenderer renderer = MotionRenderer.For(world.ClientApi);
    void Frame() {
      ((IRenderer)mill).OnRenderFrame(1f / 60f, EnumRenderStage.Before);
      renderer.OnRenderFrame(1f / 60f, EnumRenderStage.Before);
      foreach (MotionPart part in motion.Parts)
        part.Moved();
    }
    Frame();
    MotionState drawn = mill.DrawnMotion();
    long poses = PoseCounter.Count;

    for (int i = 0; i < 10; i++)
      Frame();

    Assert.NotEmpty(motion.Parts);
    Assert.Equal(0, PoseCounter.Count - poses);
    Assert.Same(drawn, mill.DrawnMotion());
  }

  // Fails when a frame of turning rolls parses the fitted set again, or a sounding loop makes its point again.
  [Fact]
  public void A_turning_mill_allocates_nothing_in_its_frame() {
    var (world, server, twin) = MotionMills.MotionTwin();
    using var scope = world;
    var mill = (BlockEntityRollingMill)twin.Twin;
    Assert.True(
      server.TryFitRollSet(
        RollingMillGapTests.RollSet(world, "flatwide"),
        out _
      )
    );
    Assert.True(twin.Sync());
    var turning = mill.GetBehavior<BEBehaviorTurningParts>()!;
    turning.SetRun(0, NodeKey.Centre(mill.Pos), 1f);
    MpRunAngles
      .For(world.ClientApi)
      .Receive(
        new MpRunAnglePacket {
          X = [mill.Pos.X],
          Y = [mill.Pos.Y],
          Z = [mill.Pos.Z],
          Slot = [0],
          Angle = [0f],
          Speed = [2f],
        },
        0
      );
    ReflectionHelpers.SetField(mill, "_driveRadS", 2f);
    var sound = new Quiet<ILoadedSound>().Answer("IsPlaying", true);
    mill.Api = new Quiet<ICoreClientAPI>()
      .Answer("Side", EnumAppSide.Client)
      .Answer("ObjectCache", world.ClientApi.ObjectCache)
      .Answer("Assets", world.ClientApi.Assets)
      .Answer(
        "World",
        new Quiet<IClientWorldAccessor>()
          .Answer("LoadSound", sound.Object)
          .Object
      )
      .Object;
    turning.Api = mill.Api;
    long Allocated() {
      for (int i = 0; i < 4; i++)
        ((IRenderer)mill).OnRenderFrame(1f / 60f, EnumRenderStage.Before);
      long before = GC.GetAllocatedBytesForCurrentThread();
      for (int i = 0; i < 60; i++)
        ((IRenderer)mill).OnRenderFrame(1f / 60f, EnumRenderStage.Before);
      return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    Assert.NotEqual(0f, turning.SpeedRadS(0));
    Assert.Equal(0, Allocated());

    // With stock under the rolls.
    ReflectionHelpers.SetField(mill, "_remaining", 8f);
    Assert.True(mill.IsRolling);
    Assert.Equal(0, Allocated());
  }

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
