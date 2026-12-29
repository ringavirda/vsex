using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy;
using IronIndustryExpanded.Networks.Energy.Shafts.Takeoff;
using IronIndustryExpanded.Networks.Energy.Wheels.Flywheels;
using Newtonsoft.Json;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The flywheels and the take-off on the motion layer: the poses they draw at the angle of their run
/// against the game's animator held at the same frame.</summary>
public class SpinMotionTests {
  private static readonly Vector3[] Points =
  [
    Vector3.Zero,
    new(16, 0, 0),
    new(0, 16, 0),
    new(0, 0, 16),
  ];

  private static ExBlockDef Definition(string machine) =>
    machine switch {
      "flywheel" => BlockFlywheel.Definitions("iiex").Single(),
      "flywheel-large" => BlockFlywheelLarge.Definitions("iiex").Single(),
      _ => BlockTakeoff.Definitions("iiex").Single(),
    };

  // A built machine's client twin whose node reads the run returned, ratio 1.
  private static (ClientTwin Twin, MpRunAngles.Run Run) Stood(
    TestWorld world,
    ExBlockDef def,
    DefinitionCodes.Registered code
  ) {
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    world.Log.Expect(EnumLogType.Warning, "Block or Collectible behavior");
    world.RegisterClass("Animatable", typeof(BEBehaviorAnimatable));
    Block block = world.DefineBlock(def, code);
    var pos = new BlockPos(64, 64, 64);
    world.Accessor.SetBlock(block.Id, pos);
    BlockEntity be = world.GetBlockEntity(pos)!;
    RccFake.Complete(be);
    ClientTwin twin = ClientTwin.Stand(world, be)[0];
    RccFake.Complete(twin.Twin);
    var anchor = new NodeKey(pos.Copy(), 0);
    twin.Twin.GetBehavior<BEBehaviorTurningParts>()!.SetRun(0, anchor, 1f);
    MpRunAngles angles = MpRunAngles.For(world.ClientApi);
    angles.Receive(
      new MpRunAnglePacket {
        X = [pos.X],
        Y = [pos.Y],
        Z = [pos.Z],
        Slot = [0],
        Angle = [0],
        Speed = [0],
      },
      0
    );
    Assert.True(angles.TryGet(anchor, out var run));
    return (twin, run);
  }

  // Fails when a wheel or the take-off is drawn at another frame of its cycle than the angle of its run gives.
  [Theory]
  [InlineData("flywheel", "flywheel", 30, "AxleShaft", "Mass")]
  [InlineData("flywheel-large", "flywheel-large", 30, "AxleShaft", "Mass")]
  [InlineData("takeoff", "takeoff", 108, "MainShaft", "WheelShaft")]
  public void The_drawn_poses_are_the_animators(
    string machine,
    string file,
    int frames,
    string first,
    string second
  ) {
    Shape shape = Read(file);
    var elements = shape.CollectAndResolveReferences(null, file);
    shape.ResolveAndFindJoints(null, file, elements);
    var animator = new ClientAnimator(
      () => 1,
      shape.Animations,
      shape.Elements,
      shape.JointsById
    );
    var playing = new Dictionary<string, AnimationMetaData> {
      ["cycle"] = new AnimationMetaData {
        Code = "cycle",
        Animation = "cycle",
        AnimationSpeed = 0,
      }.Init(),
    };
    ExBlockDef def = Definition(machine);

    foreach (var code in DefinitionCodes.Expand(def)) {
      using var world = new TestWorld();
      var (twin, run) = Stood(world, def, code);
      BEBehaviorMotion motion = twin.Twin.GetBehavior<BEBehaviorMotion>()!;
      // The take-off's clip is three turns of the main, in the sense its placed block gives.
      double perClip =
        machine == "takeoff"
          ? 3 * Math.Tau * RunTurn.Sign(twin.Twin.Block.Shape.rotateY)
          : Math.Tau;

      for (int i = 0; i < 200; i++) {
        double angle = i * 0.11 - 7;
        run.Angle = run.ServerAngle = angle;
        animator.OnFrame(playing, 0f);
        RunningAnimation state = animator.GetAnimationState("cycle");
        state.BlendedWeight = 1f;
        state.CurrentFrame = GameMath.Mod(
          (float)(angle / perClip * frames),
          frames
        );
        animator.OnFrame(playing, 0f);
        MotionState boxes = ((IMotionSource)twin.Twin).Motion!;

        foreach (string name in new[] { first, second }) {
          ElementPose pose = All(animator.RootPoses)
            .Single(p => p.ForElement == elements[name]);
          Matrix4x4 game =
            Matrix(elements[name].inverseModelTransform!)
            * Matrix(pose.AnimModelMatrix);
          Matrix4x4 drawn = motion.PoseOf(name);
          Matrix4x4 boxed = ShapeMotion.From(shape).Pose(boxes, name);
          foreach (Vector3 point in Points) {
            Vector3 expected = Vector3.Transform(point / 16f, game) * 16f;
            foreach (Matrix4x4 ours in new[] { drawn, boxed }) {
              Vector3 at = Vector3.Transform(point, ours);
              Assert.True(
                Vector3.Distance(expected, at) < 0.01f,
                $"{code.Code} {name} at {i}: the animator puts {point} at {expected}, we at {at}"
              );
            }
          }
        }
      }
    }
  }

