using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The flywheels: the normal wheel, a staged megablock whose axle is a main-size node of the "mpshaft" run on
/// its hub cell, and the large wheel, the storage node of the mechanical-energy network.</summary>
public class FlywheelTests {
  private static BlockFlywheel FlywheelBlock(string orientation) {
    var block = TestBlocks.Configure(
      new BlockFlywheel(),
      $"iiex:mpenergy-flywheel-normal-{orientation}",
      1,
      // `type` names the family member; the size lives in its own group (CodePrefixCollision).
      ("type", "flywheel"),
      ("size", "normal"),
      ("orientation", orientation)
    );
    DeclaredConstruction.On(block);
    return block;
  }

  private static BlockFlywheelLarge LargeBlock(string orientation) {
    var block = TestBlocks.Configure(
      new BlockFlywheelLarge(),
      $"iiex:mpenergy-flywheel-large-{orientation}",
      2,
      ("type", "flywheel"),
      ("size", "large"),
      ("orientation", orientation)
    );
    DeclaredConstruction.On(block);
    return block;
  }

  private static BlockEntityFlywheel Built() {
    var be = new BlockEntityFlywheel { Block = FlywheelBlock("ns") };
    RccFake.Complete(be);
    return be;
  }

  #region Inertia

  // Fails when the key is not the drawing's: the rim alone is 9,887 and falls outside the 1 %.
  [Fact]
  public void Normal_flywheel_is_its_drawing() {
    // netunit/inertia.py on mp-megablock-flywheel-proposed.json: 10,282 kg*m^2, 749.2 N*m standing.
    var config = new IiexConfig();

    Assert.InRange(
      config.FlywheelInertiaNormal,
      10_282f * 0.99f,
      10_282f * 1.01f
    );
    Assert.InRange(
      config.FlywheelStandingNormalNm,
      749.2f * 0.99f,
      749.2f * 1.01f
    );
    Assert.Equal(config.FlywheelInertiaNormal, Built().Inertia);
    Assert.Equal(config.FlywheelStandingNormalNm, Built().StandingNm);
  }

  // Fails when the large key is the rim alone (140,358) or the hub nodes do not split the wheel between them.
  [Fact]
  public void Large_flywheel_is_its_drawing() {
    // netunit/inertia.py on mp-megablock-flywheellarge-proposed.json: 155,330 kg*m^2, 3,635.7 N*m standing.
    var config = new IiexConfig();
    var be = new BlockEntityFlywheelLarge { Block = LargeBlock("ns") };
    RccFake.Complete(be);

    Assert.InRange(
      config.FlywheelInertiaLarge,
      155_330f * 0.99f,
      155_330f * 1.01f
    );
    Assert.InRange(
      config.FlywheelStandingLargeNm,
      3_635.7f * 0.99f,
      3_635.7f * 1.01f
    );
    Assert.Equal(
      config.FlywheelInertiaLarge,
      be.Inertia * BlockEntityFlywheelLarge.HubNodes
    );
    Assert.Equal(
      config.FlywheelStandingLargeNm,
      be.StandingNm * BlockEntityFlywheelLarge.HubNodes
    );
  }

  // Fails when a wheel under construction already adds its inertia to the run.
  [Fact]
  public void A_wheel_still_under_construction_adds_no_inertia() {
    var be = new BlockEntityFlywheel { Block = FlywheelBlock("ns") };

    Assert.Equal(0f, be.Inertia);
  }

  [Fact]
  public void The_large_wheel_stores_far_more_than_the_normal_one() {
    // Inertia scales with R^4 * t; the large wheel targets about 15x the normal one.
    Assert.True(
      IiexValues.FlywheelInertiaLarge > IiexValues.FlywheelInertiaNormal * 5f,
      $"large inertia {IiexValues.FlywheelInertiaLarge} is not meaningfully bigger than "
        + $"normal {IiexValues.FlywheelInertiaNormal}"
    );
  }

  #endregion

  #region The axle node on the hub cell

  private sealed class HubMember : BEBehaviorFlywheelHub {
    public HubMember(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
      Connectors = [BlockFacing.NORTH, BlockFacing.SOUTH];
    }
  }

  private sealed class LoadedRcc(BlockEntity be) : ExRightClickConstructable(be) {
    public override void Initialize(ICoreAPI api, JsonObject properties) { }
  }

  private sealed class DrivenShaft : BlockEntityCastIronShaft, IMpEnergyProducer {
    public float Drive { get; set; }

    public float Free { get; set; } = float.PositiveInfinity;

    public float DriveTorque(float speed) =>
      Drive * Math.Max(0f, 1f - speed / Free);

    public float DriveSlope(float speed) => speed >= Free ? 0f : -Drive / Free;
  }

  private static BlockCastIronShaft ShaftBlock() {
    var block = TestBlocks.Configure(
      new BlockCastIronShaft(),
      "iiex:mpenergy-shaft-main-ns",
      703,
      ("type", "shaft"),
      ("size", "main"),
      ("orientation", "ns")
    );
    block.SetNetworkTypeForTest("shaft");
    block.ApplyOrientationForTest("ns");
    return block;
  }

  private static readonly BlockPos Principal = new(0, 0, 0);
  private static readonly BlockPos Hub = new(0, 1, 0);
  private static readonly BlockPos South = new(0, 1, 1);
  private static readonly BlockPos North = new(0, 1, -1);

  // The construction of a placed wheel with `completed` of its `stages` paid; a wheel that has not been initialized
  // has no animator to carry it.
  private static void PlantRcc(BlockEntity wheel, int completed, int stages) =>
    RccFake.Plant(wheel, completed, stages);

