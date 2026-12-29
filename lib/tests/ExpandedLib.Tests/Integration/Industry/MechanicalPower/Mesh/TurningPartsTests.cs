using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>
/// <see cref="BEBehaviorTurningParts"/>: which elements turn, the matrix each instance gets,
/// the draw groups and what goes to the chunk mesh.
/// </summary>
public class TurningPartsTests {
  private static readonly BlockPos Here = new(0, 64, 0);
  private static readonly BlockPos Anchor = new(9, 9, 9);

  private static float[] Run(
    TestWorld world,
    ClientTwin twin,
    double angle,
    float nodeRatio = 1f
  ) {
    TurningFixtures.NameRun(twin, Anchor, nodeRatio);
    TurningFixtures
      .Angles(world)
      .Receive(TurningFixtures.Packet(Anchor, angle, 0f), 0);
    TurningInstance instance = TurningFixtures.Behavior(twin).Instances[0];
    var block = twin.Twin.Block;
    return BEBehaviorTurningParts.Compose(
      new Vec3f(0f, 0f, 0f),
      new Vec3f(block.Shape.rotateX, block.Shape.rotateY, block.Shape.rotateZ),
      instance.Part,
      instance.Theta
    );
  }

  private static Vec3f Map(float[] m, float x, float y, float z) =>
    new(
      m[0] * x + m[4] * y + m[8] * z + m[12],
      m[1] * x + m[5] * y + m[9] * z + m[13],
      m[2] * x + m[6] * y + m[10] * z + m[14]
    );

  private static TestWorld DrawingWorld() {
    TestWorld world = TurningFixtures.NewWorld();
    world.ClientTesselates = true;
    return world;
  }

  /// <summary>What the client's motion renderer draws in one frame's opaque pass.</summary>
  private sealed class Draws {
    private readonly ICoreClientAPI _capi;
    private readonly Dictionary<MeshRef, float[]> _written = [];

    /// <summary>The matrix of each instance drawn, from the camera at (0, 64, 0).</summary>
    public List<float[]> Instances { get; } = [];
    public List<string> Calls { get; } = [];

    public Draws(TestWorld world) {
      _capi = world.ClientApi;
      var culler = new FrustumCulling();
      culler.UpdateViewDistance(256);
      double[] identity = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1];
      // A box of 1000 blocks around the origin.
      double[] wide = [.. identity.Select(v => v * 0.001)];
      wide[15] = 1;
      culler.CalcFrustumEquations(new BlockPos(0, 64, 0), wide, identity);
      _capi.Render.DefaultFrustumCuller.Returns(culler);
      IClientPlayer player = Substitute.For<IClientPlayer>();
      player.PlayerUID.Returns("viewer");
      player.Entity.Returns(new EntityPlayer { CameraPos = new(0, 64, 0) });
      _capi.World.Player.Returns(player);
      _capi
        .World.BlockAccessor.GetLightRGBs(
          Arg.Any<int>(),
          Arg.Any<int>(),
          Arg.Any<int>()
        )
        .Returns(new Vec4f(1, 1, 1, 1));
      _capi
        .Render.UploadMesh(Arg.Any<MeshData>())
        .Returns(_ => Substitute.For<MeshRef>());
      _capi
        .Render.When(r => r.UpdateMesh(Arg.Any<MeshRef>(), Arg.Any<MeshData>()))
        .Do(ci => {
          CustomMeshDataPartFloat floats = ci.Arg<MeshData>().CustomFloats;
          _written[ci.Arg<MeshRef>()] = [.. floats.Values.Take(floats.Count)];
        });
      var program = Substitute.For<IShaderProgram>();
      program
        .When(x => x.BindTexture2D(Arg.Is("tex"), Arg.Any<int>(), Arg.Is(0)))
        .Do(ci => Calls.Add($"bind {ci.ArgAt<int>(1)}"));
      _capi.Shader.GetProgramByName("instanced").Returns(program);
      _capi
        .Render.When(r =>
          r.RenderMeshInstanced(Arg.Any<MeshRef>(), Arg.Any<int>())
        )
        .Do(ci => {
          int count = ci.ArgAt<int>(1);
          Calls.Add($"draw x{count}");
          float[] floats = _written[ci.Arg<MeshRef>()];
          for (int i = 0; i < count; i++)
            Instances.Add(floats[(i * 20 + 4)..(i * 20 + 20)]);
        });
    }

