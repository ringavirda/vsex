using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Motion;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using Newtonsoft.Json;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The drilling machine on the motion layer: the poses it draws against the game's animator, and the piece
/// that rides its bed.</summary>
[Collection(IiexWorldCollection.Name)]
public class DrillPressMotionTests : IClassFixture<IiexWorld> {
  private const string Mounted = "iiex:castlinegearblank-16";

  private readonly DrillPressStationTests _station;

  public DrillPressMotionTests(IiexWorld shared) {
    _station = new DrillPressStationTests(shared);
  }

  private static Shape Read() =>
    JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "drillingpress.json"
        )
      )
    )!;

  // Fails when the drawn clips leave out the cycle or the bed's clip, or hold either at another frame than the
  // animator played it.
  [Theory]
  [InlineData(null, 0)]
  [InlineData("drilldown", 90)]
  [InlineData("feed-d6", 180)]
  [InlineData("feed-line16", 270)]
  public void The_drawn_poses_are_the_animators(string? job, int angleDeg) {
    Shape shape = Read();
    var elements = shape.CollectAndResolveReferences(null, "drillingpress");
    shape.ResolveAndFindJoints(null, "drillingpress", elements);
    var animator = new ClientAnimator(
      () => 1,
      shape.Animations,
      shape.Elements,
      shape.JointsById
    );
    ShapeMotion motion = ShapeMotion.From(Read());
    int cycleFrames = motion.Frames(HeldToolPose.Cycle);
    var playing = new[]
    {
      HeldToolPose.Cycle,
      job ?? HeldToolPose.Idle,
    }.ToDictionary(
      c => c,
      c =>
        new AnimationMetaData {
          Code = c,
          Animation = c,
          AnimationSpeed = 0,
        }.Init()
    );

    for (int i = 0; i < 200; i++) {
      float angle = i * 0.11f - 7f;
      // Up, back to the start and up again, as a piece turned over is fed.
      float fraction = i % 100 / 99f;
      animator.OnFrame(playing, 0f);
      foreach (string code in playing.Keys)
        animator.GetAnimationState(code).BlendedWeight = 1f;
      animator.GetAnimationState(HeldToolPose.Cycle).CurrentFrame =
        HeldToolPose.CycleFrame(
          angle,
          1,
          angleDeg,
          EnumAxis.Z,
          BlockEntityDrillingPress.CycleFramesPerTurn,
          cycleFrames
        );
      float fed = job is null
        ? 0f
        : HeldToolPose.JobFrame(fraction, motion.Frames(job));
      if (job != null)
        animator.GetAnimationState(job).CurrentFrame = fed;
      animator.OnFrame(playing, 0f);

      MotionState drawn = BlockEntityDrillingPress.DrawnClips(
        angle,
        angleDeg,
        cycleFrames,
        job is null ? null : MotionState.At(job, fed)
      );

      foreach (
        string name in new[]
        {
          "Shaft2",
          "Shaft5",
          "Cube139",
          "Spindle",
          "Sleeve",
          "HandleDrill",
          "Bed",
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
          Vector3 at = Vector3.Transform(point, motion.Pose(drawn, name));
          Assert.True(
            Vector3.Distance(expected, at) < 0.01f,
            $"{name} at {i}: the animator puts {point} at {expected}, we at {at}"
          );
        }
      }
    }
  }

  // Fails when the attachment's parent is ignored, when the piece is not handed to the behaviour, when a sync that
  // changes nothing drawn makes the piece's mesh again, or when the reach box ends at the mesh at rest.
  [Fact]
  public void The_mounted_piece_rides_the_bed() {
    TestWorld world = _station.World;
    world.ClientTesselates = true;
    world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    DrillPressStationTests.Stand s = _station.Stood("feed-line16");
    var twin = (BlockEntityDrillingPress)
      ClientTwin.Stand(world, s.Press)[0].Twin;
    BEBehaviorMotion motion = twin.GetBehavior<BEBehaviorMotion>()!;
    Assert.Empty(Carried(twin));

    s.Press.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = new(
      world.World.GetItem(new AssetLocation(Mounted))
        ?? world.RegisterItem(Mounted)
    );
    var sent = new TreeAttribute();
    s.Press.ToTreeAttributes(sent);
    twin.FromTreeAttributes(sent, world.ClientApi.World);

    MotionAttachment piece = Assert.Single(Carried(twin));
    Assert.Equal("Bed", piece.Element);
    Assert.Same(piece, Assert.Single(Carried(twin)));
    Drawn(world, motion);
    Assert.Contains(motion.Parts, p => ReferenceEquals(p.Mesh, piece.Mesh));

    ShapeMotion bed = ShapeMotion.From(Read());
    for (int frame = 0; frame < bed.Frames("feed-line16"); frame++) {
      Matrix4x4 path = bed.Pose(MotionState.At("feed-line16", frame), "Bed");
      for (int v = 0; v < piece.Mesh.VerticesCount * 3; v += 3) {
        Vector3 at =
          Vector3.Transform(
            new Vector3(
              piece.Mesh.xyz[v],
              piece.Mesh.xyz[v + 1],
              piece.Mesh.xyz[v + 2]
            ) * 16f,
            path
          ) / 16f;
        Assert.True(
          piece.Reach!.Contains(at.X, at.Y, at.Z),
          $"frame {frame}: {at} leaves the reach"
        );
      }
    }
  }

  // Fails when the piece is carried with no glow (mutant: Rides gives it none) or its temperature is read once or only
  // when set (mutants: MountedGlow keeps its first reading, or its reading leaves out TotalHours).
  [Fact]
  public void A_hot_mounted_piece_glows_as_it_cools() {
    TestWorld world = _station.World;
    world.ClientTesselates = true;
    world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    DrillPressStationTests.Stand s = _station.Stood("feed-line16");
    var twin = (BlockEntityDrillingPress)
      ClientTwin.Stand(world, s.Press)[0].Twin;
    BEBehaviorMotion motion = twin.GetBehavior<BEBehaviorMotion>()!;
    s.Press.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = new(
      world.World.GetItem(new AssetLocation(Mounted))
        ?? world.RegisterItem(Mounted)
    );
    var sent = new TreeAttribute();
    s.Press.ToTreeAttributes(sent);
    twin.FromTreeAttributes(sent, world.ClientApi.World);
    MeshData carried = Assert.Single(Carried(twin)).Mesh;
    Drawn(world, motion);

    ItemStack held = twin.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack!;
    foreach (float temp in new[] { 900f, 700f, 20f }) {
      held.Collectible.SetTemperature(world.World, held, temp);
      Drawn(world, motion);
      Assert.Equal(
        temp > 20f ? temp : null,
        motion.Parts.Single(p => ReferenceEquals(p.Mesh, carried)).WorkTempC
      );
    }

    held.Collectible.SetTemperature(world.World, held, 900f);
    Drawn(world, motion);
    world.AdvanceHours(1);
    Drawn(world, motion);
    Assert.InRange(
      motion
        .Parts.Single(p => ReferenceEquals(p.Mesh, carried))
        .WorkTempC!.Value,
      HeatGlow.ColdC,
      899f
    );
  }

  // Fails when the attachment's place leaves the turn-over out.
  [Fact]
  public void The_turned_piece_rides_upside_down() {
    TestWorld world = _station.World;
    world.ClientTesselates = true;
    DrillPressStationTests.Stand s = _station.Stood("feed-line16");
    var twin = (BlockEntityDrillingPress)
      ClientTwin.Stand(world, s.Press)[0].Twin;
    s.Press.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = new(
      world.World.GetItem(new AssetLocation(Mounted))
        ?? world.RegisterItem(Mounted)
    );
    var sent = new TreeAttribute();
    s.Press.ToTreeAttributes(sent);
    twin.FromTreeAttributes(sent, world.ClientApi.World);
    Assert.True(Assert.Single(Carried(twin)).Place!().IsIdentity);

    sent.SetBool("toolTurned", true);
    twin.FromTreeAttributes(sent, world.ClientApi.World);

    Matrix4x4 place = Assert.Single(Carried(twin)).Place!();
    Assert.True(
      Vector3.Distance(
        Vector3.TransformNormal(Vector3.UnitY, place),
        -Vector3.UnitY
      ) < 0.001f,
      $"up is now {Vector3.TransformNormal(Vector3.UnitY, place)}"
    );
  }

  // Fails when the piece is turned over in another order than the animator's bed carried it, or leaves the bed's
  // pose out.
  [Fact]
  public void The_turned_over_job_is_drawn_as_the_animator_carried_it() {
    TestWorld world = _station.World;
    world.ClientTesselates = true;
    world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    DrillPressStationTests.Stand s = _station.Stood("feed-line16", 0.5f);
    var twin = (BlockEntityDrillingPress)
      ClientTwin.Stand(world, s.Press)[0].Twin;
    BEBehaviorMotion motion = twin.GetBehavior<BEBehaviorMotion>()!;
    s.Press.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = new(
      world.World.GetItem(new AssetLocation(Mounted))
        ?? world.RegisterItem(Mounted)
    );
    var sent = new TreeAttribute();
    s.Press.ToTreeAttributes(sent);
    twin.FromTreeAttributes(sent, world.ClientApi.World);
    Drawn(world, motion);

    var (stack, anchor, _, turn) = ((
      ItemStack,
      MachineAnchor,
      string?,
      Vector3
    ))
      typeof(BlockEntityMachineTool)
        .GetMethod("Mounted", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(twin, null)!;
    MeshData raw = MachineToolRenderer.PieceMesh(
      world.ClientApi,
      world.ClientApi.Tesselator,
      stack
    )!;
    MeshData carried = Carried(twin)[0].Mesh;
    Assert.NotEqual(0, raw.VerticesCount);

    Shape shape = Read();
    var elements = shape.CollectAndResolveReferences(null, "drillingpress");
    shape.ResolveAndFindJoints(null, "drillingpress", elements);
    var animator = new ClientAnimator(
      () => 1,
      shape.Animations,
      shape.Elements,
      shape.JointsById
    );
    var playing = new Dictionary<string, AnimationMetaData> {
      ["feed-line16"] = new AnimationMetaData {
        Code = "feed-line16",
        Animation = "feed-line16",
        AnimationSpeed = 0,
      }.Init(),
    };
    int frames = ShapeMotion.From(Read()).Frames("feed-line16");

    // Cut from the first side, turned over with the bit raised, then cut from the other.
    var job = Enumerable
      .Range(0, 11)
      .Select(i => (Turned: false, Fed: i / 20f, Over: 1f))
      .Concat(
        Enumerable
          .Range(0, 21)
          .Select(i => (Turned: true, Fed: 0f, Over: i / 20f))
      )
      .Concat(
        Enumerable
          .Range(0, 21)
          .Select(i => (Turned: true, Fed: i / 20f, Over: 1f))
      );
    foreach (var (turned, fed, over) in job) {
      sent.SetBool("toolTurned", turned);
      twin.FromTreeAttributes(sent, world.ClientApi.World);
      Field(typeof(BlockEntityHeldTool), "_fed").SetValue(twin, fed);
      Field(typeof(BlockEntityDrillingPress), "_over").SetValue(twin, over);
      MotionRenderer
        .For(world.ClientApi)
        .OnRenderFrame(0f, EnumRenderStage.Before);

      animator.OnFrame(playing, 0f);
      RunningAnimation state = animator.GetAnimationState("feed-line16");
      state.BlendedWeight = 1f;
      state.CurrentFrame = HeldToolPose.JobFrame(fed, frames);
      animator.OnFrame(playing, 0f);
      ElementPose pose = All(animator.RootPoses)
        .Single(p => p.ForElement == elements[anchor.Parent!]);
      float[] bed = Mat4f.Mul(
        Mat4f.Create(),
        pose.AnimModelMatrix,
        elements[anchor.Parent!].inverseModelTransform
      );
      if (twin.TurnedOver(anchor, turn) is { } flipped)
        bed = Mat4f.Mul(Mat4f.Create(), bed, flipped);
      Matrix4x4 game = Matrix(
        MachineAnchors.Compose(anchor, new Vec3f(), null, 0f, bed, turn)
      );

      Matrix4x4 ours = motion
        .Parts.Single(p => ReferenceEquals(p.Mesh, carried))
        .Moved();
      for (int v = 0; v < raw.VerticesCount * 3; v += 3) {
        Vector3 expected = Vector3.Transform(Vertex(raw, v), game);
        Vector3 at = Vector3.Transform(Vertex(carried, v), ours);
        Assert.True(
          Vector3.Distance(expected, at) < 0.001f,
          $"turned {turned}, fed {fed}, over {over}: the animator puts the piece at {expected}, we at {at}"
        );
      }
    }
  }

  private static Vector3 Vertex(MeshData mesh, int at) =>
    new(mesh.xyz[at], mesh.xyz[at + 1], mesh.xyz[at + 2]);

  private static FieldInfo Field(System.Type type, string name) =>
    type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;

  // Fails when an exchange of the block leaves the parts of the old facing drawn.
  [Fact]
  public void An_exchanged_block_draws_its_own_parts() {
    TestWorld world = _station.World;
    world.ClientTesselates = true;
    world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    DrillPressStationTests.Stand s = _station.Stood();
    var twin = (BlockEntityDrillingPress)
      ClientTwin.Stand(world, s.Press)[0].Twin;
    BEBehaviorMotion motion = twin.GetBehavior<BEBehaviorMotion>()!;
    Drawn(world, motion);
    var before = motion.Parts.Select(p => p.Mesh).ToList();
    Assert.NotEmpty(before);

    twin.OnExchanged(
      world.World.GetBlock(new AssetLocation("iiex:forming-drillingpress-e"))
    );
    Drawn(world, motion);

    Assert.NotEqual(before, motion.Parts.Select(p => p.Mesh).ToList());
  }

  // The chunk takes the body, and the next frame shows what goes with it.
  private static void Drawn(TestWorld world, BEBehaviorMotion motion) {
    motion.OnTesselation(
      Substitute.For<ITerrainMeshPool>(),
      world.DrawTesselator
    );
    MotionRenderer
      .For(world.ClientApi)
      .OnRenderFrame(0f, EnumRenderStage.Before);
  }

  private static IReadOnlyList<MotionAttachment> Carried(
    BlockEntityMachineTool press
  ) =>
    (IReadOnlyList<MotionAttachment>)
      typeof(BlockEntityMachineTool)
        .GetMethod(
          "PieceAttachments",
          BindingFlags.Instance | BindingFlags.NonPublic
        )!
        .Invoke(press, null)!;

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
