using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.Shear;
using Newtonsoft.Json;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shear on the motion layer: the poses it draws against the game's animator, and what it
/// redraws.</summary>
public class ShearMotionTests {
  private static readonly string[] Keyed =
  [
    "CutterMass",
    "Eccentric",
    "Clutch",
    "ClutchFork",
  ];

  // A completed shear and its client twin, the twin's body taken by the chunk.
  private static (
    TestWorld World,
    BlockEntityShear Server,
    ClientTwin Twin
  ) Twin(string orientation = "n", string hand = "shear") {
    TestWorld world = PortLips.World(BlockShear.Definitions("iiex"));
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    world.ClientTesselates = true;
    world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    var pos = new BlockPos(64, 64, 64);
    world.Accessor.SetBlock(
      PortLips.Block(world, $"iiex:forming-{hand}-{orientation}").Id,
      pos
    );
    var shear = (BlockEntityShear)world.GetBlockEntity(pos)!;
    RccFake.Complete(shear);
    ClientTwin twin = ClientTwin.Stand(world, shear)[0];
    RccFake.Complete(twin.Twin);
    twin.DrawMotion();
    return (world, shear, twin);
  }

  private static void Turn(TestWorld world, BlockEntityShear shear, float angle) {
    MpRunAngles angles = MpRunAngles.For(world.ClientApi);
    angles.Receive(
      new MpRunAnglePacket {
        X = [shear.Pos.X],
        Y = [shear.Pos.Y],
        Z = [shear.Pos.Z],
        Slot = [0],
        Angle = [angle],
        Speed = [0f],
      },
      0
    );
    angles.Advance(1f / 60f, 0);
  }

  private static void Frame(BlockEntityShear shear) =>
    ((IRenderer)shear).OnRenderFrame(1f / 60f, EnumRenderStage.Before);

