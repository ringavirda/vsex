using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using IronIndustryExpanded.Items;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The fastener benches on the motion layer: the poses they draw against the game's animator, and what
/// they redraw and light.</summary>
public class FastenerBenchMotionTests {
  private const string NailPlate = "iiex:nailplate";

  // A completed bench and its client twin, the twin's body taken by the chunk.
  private static (
    TestWorld World,
    BlockEntityFastenerBench Server,
    ClientTwin Twin
  ) Twin(string type = BlockFastenerBench.NailCutter, string orientation = "s") {
    TestWorld world = PortLips.World(BlockFastenerBench.Definitions("iiex"));
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    world.RegisterItem(NailPlate);
    world.RegisterItem("game:metalnailsandstrips-iron");
    world.ClientTesselates = true;
    world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    var pos = new BlockPos(64, 64, 64);
    world.Accessor.SetBlock(
      PortLips.Block(world, $"iiex:forming-{type}-{orientation}").Id,
      pos
    );
    var bench = BenchJobs.Bind(
      world,
      (BlockEntityFastenerBench)world.GetBlockEntity(pos)!
    );
    bench.Feeding = true;
    RccFake.Complete(bench);
    ClientTwin twin = ClientTwin.Stand(world, bench)[0];
    RccFake.Complete(twin.Twin);
    BenchJobs.Bind(world, (BlockEntityFastenerBench)twin.Twin);
    twin.DrawMotion();
    return (world, bench, twin);
  }

  private static ItemStack NailCutters(TestWorld world) {
    JObject json = (JObject)
      BenchDieItemDefinitions
        .Definitions("iiex")
        .Single(d =>
          d.ToJson()["code"]!.ToString()
          == BenchDieItemDefinitions.NailCuttersCode
        )
        .ToJson();
    Item item = world.RegisterItem("iiex:nailcutters");
    item.Attributes = new JsonObject(json["attributes"]!);
    return new ItemStack(item);
  }

  // Fits the nail cutters and puts a plate at tempC in the press, then draws the twin.
  private static void Press(
    TestWorld world,
    BlockEntityFastenerBench server,
    ClientTwin twin,
    float tempC
  ) {
    MpRunSeed.TurnBench(world, server.Pos, MathF.Tau, 100_000f);
    Assert.True(server.TryFitDie(NailCutters(world), out _));
    var plate = new ItemStack(world.GetItem(new AssetLocation(NailPlate))!);
    plate.Collectible.SetTemperature(world.World, plate, tempC);
    Assert.True(server.TryPress(plate).Accepted);
    Assert.True(twin.Sync());
    twin.DrawMotion();
  }

  private static void Turn(TestWorld world, BlockPos pos, float angle) {
    MpRunAngles angles = MpRunAngles.For(world.ClientApi);
    angles.Receive(
      new MpRunAnglePacket {
        X = [pos.X],
        Y = [pos.Y],
        Z = [pos.Z],
        Slot = [0],
        Angle = [angle],
        Speed = [0f],
      },
      0
    );
    angles.Advance(1f / 60f, 0);
  }

  private static void Frame(BlockEntityFastenerBench bench) =>
    ((IRenderer)bench).OnRenderFrame(1f / 60f, EnumRenderStage.Before);