  // A wheel on its principal with its hub filler between a driven shaft to the south and a free one to the north;
  // built unless `paid` names how many of its four stages are.
  internal static (TestWorld World, BlockEntityFlywheel Wheel) Scene(
    float drive = 1000f,
    int? paid = null,
    float free = float.PositiveInfinity
  ) {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));

    var wheel = new BlockEntityFlywheel();
    world.Place(Principal, FlywheelBlock("ns"), wheel);
    var hub = new BlockEntityStructureFiller { Principal = Principal };
    hub.Behaviors.Add(new HubMember(hub));
    world.Place(
      Hub,
      TestBlocks.Configure(new Block(), "iiex:flywheelhub", 702),
      hub
    );
    world.Place(
      South,
      ShaftBlock(),
      new DrivenShaft { Drive = drive, Free = free }
    );
    world.Place(North, ShaftBlock(), new DrivenShaft());
    world.Initialize(wheel);
    if (paid is { } stages)
      PlantRcc(wheel, stages - 1, 4);
    else
      RccFake.Complete(wheel);
    foreach (BlockPos pos in new[] { Hub, South, North })
      world.AddNode(pos, "mpshaft");
    return (world, wheel);
  }

  internal static void Tick(TestWorld world, int times) {
    var run = (MpShaftNetwork)world.NetworkAt(Hub)!;
    for (int i = 0; i < times; i++)
      run.OnTick(world.Accessor, 0.2f, world.Networks);
  }

  [Fact]
  public void The_hub_and_both_shafts_are_one_run() {
    var (world, _) = Scene();
    using (world) {
      Assert.Same(world.NetworkAt(Hub), world.NetworkAt(South));
      Assert.Same(world.NetworkAt(Hub), world.NetworkAt(North));
    }
  }

  // Fails when the hub is made a member at placement, so a frame with no axle already joins the two shafts.
  [Fact]
  public void A_frame_without_its_axle_joins_no_run() {
    var (world, _) = Scene(paid: 1);
    using (world) {
      Assert.NotSame(world.NetworkAt(South), world.NetworkAt(North));
    }
  }

  // Fails when paying the axle stage does not rebuild the run, so the shafts stay two.
  [Fact]
  public void Paying_the_axle_stage_joins_the_shafts() {
    var (world, wheel) = Scene(paid: 1);
    using (world) {
      PlantRcc(wheel, 1, 4);
      wheel.MarkDirty(true);

      Assert.Same(world.NetworkAt(South), world.NetworkAt(North));
    }
  }

  // Fails when the wheel reports no standing torque, so a built wheel idles as fast as a bare run.
  [Fact]
  public void A_flywheel_brakes_the_idle_run() {
    float Idle(int? paid) {
      var (world, _) = Scene(drive: 1000f, paid: paid, free: 5f);
      using (world) {
        Tick(world, 3_000);
        return ((MpShaftNetwork)world.NetworkAt(Hub)!).Speed;
      }
    }

    float bare = Idle(3);
    float wheel = Idle(null);

    Assert.True(
      wheel <= bare - 0.2f,
      $"idle {wheel} rad/s with the wheel is not under the bare run's {bare}"
    );
  }

  // Fails when the wheel does not sample the hub node's run speed.
  [Fact]
  public void The_wheel_samples_the_speed_of_its_hub_run() {
    var (world, wheel) = Scene();
    using (world) {
      Assert.Equal(0f, wheel.SpeedRadS);
      Tick(world, 100);

      wheel.CheckSpeed();

      float run = ((MpShaftNetwork)world.NetworkAt(Hub)!).Speed;
      Assert.True(run > 0f);
      Assert.Equal(run, wheel.SpeedRadS, 3);
    }
  }

  private sealed class HeldShaft : BlockEntityCastIronShaft, IMpEnergyConsumer {
    public float LoadTorque(float speed) => 5000f;
  }

  // Fails when the wheel reads the standing group of a slipping mesh, not its own hub (mutant: CheckSpeed reads the
  // held shaft's node, the standing side).
  [Fact]
  public void A_wheel_on_the_turning_side_of_a_slipping_mesh_reads_its_own_speed() {
    var (world, wheel) = Scene();
    using (world) {
      BlockPos held = new(5, 1, 0);
      var heldShaft = new HeldShaft();
      heldShaft.Behaviors.Add(new BEBehaviorMpMesh(heldShaft));
      world.Place(held, ShaftBlock(), heldShaft);
      world.Initialize(heldShaft);
      world.AddNode(held, "mpshaft");
      Tick(world, 20);
      BlockEntity north = world.Accessor.GetBlockEntity(North);
      var meshes = new BEBehaviorMpMesh(north);
      north.Behaviors.Add(meshes);
      world.Initialize(north);
      meshes.Connect(
        NodeKey.Centre(North),
        NodeKey.Centre(held),
        16,
        16,
        10f,
        10f,
        1f
      );
      Tick(world, 200);

      wheel.CheckSpeed();

      var run = (MpShaftNetwork)world.NetworkAt(Hub)!;
      Assert.True(run.Store.GroupCount == 2, $"groups {run.Store.GroupCount}");
      Assert.True(
        MathF.Abs(run.NodeSpeedRadS(held)) < 0.5f * wheel.SpeedRadS,
        $"hub {run.NodeSpeedRadS(Hub)}, held {run.NodeSpeedRadS(held)}, wheel reads {wheel.SpeedRadS}"
      );
      Assert.True(wheel.SpeedRadS > 0.2f, $"wheel reads {wheel.SpeedRadS}");
      Assert.Equal(run.NodeSpeedRadS(Hub), wheel.SpeedRadS, 3);
    }
  }

  // Fails when the wheel compares each sample with the one before it instead of the speed it last sent: a run rising
  // 1 % a second never moves 2 % between samples, and the client keeps the first speed.
  [Fact]
  public void A_slow_change_still_reaches_the_client() {
    var (world, wheel) = Scene();
    using (world) {
      Tick(world, 1);
      var store = ((MpShaftNetwork)world.NetworkAt(Hub)!).Store;
      var speeds = (float[])ReflectionHelpers.GetField(store, "_speed")!;
      void Run(float radS) => Array.Fill(speeds, radS);

      float SentRadS() {
        var tree = new TreeAttribute();
        wheel.ToTreeAttributes(tree);
        return tree.GetFloat("turnRadS");
      }

      Run(2.5f);
      wheel.CheckSpeed();
      Assert.Equal(2.5f, wheel.SpeedRadS, 3);
      world.TakeServerDirty(Principal);
      float sent = SentRadS();
      float speed = 2.5f;
      int marks = 0;
      for (int i = 0; i < 10; i++) {
        speed *= 1.01f;
        Run(speed);
        wheel.CheckSpeed();
        if (world.TakeServerDirty(Principal)) {
          marks++;
          sent = SentRadS();
        }
      }

      Assert.True(marks > 0, "the wheel never re-sent its speed");
      Assert.InRange(sent, speed * 0.98f, speed * 1.02f);
    }
  }

  // The tree a built wheel saves after its run has spun up for `ticks` steps.
  private static (ITreeAttribute Tree, float RadS) SavedRun(int ticks) {
    var (world, wheel) = Scene();
    using (world) {
      Tick(world, ticks);
      var tree = new TreeAttribute();
      wheel.ToTreeAttributes(tree);
      return (tree, ((MpShaftNetwork)world.NetworkAt(Hub)!).Speed);
    }
  }

  // A server load of the wheel from `tree`, unpowered: the principal, then the shafts, then the hub cell whose node
  // joins them; `checkFirst` runs the wheel's first speed check before the hub loads.
  private static TestWorld Loaded(ITreeAttribute tree, bool checkFirst = false) {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    var wheel = new BlockEntityFlywheel();
    world.Place(Principal, FlywheelBlock("ns"), wheel);
    wheel.FromTreeAttributes(tree, world.World);
    var hub = new BlockEntityStructureFiller { Principal = Principal };
    hub.Behaviors.Add(new HubMember(hub));
    world.Place(
      Hub,
      TestBlocks.Configure(new Block(), "iiex:flywheelhub", 702),
      hub
    );
    world.Place(South, ShaftBlock(), new DrivenShaft());
    world.Place(North, ShaftBlock(), new DrivenShaft());
    world.Initialize(wheel);
    RccFake.Complete(wheel);
    world.AddNode(South, "mpshaft");
    world.AddNode(North, "mpshaft");
    if (checkFirst)
      wheel.CheckSpeed();
    world.Initialize(hub);
    return world;
  }

  // A saved, finished construction before the behaviour's Initialize, which gives it the stages.
  private sealed class LoadingRcc(BlockEntity be)
    : ExRightClickConstructable(be) {
    public override void Initialize(ICoreAPI api, JsonObject properties) =>
      Construction.Stages = [
        .. StageNames.Select(n => new ExConstructionStage { Name = n }),
      ];
  }

  private static readonly string[] StageNames =
  [
    "placed",
    FlywheelLayout.Stages.Axle,
    "third",
    "fourth",
  ];

  // Fails when a saved, fitted wheel reads no axle before its Initialize (the hub's node then joins no run until the
  // wheel's own), or when the saved speed is lost as the wheel joins after its hub.
  [Fact]
  public void A_hub_loading_before_its_wheel_joins_at_the_saved_speed() {
    var (tree, saved) = SavedRun(100);
    using var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    Block block = FlywheelBlock("ns");
    block.BlockEntityBehaviors =
    [
      new BlockEntityBehaviorType
      {
        Name = "ExRightClickConstructable",
        properties = JsonObject.FromJson(
          "{\"stages\":["
            + string.Join(",", StageNames.Select(n => $"{{\"name\":\"{n}\"}}"))
            + "]}"
        ),
      },
    ];
    var wheel = new BlockEntityFlywheel();
    world.Place(Principal, block, wheel);
    var rcc = new LoadingRcc(wheel);
    rcc.Construction.CurrentCompletedStage = StageNames.Length - 1;
    wheel.Behaviors.Add(rcc);
    wheel.FromTreeAttributes(tree, world.World);
    var hub = new BlockEntityStructureFiller { Principal = Principal };
    hub.Behaviors.Add(new HubMember(hub));
    world.Place(
      Hub,
      TestBlocks.Configure(new Block(), "iiex:flywheelhub", 702),
      hub
    );
    world.Place(South, ShaftBlock(), new DrivenShaft());
    world.Place(North, ShaftBlock(), new DrivenShaft());
    world.AddNode(South, "mpshaft");
    world.AddNode(North, "mpshaft");

    world.Initialize(hub);
    Assert.Same(world.NetworkAt(South), world.NetworkAt(North));
    world.Initialize(wheel);
    Tick(world, 1);

    Assert.InRange(
      ((MpShaftNetwork)world.NetworkAt(Hub)!).Speed,
      saved * 0.95f,
      saved * 1.01f
    );
  }

  // Fails when the wheel does not save its run, or its hub node does not take it back on load.
  [Fact]
  public void A_reload_keeps_the_speed_and_energy_of_the_run() {
    var (tree, saved) = SavedRun(100);
    Assert.True(saved > 0.2f, $"the run only reached {saved} rad/s");

    using var world = Loaded(tree);
    Tick(world, 1);

    Assert.InRange(
      ((MpShaftNetwork)world.NetworkAt(Hub)!).Speed,
      saved * 0.95f,
      saved * 1.01f
    );
  }

  // Fails when the wheel keeps its loaded run past its first speed check, so a hub cell reloaded later restarts the
  // run at the speed of the server's start.
  [Fact]
  public void A_hub_joining_after_the_first_speed_check_takes_no_saved_run() {
    var (tree, _) = SavedRun(100);

    using var world = Loaded(tree, checkFirst: true);
    Tick(world, 1);

    Assert.Equal(0f, ((MpShaftNetwork)world.NetworkAt(Hub)!).Speed, 3);
  }

  // Fails when a wheel short of its last stage reads the speed of the run its hub would stand on.
  [Fact]
  public void An_unbuilt_wheel_samples_no_speed() {
    var (world, wheel) = Scene(paid: 3);
    using (world) {
      Tick(world, 100);

      wheel.CheckSpeed();

      Assert.Equal(0f, wheel.SpeedRadS);
    }
  }

  // Fails when a placed wheel short of its last stage adds its inertia, as an entity that merely exists.
  [Fact]
  public void A_placed_wheel_short_of_its_last_stage_adds_no_inertia() {
    var (world, _) = Scene(paid: 3);
    using (world) {
      Tick(world, 1);

      var store = ((MpShaftNetwork)world.NetworkAt(Hub)!).Store;
      Assert.Equal(0f, store.InertiaOf(store.IndexOf(NodeKey.Centre(Hub))));
    }
  }

  // Fails when the hub node reads the filler's own entity, so the run gets no wheel inertia from the principal.
  [Fact]
  public void The_run_carries_the_wheels_inertia_at_the_hub() {
    var (world, _) = Scene();
    using (world) {
      Tick(world, 1);

      var store = ((MpShaftNetwork)world.NetworkAt(Hub)!).Store;
      Assert.Equal(
        IiexValues.FlywheelInertiaNormal,
        store.InertiaOf(store.IndexOf(NodeKey.Centre(Hub))),
        3
      );
    }
  }

  // Fails when the wheel's clip is read from a clock of its own or from another node, so it no longer shows the angle
  // of the run its hub holds.
  [Fact]
  public void The_wheels_clip_turns_on_the_angle_of_the_run_at_its_hub() {
    var (world, wheel) = Scene();
    using (world) {
      Tick(world, 10);
      MpRunAngles.SetServerSend(p =>
        MpRunAngles.For(world.ClientApi).Receive(p, 0)
      );
      try {
        Tick(world, 1);
      } finally {
        MpRunAngles.SetServerSend(null);
      }
      var store = ((MpShaftNetwork)world.NetworkAt(Hub)!).Store;
      double raw = store.NodeAngle(store.IndexOf(NodeKey.Centre(Hub)));
      RccFake.Complete(wheel);
      ClientTwin twin = ClientTwin.Stand(world, wheel)[0];
      RccFake.Complete(twin.Twin);

      float folded = (float)(
        raw - Math.Floor(raw / (2 * Math.PI)) * 2 * Math.PI
      );
      var saved = new TreeAttribute();
      wheel.ToTreeAttributes(saved);
      Assert.True(raw > 0d, "the run has turned");
      Assert.True(saved.HasAttribute("turnRun"), "run named on the principal");
      Assert.Equal(folded, ((BlockEntityFlywheel)twin.Twin).AngleRad(), 2);
    }
  }

  #endregion

  #region Rim

  [Fact]
  public void The_normal_rim_is_safe_to_eighteen_and_a_half_rad_per_second() {
    Assert.Equal(18.5f, Built().RimLimitRadS);
  }

  // Fails when the rim strain is not saved with the block, so a reload forgives an overspeed.
  [Fact]
  public void Rim_strain_survives_a_save() {
    using var world = new TestWorld();
    var be = new BlockEntityFlywheel();
    world.Place(Principal, FlywheelBlock("ns"), be);
    be.RimStrain = 0.4f;
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);

    var loaded = new BlockEntityFlywheel {
      Pos = be.Pos.Copy(),
      Block = be.Block,
    };
    world.Attach(loaded);
    loaded.FromTreeAttributes(tree, world.World);

    Assert.Equal(0.4f, loaded.RimStrain);
  }

  #endregion

  #region Stages and frame

  private static ExBlockDef NormalDef() =>
    BlockFlywheel.Definitions("iiex").Single();

  private static JArray Stages() => DefinitionStages.Of(NormalDef());

  private static (string Code, int Quantity)[] Bill(int stage) =>
    [
      .. ((JArray)Stages()[stage]["requireStacks"]!).Select(r =>
        ((string)r["code"]!, (int)r["quantity"]!)
      ),
    ];

  private static string[] Added(int stage) =>
    [.. Stages()[stage]["addElements"]!.Select(e => (string)e!)];

  // Fails when the first rim stage takes the retired rim casting, or the wrong count of spokes, or a spoke stage pays no bolt bundle for the eight bolts its four spokes draw.
  [Fact]
  public void Rim_stage_takes_four_spokes() {
    Assert.Equal(4, Stages().Count);
    Assert.Equal([("iiex:cast-flywheel-spoke", 4), ("iiex:bolt", 1)], Bill(2));
    Assert.Equal(
      ["Mass/Spoke1", "Mass/Spoke3", "Mass/Spoke5", "Mass/Spoke7"],
      Added(2)
    );
    Assert.Equal([("iiex:cast-flywheel-spoke", 4), ("iiex:bolt", 1)], Bill(3));
    Assert.Equal(
      ["Mass/Spoke2", "Mass/Spoke4", "Mass/Spoke6", "Mass/Spoke8"],
      Added(3)
    );
  }

  private static string[] AllAdded(int stages) =>
    [.. Enumerable.Range(0, stages).SelectMany(Added)];

  // Fails when a wheel's end shows the half its joined shaft cell's end shows, so the joint's two ends draw alike
  // (mutant: EndNLipN to EndNLipS in the axle stage of layouts/mpenergy/flywheel.json).
  [Theory]
  [InlineData("ns", EnumAxis.Z)]
  [InlineData("we", EnumAxis.X)]
  public void Each_axle_end_shows_the_half_its_joined_shaft_cell_does_not(
    string orientation,
    EnumAxis axis
  ) {
    BlockFacing north = ShaftEnds.NorthFace(axis);
    string[] added = Added(1);

    foreach (
      (string end, BlockFacing outward) in new[]
      {
        ("EndN", north),
        ("EndS", north.Opposite),
      }
    ) {
      string joined = ShaftEnds.Lip(outward.Opposite);
      string shown = ShaftEnds.Other(joined);
      Assert.Contains($"AxleShaft/Shaft/{end}{shown}", added);
      Assert.DoesNotContain($"AxleShaft/Shaft/{end}{joined}", added);
      Assert.Contains($"AxleShaft/Shaft/{end}Joint", added);
    }
  }

  // Fails when a stage draws the whole AxleShaft group, which carries the unused lip halves (mutant: the axle stage
  // of layouts/mpenergy/flywheel.json lists "AxleShaft").
  [Fact]
  public void No_stage_draws_the_unused_lip_halves_or_the_whole_axle_group() {
    string[] added = AllAdded(4);

    Assert.DoesNotContain("AxleShaft", added);
    Assert.DoesNotContain("AxleShaft/Shaft", added);
    Assert.DoesNotContain("AxleShaft/Shaft/EndNLipS", added);
    Assert.DoesNotContain("AxleShaft/Shaft/EndSLipN", added);
  }

  // Fails when the layout drops a cell of the 3x3 disc, gives the principal other than one box, or moves the gauge
  // off the six upper cells (mutant: a gauge control removed from layouts/mpenergy/flywheel.json).
  [Fact]
  public void The_footprint_and_controls_are_the_measured_boxes() {
    JToken attributes = DefinitionLayouts.Resolved(NormalDef())["attributes"]!;
    JToken[] cells = [.. attributes["fillerOffsets"]!];

    Assert.Equal(
      [
        (-1, 0, 0),
        (-1, 1, 0),
        (-1, 2, 0),
        (0, 1, 0),
        (0, 2, 0),
        (1, 0, 0),
        (1, 1, 0),
        (1, 2, 0),
      ],
      cells.Select(c => ((int)c["x"]!, (int)c["y"]!, (int)c["z"]!)).Order()
    );
    Assert.Equal(
      [(-1, 1, 0), (-1, 2, 0), (0, 1, 0), (0, 2, 0), (1, 1, 0), (1, 2, 0)],
      cells
        .Where(c => c["controls"]?.Any() == true)
        .Select(c => ((int)c["x"]!, (int)c["y"]!, (int)c["z"]!))
        .Order()
    );
    Assert.NotNull(attributes["principalCell"]!["collisionBox"]);
    Assert.Equal(
      ["gauge"],
      attributes["controls"]!.Select(c => (string)c["id"]!)
    );
  }

  private static int DrawnBolts(string shape, IEnumerable<string> selectors) {
    string[] roots = [.. selectors.Select(e => e.Replace("/*", ""))];
    int Count(JToken elements, string path) {
      int bolts = 0;
      foreach (JToken e in elements) {
        string at = path + (string)e["name"]!;
        bool drawn = roots.Any(r => at == r || at.StartsWith(r + "/"));
        if (drawn && IsBolt(e))
          bolts++;
        bolts += Count(e["children"] ?? new JArray(), at + "/");
      }
      return bolts;
    }
    return Count(AxleShape(shape)["elements"]!, "");
  }

  // A drawn bolt is a Head or CapBolt element no larger than a voxel; the 8x1x6 casting heads are not bolts.
  private static bool IsBolt(JToken e) {
    string name = (string)e["name"]!;
    if (!(name.Contains("Head") || name.StartsWith("CapBolt")))
      return false;
    float[] from = [.. e["from"]!.Select(v => (float)v)];
    float[] to = [.. e["to"]!.Select(v => (float)v)];
    return from.Zip(to, (a, b) => b - a).All(d => d <= 1f);
  }

  private static int Bundles(int bolts) => (bolts + 7) / 8;

  private static int RecipeBolts(string output) {
    ExRecipeDef def = DefinitionGoldens
      .Collect("iiex", typeof(BlockFlywheel).Assembly)
      .OfType<ExRecipeDef>()
      .Single(d => d.Code == "flywheel");
    JObject grid = (JObject)
      ((JArray)def.ToJson()).Single(g =>
        (string)g["output"]!["code"]! == output
      );
    return ((JObject)grid["ingredients"]!)
      .Properties()
      .Where(p => (string)p.Value["code"]! == "iiex:bolt")
      .Sum(p => (int?)p.Value["quantity"] ?? 1);
  }

  // Fails when a stage of the normal wheel pays other than one bundle per eight bolts its added elements draw, the
  // frame's paid at the recipe (mutant: stage 3's bolt 1 to 2 in BlockFlywheel).
  [Fact]
  public void Each_normal_stage_pays_a_bundle_per_eight_drawn_bolts() {
    Assert.Equal(
      Bundles(DrawnBolts("flywheel", ["Supports", "SolePlates"])),
      RecipeBolts("iiex:mpenergy-flywheel-normal-ns")
    );
    for (int stage = 1; stage < 4; stage++)
      Assert.Equal(
        Bundles(DrawnBolts("flywheel", Added(stage))),
        Bill(stage).Where(r => r.Code == "iiex:bolt").Sum(r => r.Quantity)
      );
  }

  // Fails when a stage of the large wheel pays other than one bundle per eight bolts its added elements draw, the
  // frame stage's paid at the recipe (mutant: stage 4's bolt 4 to 3 in BlockFlywheelLarge).
  [Fact]
  public void Each_large_stage_pays_a_bundle_per_eight_drawn_bolts() {
    Assert.Equal(
      Bundles(DrawnBolts("flywheel-large", LargeAdded(0))),
      RecipeBolts("iiex:mpenergy-flywheel-large-ns")
    );
    for (int stage = 1; stage < 5; stage++)
      Assert.Equal(
        Bundles(DrawnBolts("flywheel-large", LargeAdded(stage))),
        LargeBill(stage).Where(r => r.Code == "iiex:bolt").Sum(r => r.Quantity)
      );
  }

  // Fails when the axle stage pays another bill: the boss, two bushes, a bolt and one main shaft.
  [Fact]
  public void The_axle_stage_pays_the_main_the_boss_the_bushes_and_a_bolt() {
    Assert.Equal(
      [
        ("iiex:mpenergy-shaft-main-ns", 1),
        ("iiex:flywheel-boss", 1),
        ("iiex:bush-brass", 2),
        ("iiex:bolt", 1),
      ],
      Bill(1)
    );
    Assert.Contains("AxleShaft/Boss", Added(1));
    Assert.Contains("AxleShaft/Key", Added(1));
    Assert.Contains("ShaftHousing", Added(1));
  }

  // Fails when the frame pays four plates (the shipped bill) or a spur gear, or other than two standards and three bolt bundles.
  [Fact]
  public void Normal_frame_takes_two_standards_and_two_plates() {
    ExRecipeDef def = DefinitionGoldens
      .Collect("iiex", typeof(BlockFlywheel).Assembly)
      .OfType<ExRecipeDef>()
      .Single(d => d.Code == "flywheel");
    JObject grid = (JObject)
      ((JArray)def.ToJson()).Single(g =>
        (string)g["output"]!["code"]! == "iiex:mpenergy-flywheel-normal-ns"
      );
    var bill = ((JObject)grid["ingredients"]!)
      .Properties()
      .ToDictionary(
        p => (string)p.Value["code"]!,
        p => (int?)p.Value["quantity"] ?? 1
      );

    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:cast-flywheel-standardsole"] = 2,
        ["iiex:bolt"] = 3,
      },
      bill
    );
    Assert.Equal(
      "iiex:mpenergy-flywheel-normal-ns",
      (string)grid["output"]!["code"]!
    );
  }

  #endregion

  #region Footprint

  /// <summary>The <c>fillerOffsets</c> table from the code-first def, in the north frame ahead of placement
  /// rotation.</summary>
  private static JArray FillerOffsetsJson(string size) {
    ExBlockDef def =
      size == "large"
        ? BlockFlywheelLarge.Definitions("iiex").Single()
        : NormalDef();
    return (JArray)
      DefinitionLayouts.Resolved(def)["attributes"]!["fillerOffsets"]!;
  }

  [Theory]
  [InlineData("normal", 8)] // 3x3x1 minus the principal
  [InlineData("large", 49)] // 5x5x2 minus the principal
  public void The_footprint_reserves_the_disc_volume_minus_the_principal(
    string size,
    int expected
  ) {
    Assert.Equal(expected, FillerOffsetsJson(size).Count);
  }

  [Fact]
  public void The_normal_north_frame_footprint_is_a_thin_in_z_disc_centred_on_the_principal() {
    var cells = FillerOffsetsJson("normal")
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .ToHashSet();

    // ns = shaft along Z: 3x3 disc in X-Y at z=0, x in -1..1, y in 0..2, principal excluded.
    var expected = new HashSet<(int, int, int)>();
    for (int x = -1; x <= 1; x++)
      for (int y = 0; y <= 2; y++)
        if (x != 0 || y != 0)
          expected.Add((x, y, 0));

    Assert.Equal(expected, cells);
  }

  [Fact]
  public void The_large_footprint_is_two_thin_in_z_faces() {
    var zs = FillerOffsetsJson("large").Select(o => (int)o["z"]!).ToHashSet();
    Assert.Equal(new HashSet<int> { 0, 1 }, zs);
  }

  // Fails when the axle's node moves off the hub cell, or the principal at the bottom centre is the node instead.
  [Fact]
  public void Only_the_hub_cell_hosts_the_axles_mpshaft_membership() {
    JToken hub = Assert.Single(
      FillerOffsetsJson("normal"),
      o => o["behaviors"] is JArray
    );

    Assert.Equal((0, 1, 0), ((int)hub["x"]!, (int)hub["y"]!, (int)hub["z"]!));
    JToken member = Assert.Single((JArray)hub["behaviors"]!);
    Assert.Equal("mpshaft", (string)member["properties"]!["networkType"]!);
    Assert.True((bool)member["properties"]!["passThrough"]!);
    Assert.Equal("north", (string)member["face"]!);
  }

  // Fails when a hub moves off the shaft line or the large wheel hosts one node instead of one at each axle half.
  [Fact]
  public void The_large_hub_cells_each_host_a_node_of_the_axle() {
    var hubs = FillerOffsetsJson("large")
      .Where(o => o["behaviors"] is JArray)
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .Order()
      .ToArray();

    Assert.Equal([(0, 2, 0), (0, 2, 1)], hubs);
    Assert.All(
      FillerOffsetsJson("large").Where(o => o["behaviors"] is JArray),
      o =>
        Assert.Equal(
          "mpshaft",
          (string)o["behaviors"]![0]!["properties"]!["networkType"]!
        )
    );
  }

  [Theory]
  [InlineData("ns", 0)]
  [InlineData("we", 90)]
  public void The_structure_angle_follows_the_orientation_variant(
    string orientation,
    int expected
  ) {
    Assert.Equal(expected, FlywheelBlock(orientation).StructureAngle);
    Assert.Equal(expected, LargeBlock(orientation).StructureAngle);
  }

  [Fact]
  public void The_flywheel_entity_stores_energy_and_drives_nothing() {
    Assert.True(
      typeof(IMpEnergyStorage).IsAssignableFrom(typeof(BlockEntityFlywheel))
    );
    Assert.False(
      typeof(IMpEnergyProducer).IsAssignableFrom(typeof(BlockEntityFlywheel))
    );
  }

  #endregion

  #region The large wheel

  // Fails when a rotated footprint keeps the disc in the X-Y plane or loses the hub's membership.
  [Fact]
  public void Rotating_the_normal_wheel_to_we_turns_the_disc_plane_onto_the_z_y_plane() {
    BlockFlywheel block = FlywheelBlock("we");
    block.Attributes = new JsonObject(
      new JObject {
        ["fillerOffsets"] = (JArray)FillerOffsetsJson("normal").DeepClone(),
      }
    );
    var cells = StructureFillers.FootprintCells(
      block,
      new BlockPos(0, 0, 0),
      90
    );

    Assert.All(cells, c => Assert.Equal(0, c.Pos.X));
    FillerCell hub = Assert.Single(cells, c => c.Behaviors is { Length: > 0 });
    Assert.Equal(1, hub.Pos.Y);
    Assert.Equal(EnumAxis.X, hub.Behaviors![0].ConnectorFace!.Axis);
  }

  [Fact]
  public void The_large_flywheel_entity_stores_energy_and_drives_nothing() {
    Assert.True(
      typeof(IMpEnergyStorage).IsAssignableFrom(
        typeof(BlockEntityFlywheelLarge)
      )
    );
    Assert.False(
      typeof(IMpEnergyProducer).IsAssignableFrom(
        typeof(BlockEntityFlywheelLarge)
      )
    );
  }

  // Fails when the large rim's limit is not 10.9 rad/s, the speed at which its rim moves at 25 m/s.
  [Fact]
  public void The_large_rim_is_safe_to_ten_point_nine_rad_per_second() {
    var be = new BlockEntityFlywheelLarge { Block = LargeBlock("ns") };

    Assert.Equal(10.9f, be.RimLimitRadS);
  }

  private static readonly BlockPos[] LargeHubs = [new(0, 2, 0), new(0, 2, 1)];
  private static readonly BlockPos LargeNorth = new(0, 2, -1);
  private static readonly BlockPos LargeSouth = new(0, 2, 2);

  // A large wheel on its principal with a hub filler at each axle half between a driven shaft to the south and a free
  // one to the north; built unless `paid` names how many of its five stages are.
  private static (TestWorld World, BlockEntityFlywheelLarge Wheel) LargeScene(
    int? paid = null
  ) {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));

    var wheel = new BlockEntityFlywheelLarge();
    world.Place(Principal, LargeBlock("ns"), wheel);
    for (int i = 0; i < LargeHubs.Length; i++) {
      var hub = new BlockEntityStructureFiller { Principal = Principal };
      hub.Behaviors.Add(new HubMember(hub));
      world.Place(
        LargeHubs[i],
        TestBlocks.Configure(new Block(), $"iiex:flywheelhub{i}", 710 + i),
        hub
      );
    }
    world.Place(LargeSouth, ShaftBlock(), new DrivenShaft { Drive = 1000f });
    world.Place(LargeNorth, ShaftBlock(), new DrivenShaft());
    world.Initialize(wheel);
    if (paid is { } stages)
      PlantRcc(wheel, stages - 1, 5);
    else
      RccFake.Complete(wheel);
    foreach (BlockPos pos in LargeHubs.Concat(new[] { LargeSouth, LargeNorth }))
      world.AddNode(pos, "mpshaft");
    return (world, wheel);
  }

  // Fails when a built large wheel's hubs do not join the shafts at its two ends into one run.
  [Fact]
  public void The_large_hubs_and_both_shafts_are_one_run() {
    var (world, _) = LargeScene();
    using (world) {
      Assert.Same(world.NetworkAt(LargeHubs[0]), world.NetworkAt(LargeHubs[1]));
      Assert.Same(world.NetworkAt(LargeHubs[0]), world.NetworkAt(LargeSouth));
      Assert.Same(world.NetworkAt(LargeHubs[0]), world.NetworkAt(LargeNorth));
    }
  }

  // Fails when the hubs are made members at placement, so a large frame with no axle already joins the two shafts.
  [Fact]
  public void A_large_frame_without_its_axle_joins_no_run() {
    var (world, _) = LargeScene(paid: 1);
    using (world) {
      Assert.NotSame(world.NetworkAt(LargeSouth), world.NetworkAt(LargeNorth));
    }
  }

  // Fails when paying the large axle stage rebuilds the run from the normal wheel's hub height, so the shafts stay two.
  [Fact]
  public void Paying_the_large_axle_stage_joins_the_shafts() {
    var (world, wheel) = LargeScene(paid: 1);
    using (world) {
      PlantRcc(wheel, 1, 5);
      wheel.MarkDirty(true);

      Assert.Same(world.NetworkAt(LargeSouth), world.NetworkAt(LargeNorth));
    }
  }

  // Fails when each hub node reads the whole wheel's inertia, so the run counts a large wheel twice.
  [Fact]
  public void The_run_carries_the_large_wheels_inertia_once_between_its_hubs() {
    var (world, _) = LargeScene();
    using (world) {
      var run = (MpShaftNetwork)world.NetworkAt(LargeHubs[0])!;
      run.OnTick(world.Accessor, 0.2f, world.Networks);

      Assert.Equal(
        IiexValues.FlywheelInertiaLarge,
        LargeHubs.Sum(h =>
          run.Store.InertiaOf(run.Store.IndexOf(NodeKey.Centre(h)))
        ),
        3
      );
    }
  }

  // Fails when Initialize does not rebuild the run for an axle already paid, so shafts loaded before the principal stay two.
  [Fact]
  public void A_hub_added_before_its_principal_loads_joins_the_run() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    for (int i = 0; i < LargeHubs.Length; i++) {
      var hub = new BlockEntityStructureFiller { Principal = Principal };
      hub.Behaviors.Add(new HubMember(hub));
      world.Place(
        LargeHubs[i],
        TestBlocks.Configure(new Block(), $"iiex:flywheelhub{i}", 710 + i),
        hub
      );
    }
    world.Place(LargeSouth, ShaftBlock(), new DrivenShaft { Drive = 1000f });
    world.Place(LargeNorth, ShaftBlock(), new DrivenShaft());
    foreach (BlockPos pos in LargeHubs.Concat(new[] { LargeSouth, LargeNorth }))
      world.AddNode(pos, "mpshaft");
    using (world) {
      Assert.NotSame(world.NetworkAt(LargeSouth), world.NetworkAt(LargeNorth));

      var wheel = new BlockEntityFlywheelLarge { Block = LargeBlock("ns") };
      var rcc = new LoadedRcc(wheel);
      ReflectionHelpers.SetField(
        rcc,
        "rcc",
        new ExRightClickConstruction {
          Stages = RccFake.Stages(LargeBlock("ns"), 5),
          CurrentCompletedStage = 1,
        }
      );
      wheel.Behaviors.Add(rcc);
      world.Place(Principal, LargeBlock("ns"), wheel);
      world.Initialize(wheel);

      Assert.Same(world.NetworkAt(LargeSouth), world.NetworkAt(LargeNorth));
    }
  }

  // Fails when a large wheel short of its last stage adds its inertia, as an entity that merely exists.
  [Fact]
  public void A_placed_large_wheel_short_of_its_last_stage_adds_no_inertia() {
    var (world, _) = LargeScene(paid: 4);
    using (world) {
      var run = (MpShaftNetwork)world.NetworkAt(LargeHubs[0])!;
      run.OnTick(world.Accessor, 0.2f, world.Networks);

      Assert.Equal(
        0f,
        LargeHubs.Sum(h =>
          run.Store.InertiaOf(run.Store.IndexOf(NodeKey.Centre(h)))
        )
      );
    }
  }

  #region Large stages and frame

  private static JArray LargeStages() =>
    DefinitionStages.Of(BlockFlywheelLarge.Definitions("iiex").Single());

  private static (string Code, int Quantity)[] LargeBill(int stage) =>
    [
      .. ((JArray?)LargeStages()[stage]["requireStacks"] ?? []).Select(r =>
        ((string)r["code"]!, (int)r["quantity"]!)
      ),
    ];

  // Fails when the large axle stage pays one main shaft (the normal wheel's) or drops the large boss.
  [Fact]
  public void The_large_axle_stage_pays_two_mains_the_large_boss_the_bushes_and_a_bolt() {
    Assert.Equal(5, LargeStages().Count);
    Assert.Equal(
      [
        ("iiex:mpenergy-shaft-main-ns", 2),
        ("iiex:flywheellarge-boss", 1),
        ("iiex:bush-brass", 2),
        ("iiex:bolt", 1),
      ],
      LargeBill(1)
    );
    Assert.Contains("AxleShaft/Boss", LargeAdded(1));
    Assert.Contains("AxleShaft/Key", LargeAdded(1));
    Assert.Contains("ShaftHousing", LargeAdded(1));
  }

  private static string[] LargeAdded(int stage) =>
    [.. LargeStages()[stage]["addElements"]!.Select(e => (string)e!)];

  // Fails when a large wheel's end shows the half its joined shaft cell's end shows (mutant: Shaft2/EndNLipN to
  // Shaft2/EndNLipS in the axle stage of layouts/mpenergy/flywheellarge.json).
  [Theory]
  [InlineData(EnumAxis.Z)]
  [InlineData(EnumAxis.X)]
  public void Each_large_axle_end_shows_the_half_its_joined_shaft_cell_does_not(
    EnumAxis axis
  ) {
    BlockFacing north = ShaftEnds.NorthFace(axis);
    string[] added = LargeAdded(1);

    foreach (
      (string barrel, string end, BlockFacing outward) in new[]
      {
        ("Shaft2", "EndN", north),
        ("Shaft1", "EndS", north.Opposite),
      }
    ) {
      string joined = ShaftEnds.Lip(outward.Opposite);
      string shown = ShaftEnds.Other(joined);
      Assert.Contains($"AxleShaft/{barrel}/{end}{shown}", added);
      Assert.DoesNotContain($"AxleShaft/{barrel}/{end}{joined}", added);
      Assert.Contains($"AxleShaft/{barrel}/{end}Joint", added);
    }
  }

  // Fails when a stage draws the whole AxleShaft group, which carries the unused lip halves (mutant: the axle stage
  // of layouts/mpenergy/flywheellarge.json lists "AxleShaft").
  [Fact]
  public void No_large_stage_draws_the_unused_lip_halves_or_the_whole_axle_group() {
    string[] added = [.. Enumerable.Range(0, 5).SelectMany(LargeAdded)];

    Assert.DoesNotContain("AxleShaft", added);
    Assert.DoesNotContain("AxleShaft/Shaft1", added);
    Assert.DoesNotContain("AxleShaft/Shaft2", added);
    Assert.DoesNotContain("AxleShaft/Shaft1/EndSLipN", added);
    Assert.DoesNotContain("AxleShaft/Shaft2/EndNLipS", added);
  }

  // Fails when the layout gives another cell count than the 5x5x2 disc less the principal, or other than one
  // principal box, or loses the gauge (mutant: gauge removed from layouts/mpenergy/flywheellarge.json).
  [Fact]
  public void The_large_footprint_and_controls_are_the_measured_boxes() {
    JToken attributes = DefinitionLayouts.Resolved(
      BlockFlywheelLarge.Definitions("iiex").Single()
    )["attributes"]!;
    JToken[] cells = [.. attributes["fillerOffsets"]!];

    Assert.Equal(49, cells.Length);
    Assert.All(
      cells.Where(c => c["controls"]?.Any() == true),
      c => Assert.Equal("gauge", (string)c["controls"]![0]!["id"]!)
    );
    Assert.NotEmpty(cells.Where(c => c["controls"]?.Any() == true));
    Assert.NotNull(attributes["principalCell"]!["collisionBox"]);
    Assert.Equal(
      ["gauge"],
      attributes["controls"]!.Select(c => (string)c["id"]!)
    );
  }

  // Fails when the frame stage pays anything (the bench kit already paid the castings and the bolts) or does not lay
  // the end frames, pedestals and bearers together without a tool.
  [Fact]
  public void The_large_frame_rises_in_one_stage_of_end_frames_pedestals_and_bearers() {
    Assert.Empty(LargeBill(0));
    Assert.Equal(
      [
        "Supports/EndFrameW",
        "Supports/EndFrameE",
        "Supports/PedestalN",
        "Supports/PedestalS",
        "Supports/BearerNW",
        "Supports/BearerNE",
        "Supports/BearerSW",
        "Supports/BearerSE",
      ],
      LargeStages()[0]["addElements"]!.Select(e => (string)e!)
    );
    Assert.Null(LargeStages()[0]["tool"]);
  }

  // Fails when the spider and rim stages take other counts, or lay a rim segment in the wrong half.
  [Fact]
  public void The_large_arm_and_rim_stages_take_eight_arms_and_eight_rims_in_two_halves() {
    Assert.Equal(
      [("iiex:cast-flywheellarge-arm", 8), ("iiex:bolt", 4)],
      LargeBill(2)
    );
    Assert.Equal([("iiex:cast-flywheellarge-rim", 4)], LargeBill(3));
    Assert.Equal([("iiex:cast-flywheellarge-rim", 4)], LargeBill(4));
    Assert.Equal(
      Enumerable.Range(1, 8).Select(i => $"Mass/Arm{i}"),
      LargeStages()[2]["addElements"]!.Select(e => (string)e!)
    );
    Assert.Equal(
      ["Mass/Rim1", "Mass/Rim3", "Mass/Rim5", "Mass/Rim7"],
      LargeStages()[3]["addElements"]!.Select(e => (string)e!)
    );
    Assert.Equal(
      ["Mass/Rim2", "Mass/Rim4", "Mass/Rim6", "Mass/Rim8"],
      LargeStages()[4]["addElements"]!.Select(e => (string)e!)
    );
  }

  // Fails when the large frame takes a normal wheel, the normal wheel's castings, or other than two pedestals, two end
  // frames, four bearers and five bolt bundles.
  [Fact]
  public void The_large_frame_takes_two_pedestals_two_end_frames_four_bearers_and_five_bolts() {
    ExRecipeDef def = DefinitionGoldens
      .Collect("iiex", typeof(BlockFlywheel).Assembly)
      .OfType<ExRecipeDef>()
      .Single(d => d.Code == "flywheel");
    JObject grid = (JObject)
      ((JArray)def.ToJson()).Single(g =>
        (string)g["output"]!["code"]! == "iiex:mpenergy-flywheel-large-ns"
      );
    var bill = ((JObject)grid["ingredients"]!)
      .Properties()
      .ToDictionary(
        p => (string)p.Value["code"]!,
        p => (int?)p.Value["quantity"] ?? 1
      );

    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:cast-flywheellarge-pedestal"] = 2,
        ["iiex:cast-flywheellarge-endframe"] = 2,
        ["iiex:cast-flywheellarge-bearer"] = 4,
        ["iiex:bolt"] = 5,
      },
      bill
    );
    Assert.Equal(
      "iiex:diagram-mpenergy-flywheel",
      (string)grid["attributes"]!["diagram"]!
    );
  }

  // Fails when the large wheel's bench recipe is keyed to another diagram than the normal wheel's, or the two recipes
  // stop matching alone: a 3 x 1 laid SPB for the normal wheel and a 4 x 1 laid PEBT for the large.
  [Fact]
  public void Flywheel_diagram_serves_both_wheels() {
    JObject[] grids =
    [
      .. (
        (JArray)
          DefinitionGoldens
            .Collect("iiex", typeof(BlockFlywheel).Assembly)
            .OfType<ExRecipeDef>()
            .Single(d => d.Code == "flywheel")
            .ToJson()
      ).Cast<JObject>(),
    ];

    JObject Grid(string output) =>
      grids.Single(g => (string)g["output"]!["code"]! == output);
    JObject normal = Grid("iiex:mpenergy-flywheel-normal-ns");
    JObject large = Grid("iiex:mpenergy-flywheel-large-ns");

    Assert.Equal(2, grids.Length);
    foreach (JObject grid in new[] { normal, large })
      Assert.Equal(
        "iiex:diagram-mpenergy-flywheel",
        (string)grid["attributes"]!["diagram"]!
      );
    Assert.Equal("SB", (string)normal["ingredientPattern"]!);
    Assert.Equal("PEBT", (string)large["ingredientPattern"]!);
  }

  #endregion

  #region Axle ends

  private static JObject AxleShape(string name) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "mpenergy",
          name + ".json"
        )
      )
    );

  // Fails when a wheel's axle loses a lip half or seam group, or one stands outside the axle group the cycle turns,
  // so it stays still while the wheel turns.
  [Theory]
  [InlineData("flywheel")]
  [InlineData("flywheel-large")]
  public void A_wheels_turning_axle_carries_both_lap_cuts(string name) {
    JObject shape = AxleShape(name);
    JToken axle = shape["elements"]!.Single(e =>
      (string)e["name"]! == "AxleShaft"
    );
    JToken[] bars =
    [
      .. axle["children"]!.SelectMany(c => c["children"] ?? new JArray()),
    ];
    foreach (
      (string group, int leaves) in new[]
      {
        ("EndNLipN", 13),
        ("EndNLipS", 13),
        ("EndNJoint", 2),
        ("EndSLipN", 13),
        ("EndSLipS", 13),
        ("EndSJoint", 2),
      }
    ) {
      JToken found = bars.Single(c => (string)c["name"]! == group);
      Assert.Equal(leaves, found["children"]!.Count());
      Assert.DoesNotContain(
        shape["elements"]!,
        e => (string)e["name"]! == group
      );
    }
    Assert.DoesNotContain(
      bars.Concat(axle["children"]!),
      c => ((string)c["name"]!) is "KeyN" or "KeyS"
    );
    JToken cycle = shape["animations"]!.Single(a =>
      (string)a["code"]! == "cycle"
    );
    Assert.NotEqual(
      0f,
      (float)cycle["keyframes"]!.Last["elements"]!["AxleShaft"]!["rotationZ"]!
    );
  }

  #endregion

  #endregion
}