  // Fails when the drawn clip stands at another frame than the caught eccentric's phase, on the way up, down or back, or
  // is not the shape's cycle (mutant: ShearCrank.Frames 59).
  [Theory]
  [InlineData("n")]
  [InlineData("w")]
  [InlineData("s")]
  [InlineData("e")]
  public void The_drawn_poses_are_the_animators(string orientation) {
    var (world, _, twin) = Twin(orientation);
    using var scope = world;
    var shear = (BlockEntityShear)twin.Twin;
    BEBehaviorMotion motion = shear.GetBehavior<BEBehaviorMotion>()!;
    shear
      .GetBehavior<BEBehaviorTurningParts>()!
      .SetRun(0, NodeKey.Centre(shear.Pos), 1f);
    int sign = MPAnim.FaceSign(((BlockShear)shear.Block).ShaftPositiveEnd);
    Shape shape = JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "shear.json"
        )
      )
    )!;
    var elements = shape.CollectAndResolveReferences(null, "shear");
    shape.ResolveAndFindJoints(null, "shear", elements);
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
        EaseInSpeed = 0,
        EaseOutSpeed = 0,
      }.Init(),
    };

    for (int i = 0; i < 200; i++) {
      // From short of the tooth to past the lever's rest, then back.
      float angle =
        i < 150 ? i * 0.2f - 2f : 149 * 0.2f - 2f - (i - 149) * 0.31f;
      Turn(world, shear, sign * angle);
      // The run angle the client draws eases toward the one received.
      double node = shear
        .GetBehavior<BEBehaviorTurningParts>()!
        .NodeAngleRad(0);
      float turned = (float)(sign * node);
      ReflectionHelpers.SetField(shear, "_tooth", 0);
      ReflectionHelpers.SetField(
        shear,
        "_remaining",
        BlockEntityShear.StrokeAngleRad - turned
      );
      Frame(shear);

      animator.OnFrame(playing, 0f);
      RunningAnimation cycle = animator.GetAnimationState("cycle");
      cycle.BlendedWeight = 1f;
      cycle.CurrentFrame = ShearCrank.Frame(
        ShearCrank.Phase(turned / BlockEntityShear.CrankRatio, true)
      );
      animator.OnFrame(playing, 0f);
      animator.OnFrame(playing, 0f);

      var posed = new Dictionary<string, ElementPose>();
      void Walk(IEnumerable<ElementPose>? level) {
        foreach (ElementPose pose in level ?? []) {
          posed[pose.ForElement.Name] = pose;
          Walk(pose.ChildElementPoses);
        }
      }
      Walk(animator.RootPoses);

      foreach (string name in Keyed) {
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
  }

  // Fails when a client draws the lever at another angle than the clutch's state asks, at any point of the turn (mutants:
  // the lever's offset left out; the clip without the lever's turn back).
  [Theory]
  [InlineData("shear")]
  [InlineData("shearmirror")]
  public void The_hand_lever_stands_pulled_while_the_clutch_is_in(string hand) {
    (TestWorld world, BlockEntityShear server, ClientTwin first) = Twin(
      hand: hand
    );
    using TestWorld _ = world;
    ClientTwin second = ClientTwin.Stand(world, server)[0];
    RccFake.Complete(second.Twin);
    ClientTwin[] clients = [first, second];

    // ClientTwin.Sync spends the server's one dirty mark on the first client asked.
    void Send(ClientTwin client) {
      var tree = new TreeAttribute();
      server.ToTreeAttributes(tree);
      client.Twin.FromTreeAttributes(tree, world.ClientApi.World);
    }

    void Leans(float degrees, string at) {
      Swing(world, BlockEntityShear.LeverReturnSeconds);
      foreach (ClientTwin client in clients) {
        client.DrawMotion();
        Vector3 up = Vector3.TransformNormal(
          Vector3.UnitY,
          client.Twin.GetBehavior<BEBehaviorMotion>()!.PoseOf("HandLever")
        );
        Assert.True(
          Math.Abs(float.RadiansToDegrees(MathF.Atan2(up.Z, up.Y)) - degrees)
            < 0.05f,
          $"{at}: the lever's grip points {up}"
        );
      }
    }

    Leans(0f, "clutch out");
    // From short of the tooth to the last frame of the turn, the wheel standing where the radians counted put it.
    foreach (float turned in new[] { -1f, 0f, 0.05f, 0.5f, 3.2f, 6.2f, 6.27f }) {
      ReflectionHelpers.SetField(server, "_tooth", 0);
      ReflectionHelpers.SetField(
        server,
        "_remaining",
        BlockEntityShear.StrokeAngleRad - turned * BlockEntityShear.CrankRatio
      );
      foreach (ClientTwin client in clients) {
        Send(client);
        var shear = (BlockEntityShear)client.Twin;
        Assert.Equal(1f, shear.LeverPose);
        int sign = (int)
          typeof(BlockEntityShear)
            .GetProperty(
              "DrawSign",
              BindingFlags.Instance | BindingFlags.NonPublic
            )!
            .GetValue(shear)!;
        shear.DrawTrain(
          world.ClientApi.World,
          sign * turned * BlockEntityShear.CrankRatio,
          sign
        );
        Assert.Equal(
          ShearCrank.Frame(ShearCrank.Phase(turned, true)),
          shear.DrawnMotion().Clips.Single().Frame,
          tolerance: 0.01f
        );
      }
      Leans(-17f, $"turned {turned}");
    }

    ReflectionHelpers.SetField(server, "_tooth", -1);
    ReflectionHelpers.SetField(server, "_remaining", 0f);
    foreach (ClientTwin client in clients)
      Send(client);
    Leans(0f, "clutch out again");
  }

  private static void Swing(TestWorld world, float seconds, int frames = 1) {
    for (int i = 0; i < frames; i++)
      MotionRenderer
        .For(world.ClientApi)
        .OnRenderFrame(seconds / frames, EnumRenderStage.Before);
  }

  private static float LeanOf(BlockEntityShear shear) =>
    shear.DrawnMotion().Offsets[^1].Degrees.X;

  // Sends the clutch in, short of its tooth, or out to a client.
  private static void SendClutch(
    TestWorld world,
    BlockEntityShear server,
    BlockEntityShear client,
    bool pulled
  ) {
    ReflectionHelpers.SetField(server, "_tooth", pulled ? 0 : -1);
    ReflectionHelpers.SetField(
      server,
      "_remaining",
      pulled ? BlockEntityShear.StrokeAngleRad + 1f : 0f
    );
    var tree = new TreeAttribute();
    server.ToTreeAttributes(tree);
    client.FromTreeAttributes(tree, world.ClientApi.World);
  }

  // Fails when the drawn lever snaps, swings evenly or by the frame rate (mutants: SwingLever(0f) at a sync; LeverDrawn
  // unsmoothed; the pull's seconds for the return).
  [Theory]
  [InlineData(1)]
  [InlineData(7)]
  public void The_hand_lever_swings_in_and_back(int frames) {
    var (world, server, twin) = Twin();
    using var scope = world;
    var shear = (BlockEntityShear)twin.Twin;

    void Swings(bool pulled, float seconds) {
      SendClutch(world, server, shear, pulled);
      foreach (
        (float way, float drawn) in new[]
        {
          (0f, 0f),
          (0.25f, 0.15625f),
          (0.5f, 0.5f),
          (0.75f, 0.84375f),
          (1f, 1f),
          (2f, 1f),
        }
      ) {
        if (way > 0f)
          Swing(world, seconds * (way > 1f ? 1f : 0.25f), frames);
        SendClutch(world, server, shear, pulled);
        Assert.Equal(
          -17f * (pulled ? drawn : 1f - drawn),
          LeanOf(shear),
          0.01f
        );
      }
    }

    Swings(true, 0.25f);
    Swings(false, 0.4f);
  }

  // Fails when a lever caught mid way jumps to an end before it goes back (mutant: SwingLever plays from the far end).
  [Fact]
  public void A_lever_caught_mid_way_goes_back_from_there() {
    var (world, server, twin) = Twin();
    using var scope = world;
    var shear = (BlockEntityShear)twin.Twin;
    SendClutch(world, server, shear, true);
    Swing(world, 0.125f);

    SendClutch(world, server, shear, false);

    Assert.Equal(-8.5f, LeanOf(shear), 0.01f);
    Swing(world, 0.2f);
    Assert.Equal(0f, LeanOf(shear), 0.01f);
  }

  // Fails when a client that loads the shear in mid stroke swings its lever, or then sees it snap back (mutants:
  // Initialize swings in 0.25 s; Initialize without its SwingLever).
  [Fact]
  public void A_shear_loaded_in_mid_stroke_shows_its_lever_pulled() {
    var (world, server, _) = Twin();
    using var scope = world;
    ReflectionHelpers.SetField(server, "_tooth", 0);
    ReflectionHelpers.SetField(server, "_remaining", 5f);

    var shear = (BlockEntityShear)ClientTwin.Stand(world, server)[0].Twin;

    Assert.Equal(-17f, LeanOf(shear), 0.01f);
    Swing(world, 0.05f);
    Assert.Equal(-17f, LeanOf(shear), 0.01f);
    SendClutch(world, server, shear, false);
    Swing(world, 0.2f);
    Assert.Equal(-8.5f, LeanOf(shear), 0.01f);
  }

  // Fails when a frame of a still line moves the drawn clip on its own.
  [Fact]
  public void A_completed_shear_on_a_still_line_shows_its_clip_at_rest() {
    var (world, _, twin) = Twin();
    using var scope = world;
    var shear = (BlockEntityShear)twin.Twin;

    Frame(shear);
    MotionClip first = shear.DrawnMotion().Clips.Single();
    for (int round = 0; round < 8; round++) {
      float dt = round % 2 == 0 ? 0.016f : 0.25f;
      ((IRenderer)shear).OnRenderFrame(dt, EnumRenderStage.Before);
      Assert.Equal(first, shear.DrawnMotion().Clips.Single());
    }
    Assert.Equal(new MotionClip("cycle", 0f), first);
  }

  // Fails when a shear at rest is posed again, or its drawn state is made anew each frame.
  [Fact]
  public void A_shear_at_rest_computes_no_pose_and_makes_no_state() {
    var (world, _, twin) = Twin();
    using var scope = world;
    var shear = (BlockEntityShear)twin.Twin;
    BEBehaviorMotion motion = shear.GetBehavior<BEBehaviorMotion>()!;
    MotionRenderer renderer = MotionRenderer.For(world.ClientApi);
    void Step() {
      Frame(shear);
      renderer.OnRenderFrame(1f / 60f, EnumRenderStage.Before);
      foreach (MotionPart part in motion.Parts)
        part.Moved();
    }
    Step();
    MotionState drawn = shear.DrawnMotion();
    long poses = PoseCounter.Count;

    for (int i = 0; i < 10; i++)
      Step();

    Assert.NotEmpty(motion.Parts);
    Assert.Equal(0, PoseCounter.Count - poses);
    Assert.Same(drawn, shear.DrawnMotion());
  }

  // Fails when a frame of a turning shear, or reading what it draws, allocates.
  [Fact]
  public void A_turning_shear_allocates_nothing_in_its_frame() {
    var (world, _, twin) = Twin();
    using var scope = world;
    var shear = (BlockEntityShear)twin.Twin;
    var turning = shear.GetBehavior<BEBehaviorTurningParts>()!;
    turning.SetRun(0, NodeKey.Centre(shear.Pos), 1f);
    MpRunAngles
      .For(world.ClientApi)
      .Receive(
        new MpRunAnglePacket {
          X = [shear.Pos.X],
          Y = [shear.Pos.Y],
          Z = [shear.Pos.Z],
          Slot = [0],
          Angle = [0f],
          Speed = [2f],
        },
        0
      );
    var sound = new Quiet<ILoadedSound>().Answer("IsPlaying", true);
    shear.Api = new Quiet<ICoreClientAPI>()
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
    turning.Api = shear.Api;
    long Allocated() {
      for (int i = 0; i < 4; i++) {
        Frame(shear);
        shear.DrawnMotion();
      }
      long before = GC.GetAllocatedBytesForCurrentThread();
      for (int i = 0; i < 60; i++) {
        Frame(shear);
        shear.DrawnMotion();
      }
      return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    Assert.NotEqual(0f, turning.SpeedRadS(0));
    Assert.Equal(0, Allocated());
  }

  // Fails when fitted blades wait for a new chunk of the world, or a sync, before they are drawn.
  [Fact]
  public void Fitting_blades_draws_them_and_taking_them_hides_them() {
    var (world, server, twin) = Twin();
    using var scope = world;
    BEBehaviorMotion motion = twin.Twin.GetBehavior<BEBehaviorMotion>()!;
    string[] lips = ["CouplingNLipN", "CouplingSLipS"];
    string[] bare = ["CutterTop", "CutterBottom", .. lips];
    Assert.Equal(bare, motion.Shown!.Hidden);

    Assert.True(server.TryFitBlades(ShearStationTests.Blades(world, 1), out _));
    Assert.True(twin.Sync());
    twin.DrawMotion();
    Assert.Equal(lips, motion.Shown!.Hidden);

    Assert.True(server.TryFitBlades(null, out _));
    Assert.True(twin.Sync());
    twin.DrawMotion();
    Assert.Equal(bare, motion.Shown!.Hidden);
  }

  // Fails when the drawn elements keep the lip half the port hides.
  [Fact]
  public void The_drawn_shear_hides_the_lip_half_its_ports_do_not_show() {
    var (world, _, twin) = Twin();
    using var scope = world;

    var shown = twin.Twin.GetBehavior<BEBehaviorMotion>()!.Shown!;
    string[] drawn =
    [
      .. shown.Elements!.Where(e => !shown.Hidden.Contains(e.Split('/')[^2])),
    ];

    Assert.Contains("ShaftGroup/Shaft/CouplingNLipS/*", drawn);
    Assert.DoesNotContain("ShaftGroup/Shaft/CouplingNLipN/*", drawn);
    Assert.Contains("ShaftGroup/Shaft/CouplingSLipN/*", drawn);
    Assert.DoesNotContain("ShaftGroup/Shaft/CouplingSLipS/*", drawn);
  }

  // Fails when an exchange for the same block drops the drawn parts or moves the clip.
  [Fact]
  public void A_same_block_exchange_keeps_the_drawn_parts_and_pose() {
    var (world, _, twin) = Twin();
    using var scope = world;
    var shear = (BlockEntityShear)twin.Twin;
    BEBehaviorMotion motion = shear.GetBehavior<BEBehaviorMotion>()!;
    shear.DrawTrain(world.World, 2.5 * BlockEntityShear.CrankRatio, 1f);
    MotionClip clip = shear.DrawnMotion().Clips.Single();
    MotionOffset[] turns = [.. shear.DrawnMotion().Offsets];
    Assert.All(turns[..^1], t => Assert.True(t.Degrees.Z > 1f, $"{t}"));
    MotionPart[] parts = [.. motion.Parts];

    shear.OnExchanged(shear.Block);
    twin.DrawMotion();

    Assert.Equal(parts, motion.Parts);
    Assert.Equal(clip, shear.DrawnMotion().Clips.Single());
    Assert.Equal(turns, shear.DrawnMotion().Offsets);
  }

  // Fails when an exchange for another facing keeps the body of the old one.
  [Fact]
  public void An_exchange_to_another_facing_redraws() {
    var (world, _, twin) = Twin();
    using var scope = world;
    var shear = (BlockEntityShear)twin.Twin;
    BEBehaviorMotion motion = shear.GetBehavior<BEBehaviorMotion>()!;
    MotionPart[] parts = [.. motion.Parts];

    shear.OnExchanged(PortLips.Block(world, "iiex:forming-shear-w"));
    twin.DrawMotion();

    Assert.NotEmpty(motion.Parts);
    Assert.Empty(motion.Parts.Intersect(parts));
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

  // A twin shear holding the stack at a temperature, synced and drawn.
  private static (
    TestWorld World,
    BlockEntityShear Server,
    ClientTwin Twin
  ) Held(float tempC, string orientation = "n", string hand = "shear") {
    var (world, shear, twin) = Twin(orientation, hand);
    MeshData raw = Raw();
    // In place of the drawing tesselator, which has no mesh for a bare item.
    var tesselator = Substitute.For<ITesselatorAPI>();
    world.ClientApi.Tesselator.Returns(tesselator);
    tesselator
      .When(t => t.TesselateItem(Arg.Any<Item>(), out Arg.Any<MeshData>()))
      .Do(call => call[1] = raw.Clone());
    shear.Inventory[BlockEntityShear.PieceSlot].Itemstack = new ItemStack(
      world.RegisterItem("game:ingot-iron")
    );
    // A cut under way: at rest the piece's own heat is drawn.
    ReflectionHelpers.SetField(shear, "_remaining", 1f);
    ReflectionHelpers.SetField(shear, "_tempC", tempC);
    shear.MarkDirty(true);
    Assert.True(twin.Sync());
    twin.DrawMotion();
    return (world, shear, twin);
  }

  private static MotionPart[] Pieces(ClientTwin twin) =>
    [.. twin.DrawMotion().Parts.Where(part => part.WorkItem)];

  // Fails when the piece is not laid across the fixed blade at the nest's seat with the block's turn, or its pose
  // allocates; and when the mirrored hand lays it at the drawn hand's nest (mutant: SeatOf answering Seat for both).
  [Theory]
  [InlineData("n", "shear", -24f)]
  [InlineData("w", "shear", -24f)]
  [InlineData("s", "shear", -24f)]
  [InlineData("e", "shear", -24f)]
  [InlineData("n", "shearmirror", 40f)]
  [InlineData("w", "shearmirror", 40f)]
  [InlineData("s", "shearmirror", 40f)]
  [InlineData("e", "shearmirror", 40f)]
  public void The_piece_lies_at_the_nest_s_seat(
    string orientation,
    string hand,
    float x
  ) {
    var (world, _, twin) = Held(900f, orientation, hand);
    using var scope = world;
    MotionPart part = Assert.Single(Pieces(twin));
    ShearPiecePlacement at = ShearPieceLayout.Seat with { X = x };
    float[] chain = new Matrixf()
      .Translate(0.5f, 0f, 0.5f)
      .RotateY(twin.Twin.Block.Shape.rotateY * GameMath.DEG2RAD)
      .Translate(-0.5f, 0f, -0.5f)
      .Translate(at.X / 16f, at.Y / 16f, at.Z / 16f)
      .Translate(-0.5f, 0f, -0.5f)
      .Values;
    MeshData mesh = part.Mesh;
    Matrix4x4 ours = part.InCell();
    for (int v = 0; v < mesh.VerticesCount; v++) {
      var from = new Vector3(
        mesh.xyz[v * 3],
        mesh.xyz[v * 3 + 1],
        mesh.xyz[v * 3 + 2]
      );
      float[] expected = Mat4f.MulWithVec4(chain, [from.X, from.Y, from.Z, 1f]);
      var want = new Vector3(expected[0], expected[1], expected[2]);
      Assert.True(
        Vector3.Distance(want, Vector3.Transform(from, ours)) < 0.01f / 16f,
        $"{want} drawn at {Vector3.Transform(from, ours)}"
      );
    }

    long before = GC.GetAllocatedBytesForCurrentThread();
    for (int i = 0; i < 100; i++) {
      part.InCell();
      part.AskGlow();
    }
    Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
  }

  // Fails when a sync that changes nothing uploads the piece again, or one that changes or takes the piece keeps the
  // last drawing.
  [Fact]
  public void The_piece_is_drawn_anew_only_when_it_changes() {
    var (world, shear, twin) = Held(900f);
    using var scope = world;
    MotionPart drawn = Assert.Single(Pieces(twin));

    shear.MarkDirty(true);
    Assert.True(twin.Sync());
    Assert.Same(drawn, Assert.Single(Pieces(twin)));

    shear.Inventory[BlockEntityShear.PieceSlot].Itemstack = new ItemStack(
      world.RegisterItem("game:ingot-copper")
    );
    shear.MarkDirty(true);
    Assert.True(twin.Sync());
    Assert.NotSame(drawn, Assert.Single(Pieces(twin)));

    // A block has no drawing in the nest.
    Block rock = TestBlocks.Configure(new Block(), "game:rock-granite", 9001);
    world.Register(rock);
    shear.Inventory[BlockEntityShear.PieceSlot].Itemstack = new ItemStack(rock);
    shear.MarkDirty(true);
    Assert.True(twin.Sync());
    Assert.Empty(Pieces(twin));

    shear.Inventory[BlockEntityShear.PieceSlot].Itemstack = new ItemStack(
      world.RegisterItem("game:ingot-tin")
    );
    shear.MarkDirty(true);
    Assert.True(twin.Sync());
    Assert.Single(Pieces(twin));

    shear.Inventory[BlockEntityShear.PieceSlot].Itemstack = null;
    shear.MarkDirty(true);
    Assert.True(twin.Sync());
    Assert.Empty(Pieces(twin));
  }

  // Fails when the client's own change to the nest waits for a sync to be drawn.
  [Fact]
  public void The_client_s_own_change_is_drawn_at_once() {
    var (world, _, twin) = Held(900f);
    using var scope = world;
    var shear = (BlockEntityShear)twin.Twin;
    Assert.Single(Pieces(twin));

    shear.Inventory[BlockEntityShear.PieceSlot].Itemstack = null;
    shear.MarkDirty(true);
    Assert.Empty(Pieces(twin));
  }

  // Fails when a crop off a stock piece keeps the last drawing, or the piece is not laid for the cuts it still
  // yields.
  [Fact]
  public void A_crop_lays_the_piece_anew() {
    var (world, shear, twin) = Held(900f);
    using var scope = world;
    ReflectionHelpers.SetProperty(
      twin.Twin,
      "Jobs",
      ShearStationTests.Registry(count: 4)
    );
    world.RegisterItem("iiex:stock-pile2");
    shear.Inventory[BlockEntityShear.PieceSlot].Itemstack =
      ShearStationTests.Stock(world);
    shear.MarkDirty(true);
    Assert.True(twin.Sync());
    MotionPart whole = Assert.Single(Pieces(twin));
    Assert.Equal(Laid(4), Corners(whole));

    shear.Inventory[BlockEntityShear.PieceSlot].Itemstack =
      ShearStationTests.Stock(world, cropped: 1);
    shear.MarkDirty(true);
    Assert.True(twin.Sync());
    MotionPart cut = Assert.Single(Pieces(twin));
    Assert.NotSame(whole, cut);
    Assert.Equal(Laid(3), Corners(cut));
  }

  private static float[] Corners(MotionPart part) =>
    part.Mesh.xyz[..(part.Mesh.VerticesCount * 3)];

  private static float[] Laid(int cutsLeft) {
    MeshData laid = ShearPieceMesh.Lay(Raw(), cutsLeft);
    return laid.xyz[..(laid.VerticesCount * 3)];
  }

  private static MeshData Raw() {
    var raw = new MeshData(4, 4);
    raw.AddVertex(0.25f, 0f, 0.4f, 0, 0);
    raw.AddVertex(0.75f, 2 / 16f, 0.6f, 0, 0);
    return raw;
  }

  // Fails when the drawn piece takes the held colour of a surface, or no heat at all.
  [Theory]
  [MemberData(
    nameof(HeatShaderDrawTests.Heats),
    MemberType = typeof(HeatShaderDrawTests)
  )]
  public void The_piece_in_the_shear_goes_white(float tempC, int glow) {
    var (world, _, twin) = Held(tempC);
    using var scope = world;
    HeatShaderDrawTests.AssertWorkDrawn(
      Assert.Single(Pieces(twin)),
      tempC,
      glow
    );
  }
}