  // Fails when the pose of a wheel or take-off on a still line moves with the clock, or a frame hands the layer a
  // new state.
  [Theory]
  [InlineData("flywheel", "Mass")]
  [InlineData("flywheel-large", "Mass")]
  [InlineData("takeoff", "WheelShaft")]
  public void A_machine_on_a_still_line_stays_at_rest(
    string machine,
    string part
  ) {
    using var world = new TestWorld();
    ExBlockDef def = Definition(machine);
    var (twin, _) = Stood(world, def, DefinitionCodes.Expand(def).First());
    BEBehaviorMotion motion = twin.Twin.GetBehavior<BEBehaviorMotion>()!;
    Matrix4x4 before = motion.PoseOf(part);
    MotionState state = motion.Motion!;

    for (int round = 0; round < 8; round++) {
      float dt = round % 2 == 0 ? 0.016f : 0.25f;
      (twin.Twin as IRenderer)?.OnRenderFrame(dt, EnumRenderStage.Before);
      twin.Frames(dt, 1);

      Assert.Equal(before, motion.PoseOf(part));
      Assert.Same(state, motion.Motion);
      Assert.Equal(0f, Assert.Single(motion.Motion!.Clips).Frame);
    }
  }

  // Fails when a built wheel or take-off hands the layer nothing to draw, or the large wheel's animatable
  // behaviour starts an animator that draws it a second time.
  [Theory]
  [InlineData("flywheel")]
  [InlineData("flywheel-large")]
  [InlineData("takeoff")]
  public void A_built_machine_is_drawn_by_the_motion_layer_alone(string machine) {
    using var world = new TestWorld { ClientTesselates = true };
    world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    ExBlockDef def = Definition(machine);
    var (twin, _) = Stood(world, def, DefinitionCodes.Expand(def).First());
    BEBehaviorMotion motion = twin.Twin.GetBehavior<BEBehaviorMotion>()!;
    motion.Refresh();

    Assert.True(
      motion.OnTesselation(
        Substitute.For<ITerrainMeshPool>(),
        world.DrawTesselator
      )
    );
    MotionRenderer
      .For(world.ClientApi)
      .OnRenderFrame(0f, EnumRenderStage.Before);

    Assert.NotEmpty(motion.Parts);
    Assert.Null(
      twin.Twin.GetBehavior<BEBehaviorAnimatable>()?.animUtil.animator
    );
  }

  private static Shape Read(string file) =>
    JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "mpenergy",
          file + ".json"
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