  // Fails when a drawn clip stands at another frame than the bench states, or is not the shape's.
  [Theory]
  [InlineData(BlockFastenerBench.NailCutter, "s")]
  [InlineData(BlockFastenerBench.BoltCutter, "e")]
  [InlineData(BlockFastenerBench.Riveter, "w")]
  [InlineData(BlockFastenerBench.Riveter, "n")]
  public void The_drawn_poses_are_the_animators(string type, string orientation) {
    var (world, _, twin) = Twin(type, orientation);
    using var scope = world;
    var bench = (BlockEntityFastenerBench)twin.Twin;
    BEBehaviorMotion motion = bench.GetBehavior<BEBehaviorMotion>()!;
    bench
      .GetBehavior<BEBehaviorTurningParts>()!
      .SetRun(0, NodeKey.Centre(bench.Pos), 1f);
    Shape shape = JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          type + ".json"
        )
      )
    )!;
    var elements = shape.CollectAndResolveReferences(null, type);
    shape.ResolveAndFindJoints(null, type, elements);
    string[] keyed =
    [
      .. shape
        .Animations.Where(a => a.Code is "cycle" or "drive")
        .SelectMany(a => a.KeyFrames)
        .SelectMany(k => k.Elements.Keys)
        .Distinct(),
    ];
    var animator = new ClientAnimator(
      () => 1,
      shape.Animations,
      shape.Elements,
      shape.JointsById
    );
    var playing = new[] { "drive", "cycle" }.ToDictionary(
      c => c,
      c =>
        new AnimationMetaData {
          Code = c,
          Animation = c,
          AnimationSpeed = 0,
          EaseInSpeed = 0,
          EaseOutSpeed = 0,
        }.Init()
    );
    float stroke = BlockEntityFastenerBench.StrokeRadOf(type);

    Assert.NotEmpty(keyed);
    for (int i = 0; i < 90; i++) {
      Turn(world, bench.Pos, i * 0.13f - 4f);
      ReflectionHelpers.SetField(
        bench,
        "_remaining",
        stroke * (1f - (i % 45) / 45f)
      );
      Frame(bench);

      animator.OnFrame(playing, 0f);
      foreach (
        (string code, float frame) in new[]
        {
          ("drive", bench.DriveFrame),
          ("cycle", bench.CycleFrame),
        }
      ) {
        RunningAnimation running = animator.GetAnimationState(code);
        running.BlendedWeight = 1f;
        running.CurrentFrame = frame;
      }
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

      foreach (string name in keyed) {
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

  // Fails when a bench at rest is posed again, or its drawn state is made anew each frame.
  [Fact]
  public void A_bench_at_rest_computes_no_pose_and_makes_no_state() {
    var (world, _, twin) = Twin();
    using var scope = world;
    var bench = (BlockEntityFastenerBench)twin.Twin;
    BEBehaviorMotion motion = bench.GetBehavior<BEBehaviorMotion>()!;
    MotionRenderer renderer = MotionRenderer.For(world.ClientApi);
    void Step() {
      Frame(bench);
      renderer.OnRenderFrame(1f / 60f, EnumRenderStage.Before);
      foreach (MotionPart part in motion.Parts)
        part.Moved();
    }
    Step();
    MotionState drawn = bench.DrawnMotion();
    long poses = PoseCounter.Count;

    for (int i = 0; i < 10; i++)
      Step();

    Assert.NotEmpty(motion.Parts);
    Assert.Equal(0, PoseCounter.Count - poses);
    Assert.Same(drawn, bench.DrawnMotion());
  }

  // Fails when a frame of a turning bench, or reading what it draws, allocates.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_turning_bench_allocates_nothing_in_its_frame(bool stroking) {
    var (world, server, twin) = Twin();
    using var scope = world;
    if (stroking)
      Press(world, server, twin, 900f);
    var bench = (BlockEntityFastenerBench)twin.Twin;
    var turning = bench.GetBehavior<BEBehaviorTurningParts>()!;
    turning.SetRun(0, NodeKey.Centre(bench.Pos), 1f);
    MpRunAngles
      .For(world.ClientApi)
      .Receive(
        new MpRunAnglePacket {
          X = [bench.Pos.X],
          Y = [bench.Pos.Y],
          Z = [bench.Pos.Z],
          Slot = [0],
          Angle = [0f],
          Speed = [2f],
        },
        0
      );
    var sound = new Quiet<ILoadedSound>().Answer("IsPlaying", true);
    var calendar = new Quiet<IGameCalendar>().Answer(
      "TotalHours",
      world.World.Calendar.TotalHours
    );
    bench.Api = new Quiet<ICoreClientAPI>()
      .Answer("Side", EnumAppSide.Client)
      .Answer("ObjectCache", world.ClientApi.ObjectCache)
      .Answer("Assets", world.ClientApi.Assets)
      .Answer(
        "World",
        new Quiet<IClientWorldAccessor>()
          .Answer("LoadSound", sound.Object)
          .Answer("Calendar", calendar.Object)
          .Object
      )
      .Object;
    turning.Api = bench.Api;
    BEBehaviorMotion motion = bench.GetBehavior<BEBehaviorMotion>()!;
    MotionPart[] parts = [.. motion.Parts];
    // The behaviour's own frame: the renderer's asks the substitute client whether it is paused, which allocates.
    Action<float> step = typeof(BEBehaviorMotion)
      .GetMethod("Step", BindingFlags.Instance | BindingFlags.NonPublic)!
      .CreateDelegate<Action<float>>(motion);
    MpRunAngles angles = MpRunAngles.For(world.ClientApi);
    // A frame of the bench, then what the motion renderer asks of the behaviour and its parts in one.
    void Drawn() {
      Frame(bench);
      step(1f / 60f);
      bench.DrawnMotion();
      foreach (MotionPart part in parts) {
        part.NextFrame();
        part.AskGlow();
        part.Moved();
      }
    }
    long Allocated(int frames) {
      long bytes = 0;
      for (int i = 0; i < frames; i++) {
        angles.Advance(1f / 60f, 0);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Drawn();
        bytes += GC.GetAllocatedBytesForCurrentThread() - before;
      }
      return bytes;
    }

    Assert.NotEqual(0f, turning.SpeedRadS(0));
    Assert.Equal(stroking, bench.IsStroking);
    Assert.Equal(stroking, bench.PieceHeat != 0);
    // PoseCounter patches on first use: read it first, so the warm-up runs the patched pose.
    _ = PoseCounter.Count;
    Allocated(4);
    long poses = PoseCounter.Count;
    Assert.Equal(0, Allocated(60));
    Assert.True(PoseCounter.Count > poses);
  }

  // Fails when the plate in the press is not among the drawn parts, does not glow while hot, or lights the rest.
  [Fact]
  public void A_hot_plate_glows_on_its_own_parts_only() {
    var (world, server, twin) = Twin();
    using var scope = world;
    var bench = (BlockEntityFastenerBench)twin.Twin;
    BEBehaviorMotion motion = bench.GetBehavior<BEBehaviorMotion>()!;

    Press(world, server, twin, 900f);

    int plate = motion.Shown!.Parts.Count(p =>
      p.Path.StartsWith("PieceInWork", StringComparison.Ordinal)
    );
    Assert.NotEqual(0, plate);
    Assert.Equal(plate, motion.Parts.Count(p => p.AskGlow() > 0));
    Assert.NotNull(bench.PieceGlow("PieceSquare/Square"));
    Assert.NotNull(bench.PieceGlow("PieceInWork"));
    Assert.Null(bench.PieceGlow("PieceInWorkRest"));
  }

  // Fails when a piece no clip moves is left in the chunk's still body, where it takes no glow.
  [Fact]
  public void A_hot_square_at_the_riveter_glows() {
    var (world, server, twin) = Twin(BlockFastenerBench.Riveter, "w");
    using var scope = world;
    BEBehaviorMotion motion = twin.Twin.GetBehavior<BEBehaviorMotion>()!;
    var die = new ItemStack(world.RegisterItem("iiex:die-rivet"));
    var square = new ItemStack(world.RegisterItem("iiex:smallsquare"));
    world.RegisterItem("iiex:rivet");
    BenchJobs.Add(
      BenchJobs.Of(world),
      "iiex:die-rivet",
      BenchDieItemDefinitions.RivetMachine,
      "iiex:smallsquare",
      "iiex:rivet",
      strokes: BenchDieItemDefinitions.RivetStrokes
    );
    square.Collectible.SetTemperature(world.World, square, 900f);
    MpRunSeed.TurnBench(world, server.Pos, MathF.Tau, 100_000f);

    Assert.True(server.TryFitDie(die, out _));
    Assert.True(server.TryPress(square).Accepted);
    Assert.True(twin.Sync());
    twin.DrawMotion();

    int drawn = motion.Shown!.Parts.Count(p =>
      p.Path.StartsWith("PieceSquare", StringComparison.Ordinal)
    );
    Assert.NotEqual(0, drawn);
    Assert.Equal(drawn, motion.Parts.Count(p => p.AskGlow() > 0));
  }

  // Fails when a cold plate is lit.
  [Fact]
  public void A_cold_plate_does_not_glow() {
    var (world, server, twin) = Twin();
    using var scope = world;
    BEBehaviorMotion motion = twin.Twin.GetBehavior<BEBehaviorMotion>()!;

    Press(world, server, twin, 20f);

    Assert.NotEmpty(motion.Parts);
    Assert.All(motion.Parts, p => Assert.Equal(0, p.AskGlow()));
  }

  // Fails when the drawn plate keeps the skin of the heat step it was first drawn at.
  [Fact]
  public void A_cooling_plate_is_drawn_again_at_its_new_heat_step() {
    var (world, server, twin) = Twin();
    using var scope = world;
    var bench = (BlockEntityFastenerBench)twin.Twin;
    BEBehaviorMotion motion = bench.GetBehavior<BEBehaviorMotion>()!;
    Press(world, server, twin, 1100f);
    int hot = bench.PieceHeat;
    MeshData[] before = [.. motion.Parts.Select(p => p.Mesh)];

    ItemStack plate = bench.PieceInWork!;
    plate.Collectible.SetTemperature(bench.Api.World, plate, 700f);
    Frame(bench);
    twin.DrawMotion();

    Assert.NotEqual(hot, bench.PieceHeat);
    Assert.NotEmpty(motion.Parts);
    Assert.Empty(motion.Parts.Select(p => p.Mesh).Intersect(before));
  }

  // Fails when the piece's texture is not the heated one of its band (mutant: PieceTextures hands the block's own),
  // or a fall of a few degrees under a band's edge drops the band (mutant: PieceHeat reads Band without the shown).
  [Fact]
  public void The_piece_takes_the_heated_texture_and_holds_a_falling_band() {
    var (world, server, twin) = Twin();
    using var scope = world;
    var bench = (BlockEntityFastenerBench)twin.Twin;
    // The game adds a shape's textures to its block on load; the harness block has none.
    bench.Block.Textures = new Dictionary<string, CompositeTexture> {
      ["piece"] = new CompositeTexture(
        new AssetLocation("game:block/metal/ingot/iron")
      ),
    };
    world.ClientApi.BlockTextureAtlas.ClearReceivedCalls();
    Press(world, server, twin, 1100f);
    int band = HeatGlow.Band(1100f);

    Assert.Contains(
      world
        .ClientApi.BlockTextureAtlas.ReceivedCalls()
        .Select(c => c.GetArguments().FirstOrDefault())
        .OfType<AssetLocation>(),
      key => key.Domain == "exlib" && key.Path.EndsWith($"-{band}")
    );
    ItemStack plate = bench.PieceInWork!;
    plate.Collectible.SetTemperature(
      bench.Api.World,
      plate,
      HeatGlow.ColdC + (HeatGlow.BandC * (band - 1)) - 10f
    );
    Frame(bench);

    Assert.Equal(band, bench.PieceHeat);
  }

  // Fails when a plate that only time cools keeps the heat step it was last read at.
  [Fact]
  public void A_plate_cooled_by_time_alone_takes_its_new_heat_step() {
    var (world, server, twin) = Twin();
    using var scope = world;
    var bench = (BlockEntityFastenerBench)twin.Twin;
    Press(world, server, twin, 1100f);
    int hot = bench.PieceHeat;

    world.AdvanceHours(3);

    Assert.True(bench.PieceHeat < hot, $"{bench.PieceHeat} after {hot}");
  }

  // Fails when a fitted die or a fed plate waits for a new chunk of the world before it is drawn.
  [Fact]
  public void A_die_and_a_plate_are_drawn_when_they_arrive() {
    var (world, server, twin) = Twin();
    using var scope = world;
    BEBehaviorMotion motion = twin.Twin.GetBehavior<BEBehaviorMotion>()!;
    const string Blade = "CutterGroup/Cutter/CutterBlade/*";
    const string Plate = "PieceInWork/NailPlate";
    Assert.DoesNotContain(Blade, motion.Shown!.Elements!);

    Press(world, server, twin, 20f);

    Assert.Contains(Blade, motion.Shown!.Elements!);
    Assert.Contains(Plate, motion.Shown!.Elements!);
  }

  // Fails when an exchange for the same block drops the drawn parts.
  [Fact]
  public void A_same_block_exchange_keeps_the_drawn_parts() {
    var (world, _, twin) = Twin();
    using var scope = world;
    var bench = (BlockEntityFastenerBench)twin.Twin;
    BEBehaviorMotion motion = bench.GetBehavior<BEBehaviorMotion>()!;
    MotionPart[] parts = [.. motion.Parts];

    bench.OnExchanged(bench.Block);
    twin.DrawMotion();

    Assert.NotEmpty(parts);
    Assert.Equal(parts, motion.Parts);
  }

  // Fails when an exchange for another facing keeps the parts of the old one.
  [Fact]
  public void An_exchange_to_another_facing_redraws() {
    var (world, _, twin) = Twin();
    using var scope = world;
    var bench = (BlockEntityFastenerBench)twin.Twin;
    BEBehaviorMotion motion = bench.GetBehavior<BEBehaviorMotion>()!;
    MotionPart[] parts = [.. motion.Parts];

    bench.OnExchanged(PortLips.Block(world, "iiex:forming-nailcutter-w"));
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
}
