using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Motion;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Newtonsoft.Json;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lathe on the motion layer: the poses it draws against the game's animator, the piece that turns with
/// its spindle, and what a frame at rest costs.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheMotionTests : IClassFixture<IiexWorld> {
  private const string Mounted = "iiex:castrollerblank";

  private readonly LatheStationTests _stations;
  private readonly TestWorld _world;

  public LatheMotionTests(IiexWorld shared) {
    _stations = new LatheStationTests(shared);
    _world = shared.World;
  }

  private static Shape Read() =>
    JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "lathe.json"
        )
      )
    )!;

  // Fails when the drawn clips leave out the cycle or the feed clip, or hold either at another frame than the
  // lathe's (mutant: DrawnMotion answers the feed clip at _frame + 1).
  [Fact]
  public void The_drawn_poses_are_the_animators() {
    Shape shape = Read();
    var elements = shape.CollectAndResolveReferences(null, "lathe");
    shape.ResolveAndFindJoints(null, "lathe", elements);
    ShapeMotion motion = ShapeMotion.From(Read());
    string[] keyed =
    [
      .. shape
        .Animations.SelectMany(a => a.KeyFrames)
        .SelectMany(k => k.Elements.Keys)
        .Distinct(),
    ];
    LatheStationTests.Stand s = _stations.Stood();
    BEBehaviorMotion layer = s.Lathe.GetBehavior<BEBehaviorMotion>()!;

    foreach (string clip in shape.Animations.Select(a => a.Code)) {
      if (clip == LathePose.Cycle)
        continue;
      // A clip stopped on an animator eases out, so each takes a fresh one.
      var animator = new ClientAnimator(
        () => 1,
        shape.Animations,
        shape.Elements,
        shape.JointsById
      );
      var playing = new[] { LathePose.Cycle, clip }.ToDictionary(
        c => c,
        c =>
          new AnimationMetaData {
            Code = c,
            Animation = c,
            AnimationSpeed = 0,
          }.Init()
      );
      for (int i = 0; i < 200; i++) {
        float cycle = i * 0.37f % LathePose.CycleFrames;
        // Out, back to the start and out again, as a piece turned over is cut.
        float frame = i % 100 / 99f * (motion.Frames(clip) - 1);
        ReflectionHelpers.SetField(s.Lathe, "_cycleFrame", cycle);
        ReflectionHelpers.SetField(s.Lathe, "_active", clip);
        ReflectionHelpers.SetField(s.Lathe, "_frame", frame);
        animator.OnFrame(playing, 0f);
        foreach (string code in playing.Keys)
          animator.GetAnimationState(code).BlendedWeight = 1f;
        animator.GetAnimationState(LathePose.Cycle).CurrentFrame = cycle;
        animator.GetAnimationState(clip).CurrentFrame = frame;
        animator.OnFrame(playing, 0f);

        foreach (string name in keyed) {
          ElementPose pose = All(animator.RootPoses)
            .Single(p => p.ForElement == elements[name]);
          Matrix4x4 game =
            Matrix(elements[name].inverseModelTransform!)
            * Matrix(pose.AnimModelMatrix);
          Matrix4x4 ours = layer.PoseOf(name);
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
              $"{clip} {name} at {i}: the animator puts {point} at {expected}, we at {at}"
            );
          }
        }
      }
    }
  }

  // Fails when the piece is carried with no glow (mutant: Rides gives it none) or its temperature is read once or only
  // when set (mutants: MountedGlow keeps its first reading, or its reading leaves out TotalHours).
  [Fact]
  public void A_hot_mounted_piece_glows_as_it_cools() {
    _world.ClientTesselates = true;
    _world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    LatheStationTests.Stand s = _stations.Stood();
    var twin = (BlockEntityLathe)ClientTwin.Stand(_world, s.Lathe)[0].Twin;
    BEBehaviorMotion motion = twin.GetBehavior<BEBehaviorMotion>()!;
    s.Lathe.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = new(
      _world.World.GetItem(new AssetLocation(Mounted))
        ?? _world.RegisterItem(Mounted)
    );
    var sent = new TreeAttribute();
    s.Lathe.ToTreeAttributes(sent);
    twin.FromTreeAttributes(sent, _world.ClientApi.World);
    Drawn(motion);
    MeshData carried = (
      (IReadOnlyList<MotionAttachment>)
        Method("PieceAttachments").Invoke(twin, null)!
    )[0].Mesh;

    ItemStack held = twin.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack!;
    foreach (float temp in new[] { 900f, 700f, 20f }) {
      held.Collectible.SetTemperature(_world.World, held, temp);
      Drawn(motion);
      Assert.Equal(
        temp > 20f ? temp : null,
        motion.Parts.Single(p => ReferenceEquals(p.Mesh, carried)).WorkTempC
      );
    }

    held.Collectible.SetTemperature(_world.World, held, 900f);
    Drawn(motion);
    _world.AdvanceHours(1);
    Drawn(motion);
    Assert.InRange(
      motion
        .Parts.Single(p => ReferenceEquals(p.Mesh, carried))
        .WorkTempC!.Value,
      HeatGlow.ColdC,
      899f
    );
  }

  // Fails when the carried piece stands still while the spindle turns, or turns about another line (mutant: Rides
  // hands SpindlePlace an angle of 0).
  [Fact]
  public void The_mounted_piece_turns_with_the_spindle() {
    _world.ClientTesselates = true;
    _world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    LatheStationTests.Stand s = _stations.Stood();
    var twin = (BlockEntityLathe)ClientTwin.Stand(_world, s.Lathe)[0].Twin;
    BEBehaviorMotion motion = twin.GetBehavior<BEBehaviorMotion>()!;
    s.Lathe.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = new(
      _world.World.GetItem(new AssetLocation(Mounted))
        ?? _world.RegisterItem(Mounted)
    );
    var sent = new TreeAttribute();
    s.Lathe.ToTreeAttributes(sent);
    twin.FromTreeAttributes(sent, _world.ClientApi.World);
    Drawn(motion);

    var (stack, anchor, _, turn) = ((
      ItemStack,
      MachineAnchor,
      string?,
      Vector3
    ))
      Method("Mounted").Invoke(twin, null)!;
    var spindle = (
      (MachineKind)
        typeof(BlockEntityMachineTool)
          .GetProperty("Kind", BindingFlags.Instance | BindingFlags.NonPublic)!
          .GetValue(twin)!
    ).Spindle!;
    MeshData raw = MachineToolRenderer.PieceMesh(
      _world.ClientApi,
      _world.ClientApi.Tesselator,
      stack
    )!;
    MeshData carried = (
      (IReadOnlyList<MotionAttachment>)
        Method("PieceAttachments").Invoke(twin, null)!
    )[0].Mesh;
    Assert.NotEqual(0, raw.VerticesCount);

    foreach (float cycle in new[] { 0f, 4f, 11.5f, 22f }) {
      ReflectionHelpers.SetField(twin, "_cycleFrame", cycle);
      float angle = (float)
        ReflectionHelpers.GetProperty(twin, "SpindleAngleRad")!;
      Matrix4x4 game = Matrix(
        MachineAnchors.Compose(anchor, new Vec3f(), spindle, angle, null, turn)
      );
      Matrix4x4 ours = motion
        .Parts.Single(p => ReferenceEquals(p.Mesh, carried))
        .Moved();
      for (int v = 0; v < raw.VerticesCount * 3; v += 3) {
        Vector3 expected = Vector3.Transform(Vertex(raw, v), game);
        Vector3 at = Vector3.Transform(Vertex(carried, v), ours);
        Assert.True(
          Vector3.Distance(expected, at) < 0.001f,
          $"cycle {cycle}: the renderer puts the piece at {expected}, we at {at}"
        );
      }
    }
  }

  // Fails when a frame of a lathe at rest allocates (mutant: OnRenderFrame redraws on every frame).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_lathe_at_rest_allocates_nothing_on_a_frame(bool mounted) {
    LatheStationTests.Stand s = _stations.Stood();
    if (mounted)
      _stations.Mount(s);
    var twin = (BlockEntityLathe)ClientTwin.Stand(_world, s.Lathe)[0].Twin;
    for (int i = 0; i < 200; i++)
      twin.OnRenderFrame(0.1f, EnumRenderStage.Before);
    // The world's own api is a substitute, which allocates on every call.
    twin.Api = new Quiet<ICoreClientAPI>()
      .Answer("Side", EnumAppSide.Client)
      .Answer("World", new Quiet<IClientWorldAccessor>().Object)
      .Object;
    twin.OnRenderFrame(0.016f, EnumRenderStage.Before);

    long before = GC.GetAllocatedBytesForCurrentThread();
    for (int i = 0; i < 60; i++)
      twin.OnRenderFrame(0.016f, EnumRenderStage.Before);

    Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
  }

  private void Drawn(BEBehaviorMotion motion) {
    motion.OnTesselation(
      Substitute.For<ITerrainMeshPool>(),
      _world.DrawTesselator
    );
    MotionRenderer
      .For(_world.ClientApi)
      .OnRenderFrame(0f, EnumRenderStage.Before);
  }

  private static MethodInfo Method(string name) =>
    typeof(BlockEntityMachineTool).GetMethod(
      name,
      BindingFlags.Instance | BindingFlags.NonPublic
    )!;

  private static Vector3 Vertex(MeshData mesh, int at) =>
    new(mesh.xyz[at], mesh.xyz[at + 1], mesh.xyz[at + 2]);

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