    public void Frame() {
      var renderer = MotionRenderer.For(_capi);
      renderer.OnRenderFrame(0.016f, EnumRenderStage.Before);
      renderer.OnRenderFrame(0.016f, EnumRenderStage.Opaque);
    }
  }

  private static string Part(string extra) =>
    "{ \"parts\": [ { \"elements\": [\"Shaft\"]" + extra + " } ] }";

  // Fails when the part's ratio is dropped from the angle, or its sign.
  [Theory]
  [InlineData(1f, 1)]
  [InlineData(2f, 1)]
  [InlineData(0.5f, 1)]
  [InlineData(1f, -1)]
  [InlineData(2f, -1)]
  [InlineData(0.5f, -1)]
  public void A_part_turns_by_the_angle_times_its_ratio_and_sign(
    float ratio,
    int sign
  ) {
    using var world = DrawingWorld();
    Block block = TurningFixtures.Define(
      world,
      "shaft",
      Part($", \"ratio\": {ratio}, \"sign\": {sign}")
    );
    var twin = TurningFixtures.Stand(world, block, Here);

    float[] m = Run(world, twin, 0.7);

    double turn = 0.7 * ratio * sign;
    Vec3f rim = Map(m, 12f / 16, 8f / 16, 8f / 16);
    Assert.Equal(0.5 + 0.25 * System.Math.Cos(turn), rim.X, 4);
    Assert.Equal(0.5 + 0.25 * System.Math.Sin(turn), rim.Y, 4);
    Assert.Equal(0.5, rim.Z, 4);
  }

  // Fails when the node's ratio does not scale the run's angle for its part.
  [Fact]
  public void A_part_on_a_geared_node_turns_by_its_nodes_ratio() {
    using var world = DrawingWorld();
    Block block = TurningFixtures.Define(world, "shaft", Part(""));
    var twin = TurningFixtures.Stand(world, block, Here);

    float[] m = Run(world, twin, 0.4, nodeRatio: -2f);

    Vec3f rim = Map(m, 12f / 16, 8f / 16, 8f / 16);
    Assert.Equal(0.5 + 0.25 * System.Math.Cos(-0.8), rim.X, 4);
    Assert.Equal(0.5 + 0.25 * System.Math.Sin(-0.8), rim.Y, 4);
  }

  // Fails when the part turns about the cell centre instead of its declared axis and pivot.
  [Fact]
  public void A_part_turns_about_its_declared_axis_and_pivot() {
    using var world = DrawingWorld();
    Block block = TurningFixtures.Define(
      world,
      "shaft",
      Part(", \"axis\": \"x\", \"pivot\": [8, 12, 8]")
    );
    var twin = TurningFixtures.Stand(world, block, Here);

    float[] m = Run(world, twin, System.Math.PI / 2);

    Vec3f below = Map(m, 8f / 16, 8f / 16, 8f / 16);
    Assert.Equal(0.5, below.X, 4);
    Assert.Equal(0.75, below.Y, 4);
    Assert.Equal(0.25, below.Z, 4);
  }

  // Fails when the block's rotation is left out of the instance matrix.
  [Fact]
  public void The_blocks_rotation_carries_the_part() {
    using var world = DrawingWorld();
    Block block = TurningFixtures.Define(world, "shaft", Part(""), rotateY: 90);
    var twin = TurningFixtures.Stand(world, block, Here);

    float[] m = Run(world, twin, 0.0);

    Vec3f rim = Map(m, 12f / 16, 8f / 16, 8f / 16);
    Assert.Equal(0.5, rim.X, 4);
    Assert.Equal(0.25, rim.Z, 4);
  }

  // Fails when a camera offset is left out of the matrix.
  [Fact]
  public void The_cell_offset_from_the_camera_moves_the_part() {
    float[] m = BEBehaviorTurningParts.Compose(
      new Vec3f(3f, -2f, 5f),
      new Vec3f(0f, 0f, 0f),
      new TurningPart(["Shaft"]),
      0d
    );

    Vec3f corner = Map(m, 0f, 0f, 0f);
    Assert.Equal(3f, corner.X, 4);
    Assert.Equal(-2f, corner.Y, 4);
    Assert.Equal(5f, corner.Z, 4);
  }

  private static float[] ToEast =>
    ExCellFrames.Turn(BlockFacing.SOUTH, BlockFacing.EAST);

  // Fails when Compose drops the frame.
  [Fact]
  public void A_frame_turns_the_part_onto_its_face() {
    float[] m = BEBehaviorTurningParts.Compose(
      new Vec3f(0f, 0f, 0f),
      new Vec3f(0f, 0f, 0f),
      new TurningPart(["Shaft"], Frame: ToEast),
      0d
    );

    Vec3f p = Map(m, 0.5f, 0.5f, 1f);
    Assert.Equal(1f, p.X, 4);
    Assert.Equal(0.5f, p.Y, 4);
    Assert.Equal(0.5f, p.Z, 4);

    float[] turned = BEBehaviorTurningParts.Compose(
      new Vec3f(0f, 0f, 0f),
      new Vec3f(0f, 0f, 0f),
      new TurningPart(["Shaft"], Frame: ToEast),
      System.Math.PI / 2
    );
    Vec3f q = Map(turned, 0.5f, 1f, 1f);
    Assert.Equal(1f, q.X, 4);
    Assert.Equal(0.5f, q.Y, 4);
    Assert.Equal(1f, q.Z, 4);
  }

  // Fails when Compose applies both the block rotation and the frame.
  [Fact]
  public void A_frame_stands_in_place_of_the_block_rotation() {
    float[] m = BEBehaviorTurningParts.Compose(
      new Vec3f(0f, 0f, 0f),
      new Vec3f(0f, 90f, 0f),
      new TurningPart(["Shaft"], Frame: ToEast),
      0d
    );

    Vec3f p = Map(m, 0.5f, 0.5f, 1f);
    Assert.Equal(1f, p.X, 4);
    Assert.Equal(0.5f, p.Y, 4);
    Assert.Equal(0.5f, p.Z, 4);
  }

  // Fails when the mesh key holds the frame, so parts of two faces draw apart, or the frame does not reach the
  // matrix the renderer writes.
  [Fact]
  public void Parts_on_two_frames_share_a_mesh_and_stand_apart() {
    using var world = DrawingWorld();
    var draws = new Draws(world);
    Block block = TurningFixtures.Define(
      world,
      "shaft",
      TurningFixtures.ShaftPart
    );
    var a = TurningFixtures.Stand(world, block, Here);
    var b = TurningFixtures.Stand(world, block, Here.AddCopy(1, 0, 0));
    float[] west = ExCellFrames.Turn(BlockFacing.SOUTH, BlockFacing.WEST);
    TurningFixtures
      .Behavior(a)
      .UseParts([new TurningPart(["Shaft"], Frame: ToEast)]);
    TurningFixtures
      .Behavior(b)
      .UseParts([new TurningPart(["Shaft"], Frame: west)]);

    draws.Frame();

    Assert.Equal(1, MotionRenderer.For(world.ClientApi).GroupCount);
    Assert.Equal(2, draws.Instances.Count);
    for (int i = 0; i < 3; i++) {
      Assert.Equal(ToEast[i], draws.Instances[0][i], 4);
      Assert.Equal(west[i], draws.Instances[1][i], 4);
    }
  }

  // Fails when the pose the renderer is given leaves out the run's angle or the part's pivot, or keeps an angle
  // the run has left.
  [Fact]
  public void A_part_is_drawn_at_its_runs_angle() {
    using var world = DrawingWorld();
    var draws = new Draws(world);
    Block block = TurningFixtures.Define(
      world,
      "shaft",
      Part(", \"pivot\": [8, 12, 8]"),
      rotateY: 90
    );
    var twin = TurningFixtures.Stand(world, block, Here);
    TurningFixtures.NameRun(twin, Anchor);
    TurningFixtures
      .Angles(world)
      .Receive(TurningFixtures.Packet(Anchor, 0.7, 0f), 0);

    draws.Frame();

    float[] expected = BEBehaviorTurningParts.Compose(
      new Vec3f(Here.X, 0f, Here.Z),
      new Vec3f(0f, 90f, 0f),
      new TurningPart(["Shaft"], Pivot: new Vec3f(8f, 12f, 8f)),
      TurningFixtures.Behavior(twin).Instances[0].Theta
    );
    float[] drawn = Assert.Single(draws.Instances);
    for (int i = 0; i < 16; i++)
      Assert.Equal(expected[i], drawn[i], 4);

    TurningFixtures
      .Angles(world)
      .Receive(TurningFixtures.Packet(Anchor, 3.0, 0f), 0);
    TurningFixtures.Angles(world).Advance(0.1f, 0);
    draws.Instances.Clear();
    draws.Frame();

    float[] turned = BEBehaviorTurningParts.Compose(
      new Vec3f(Here.X, 0f, Here.Z),
      new Vec3f(0f, 90f, 0f),
      new TurningPart(["Shaft"], Pivot: new Vec3f(8f, 12f, 8f)),
      3.0
    );
    float[] after = Assert.Single(draws.Instances);
    for (int i = 0; i < 16; i++)
      Assert.Equal(turned[i], after[i], 4);
  }

  // Fails when a mesh outlives its last part, or is tesselated again while a part holds it.
  [Fact]
  public void A_mesh_is_held_while_a_part_holds_it() {
    using var world = DrawingWorld();
    Block block = TurningFixtures.Define(
      world,
      "shaft",
      TurningFixtures.ShaftPart
    );
    var a = TurningFixtures.Stand(world, block, Here);
    var b = TurningFixtures.Stand(world, block, Here.AddCopy(1, 0, 0));
    MeshData MeshOf(ClientTwin twin) =>
      TurningFixtures.Behavior(twin).Instances[0].Drawn!.Mesh;
    MeshData first = MeshOf(a);
    Assert.Same(first, MeshOf(b));

    a.Twin.OnBlockRemoved();
    TurningFixtures.Behavior(b).UseParts([new TurningPart(["Shaft"])]);
    Assert.Same(first, MeshOf(b));

    b.Twin.OnBlockUnloaded();
    var c = TurningFixtures.Stand(world, block, Here.AddCopy(2, 0, 0));
    Assert.NotSame(first, MeshOf(c));
  }

  // Fails when the group key holds the block code, so blocks that share a shape draw apart.
  [Fact]
  public void Blocks_sharing_a_shape_draw_as_one_group() {
    using var world = DrawingWorld();
    var draws = new Draws(world);
    Block ns = TurningFixtures.Define(
      world,
      "shaftns",
      TurningFixtures.ShaftPart
    );
    Block we = TurningFixtures.Define(
      world,
      "shaftwe",
      TurningFixtures.ShaftPart,
      rotateY: 90
    );

    TurningFixtures.Stand(world, ns, Here);
    TurningFixtures.Stand(world, we, Here.AddCopy(1, 0, 0));
    TurningFixtures.Stand(world, ns, Here.AddCopy(2, 0, 0));

    draws.Frame();
    Assert.Equal(1, MotionRenderer.For(world.ClientApi).GroupCount);
    Assert.Equal(3, draws.Instances.Count);
  }

  // Fails when parts of one block that turn different elements share a group.
  [Fact]
  public void Parts_naming_other_elements_draw_apart() {
    using var world = DrawingWorld();
    Block a = TurningFixtures.Define(
      world,
      "shafta",
      TurningFixtures.ShaftPart
    );
    Block b = TurningFixtures.Define(
      world,
      "shaftb",
      "{ \"parts\": [ { \"elements\": [\"Bearing\"] } ] }"
    );

    TurningFixtures.Stand(world, a, Here);
    TurningFixtures.Stand(world, b, Here.AddCopy(1, 0, 0));

    Assert.Equal(2, MotionRenderer.For(world.ClientApi).GroupCount);
  }

  // Fails when removing the block leaves its instances with the renderer.
  [Fact]
  public void A_removed_block_leaves_the_renderer() {
    using var world = DrawingWorld();
    Block block = TurningFixtures.Define(
      world,
      "shaft",
      TurningFixtures.ShaftPart
    );
    var twin = TurningFixtures.Stand(world, block, Here);
    Assert.Equal(1, MotionRenderer.For(world.ClientApi).GroupCount);

    twin.Twin.OnBlockRemoved();

    Assert.Equal(0, MotionRenderer.For(world.ClientApi).GroupCount);
    Assert.Empty(TurningFixtures.Behavior(twin).Instances);
  }

  // Fails when the buffer does not double from 64 until it holds the instances.
  [Fact]
  public void The_instance_buffer_starts_at_64_and_doubles() {
    Assert.Equal(64, InstancedMesh.CapacityFor(0, 64));
    Assert.Equal(64, InstancedMesh.CapacityFor(64, 64));
    Assert.Equal(128, InstancedMesh.CapacityFor(65, 64));
    Assert.Equal(256, InstancedMesh.CapacityFor(129, 64));
  }

  // Fails when a block with no parts declared does not turn its whole shape about z, or a declared part's fields are not read.
  [Fact]
  public void Parts_are_read_from_the_behaviors_properties() {
    using var world = DrawingWorld();
    Block bare = TurningFixtures.Define(world, "bare");
    Block full = TurningFixtures.Define(
      world,
      "full",
      "{ \"parts\": [ { \"elements\": [\"Shaft\"], \"slot\": 1, \"ratio\": 0.5, \"sign\": -1, \"axis\": \"x\", \"pivot\": [1, 2, 3] } ] }"
    );

    var whole = TurningFixtures.Behavior(
      TurningFixtures.Stand(world, bare, Here)
    );
    var named = TurningFixtures.Behavior(
      TurningFixtures.Stand(world, full, Here.AddCopy(1, 0, 0))
    );

    TurningPart all = Assert.Single(whole.Parts);
    Assert.Equal(["*"], all.Elements);
    Assert.Equal(EnumAxis.Z, all.Axis);
    Assert.Null(all.Pivot);
    TurningPart part = Assert.Single(named.Parts);
    Assert.Equal(["Shaft"], part.Elements);
    Assert.Equal((byte)1, part.Slot);
    Assert.Equal(0.5f, part.Ratio);
    Assert.Equal(-1, part.Sign);
    Assert.Equal(EnumAxis.X, part.Axis);
    Assert.Equal(new Vec3f(1f, 2f, 3f), part.Pivot);
  }

  // Fails when UseParts keeps the declared instances.
  [Fact]
  public void UseParts_replaces_the_parts_and_their_instances() {
    using var world = DrawingWorld();
    Block block = TurningFixtures.Define(
      world,
      "shaft",
      TurningFixtures.ShaftPart
    );
    var twin = TurningFixtures.Stand(world, block, Here);

    TurningFixtures
      .Behavior(twin)
      .UseParts([
        new TurningPart(["Bearing"]),
        new TurningPart(["Shaft"], Ratio: 2f),
      ]);

    Assert.Equal(2, TurningFixtures.Behavior(twin).Instances.Count);
    Assert.Equal(2, MotionRenderer.For(world.ClientApi).GroupCount);
  }

  // Fails when a slot with no run reads a turn, or the server reads one.
  [Fact]
  public void A_slot_with_no_run_reads_zero() {
    using var world = DrawingWorld();
    Block block = TurningFixtures.Define(
      world,
      "shaft",
      TurningFixtures.ShaftPart
    );
    var twin = TurningFixtures.Stand(world, block, Here);
    TurningFixtures.NameRun(twin, Anchor);
    TurningFixtures
      .Angles(world)
      .Receive(TurningFixtures.Packet(Anchor, 1.0, 0f), 0);

    Assert.Equal(1.0f, TurningFixtures.Behavior(twin).AngleRad(0), 4);
    Assert.Equal(0f, TurningFixtures.Behavior(twin).AngleRad(3));
    Assert.Equal(
      0f,
      twin.Server.GetBehavior<BEBehaviorTurningParts>()!.AngleRad(0)
    );
  }

  // Fails when the angle is not folded into [0, 2 pi).
  [Fact]
  public void AngleRad_folds_to_one_turn() {
    using var world = DrawingWorld();
    Block block = TurningFixtures.Define(
      world,
      "shaft",
      TurningFixtures.ShaftPart
    );
    var twin = TurningFixtures.Stand(world, block, Here);
    TurningFixtures.NameRun(twin, Anchor);
    TurningFixtures
      .Angles(world)
      .Receive(
        TurningFixtures.Packet(Anchor, -1.0 - 4 * System.Math.PI, 0f),
        0
      );

    Assert.Equal(
      2 * System.Math.PI - 1.0,
      TurningFixtures.Behavior(twin).AngleRad(0),
      4
    );
  }

  // Fails when the unwrapped angle is folded, loses its sign, or reads a server cell or an empty slot as a turn.
  [Fact]
  public void NodeAngleRad_is_signed_and_unwrapped() {
    using var world = DrawingWorld();
    Block block = TurningFixtures.Define(
      world,
      "shaft",
      TurningFixtures.ShaftPart
    );
    var twin = TurningFixtures.Stand(world, block, Here);
    TurningFixtures.NameRun(twin, Anchor, 2f);
    TurningFixtures
      .Angles(world)
      .Receive(
        TurningFixtures.Packet(Anchor, -1.0 - 4 * System.Math.PI, 0f),
        0
      );

    Assert.Equal(
      2 * (-1.0 - 4 * System.Math.PI),
      TurningFixtures.Behavior(twin).NodeAngleRad(0),
      4
    );
    Assert.Equal(0d, TurningFixtures.Behavior(twin).NodeAngleRad(3));
    Assert.Equal(
      0d,
      twin.Server.GetBehavior<BEBehaviorTurningParts>()!.NodeAngleRad(0)
    );
  }

  // Fails when a run named by the server is not written to the tree, or is read back with the wrong anchor.
  [Fact]
  public void A_run_survives_the_tree() {
    using var world = DrawingWorld();
    Block block = TurningFixtures.Define(
      world,
      "shaft",
      TurningFixtures.ShaftPart
    );
    var twin = TurningFixtures.Stand(world, block, Here);

    TurningFixtures.NameRun(twin, new BlockPos(4, 5, 6), 2f, anchorSlot: 3);
    TurningFixtures
      .Angles(world)
      .Receive(TurningFixtures.Packet(new BlockPos(4, 5, 6), 1.0, 0f, 3), 0);

    Assert.Equal(2.0f, TurningFixtures.Behavior(twin).AngleRad(0), 4);
  }

  private static DrawnCell Draw(TestWorld world, Block block) {
    world.Accessor.SetBlock(block.Id, Here);
    world.ClientTesselates = true;
    return DrawnCell.Of(world, Here);
  }

  // Fails when OnTesselation tesselates the whole shape, turning elements included.
  [Fact]
  public void Still_elements_go_to_the_chunk_mesh_and_turning_ones_to_the_renderer() {
    using var world = DrawingWorld();
    Block block = TurningFixtures.Define(
      world,
      "shaft",
      TurningFixtures.ShaftPart
    );

    DrawnCell cell = Draw(world, block);

    Assert.True(cell.SkipsBlockMesh);
    Assert.Equal(4, cell.Vertices);
    var drawn = world
      .GetBlockEntity(Here)!
      .GetBehavior<BEBehaviorTurningParts>()!;
    Assert.Equal(["Shaft"], Assert.Single(drawn.Parts).Elements);
  }

  // Fails when a block that turns nothing loses its own mesh.
  [Fact]
  public void A_block_with_no_parts_keeps_its_own_mesh() {
    using var world = DrawingWorld();
    Block block = TurningFixtures.Define(world, "clip", "{ \"parts\": [] }");

    DrawnCell cell = Draw(world, block);

    Assert.False(cell.SkipsBlockMesh);
    Assert.Equal(12, cell.Vertices);
    Assert.Equal(0, MotionRenderer.For(world.ClientApi).GroupCount);
  }

  // Fails when a cell whose whole shape turns still adds a mesh to the chunk.
  [Fact]
  public void A_block_whose_whole_shape_turns_adds_nothing_to_the_chunk() {
    using var world = DrawingWorld();
    Block block = TurningFixtures.Define(world, "whole");

    DrawnCell cell = Draw(world, block);

    Assert.True(cell.SkipsBlockMesh);
    Assert.Equal(0, cell.Vertices);
  }

  // Fails when a part naming no element is removed from the chunk mesh, or is not logged once.
  [Fact]
  public void A_part_naming_no_element_stays_in_the_chunk_and_is_logged_once() {
    using var world = DrawingWorld();
    Block block = TurningFixtures.Define(
      world,
      "lost",
      "{ \"parts\": [ { \"elements\": [\"Nothing\"] } ] }"
    );
    DrawnCell cell = Draw(world, block);

    world.StepClientFrames(1f / 30f, 3);

    Assert.Equal(12, cell.Vertices);
    world.Log.Expect(EnumLogType.Error, "matches no element");
  }

  private static MeshData QuadOnPage(int atlasTextureId) {
    var quad = new MeshData(4, 6, false, true, false, true);
    quad.SetXyz([0, 0, 0, 1, 0, 0, 1, 1, 0, 0, 1, 0]);
    quad.SetUv([0, 0, 1, 0, 1, 1, 0, 1]);
    quad.SetVerticesCount(4);
    quad.SetIndices([0, 1, 2, 0, 2, 3]);
    quad.SetIndicesCount(6);
    quad.SetTexPos(
      new TextureAtlasPosition {
        x1 = 0,
        y1 = 0,
        x2 = 1,
        y2 = 1,
        atlasTextureId = atlasTextureId,
      }
    );
    quad.TextureIndicesCount = 1;
    return quad;
  }

  // Fails when a mesh binds one atlas page for all its faces, or draws a page's piece with fewer than all instances.
  [Fact]
  public void A_group_draws_once_per_atlas_page_with_that_page_bound() {
    using var world = TurningFixtures.NewWorld();
    Block block = TurningFixtures.Define(
      world,
      "shaft",
      TurningFixtures.ShaftPart
    );
    var draws = new Draws(world);
    var mesh = new MeshData(8, 12, false, true, false, true);
    mesh.AddMeshData(QuadOnPage(1));
    mesh.AddMeshData(QuadOnPage(2));
    world
      .ClientApi.Tesselator.When(x =>
        x.TesselateShape(
          Arg.Any<CollectibleObject>(),
          Arg.Any<Shape>(),
          out Arg.Any<MeshData>(),
          Arg.Any<Vec3f>(),
          Arg.Any<int?>(),
          Arg.Any<string[]>()
        )
      )
      .Do(ci => ci[2] = mesh);
    TurningFixtures.Stand(world, block, Here);
    TurningFixtures.Stand(world, block, Here.AddCopy(1, 0, 0));

    draws.Frame();

    Assert.Equal(["bind 1", "draw x2", "bind 2", "draw x2"], draws.Calls);
  }
}
