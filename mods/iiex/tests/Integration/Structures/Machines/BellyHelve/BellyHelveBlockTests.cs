using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The belly helve block: its footprint, the stages that build it and the ring cell's place on the main.</summary>
public class BellyHelveBlockTests {
  private static BlockBellyHelve HelveBlock(string orientation) {
    var block = TestBlocks.Configure(
      new BlockBellyHelve(),
      $"iiex:forming-bellyhelve-{orientation}",
      1,
      ("type", "bellyhelve"),
      ("orientation", orientation)
    );
    DeclaredConstruction.On(block);
    return block;
  }

  private static ExBlockDef Def() =>
    BlockBellyHelve.Definitions("iiex").Single();

  #region Footprint

  private static JArray FillerOffsetsJson() =>
    (JArray)DefinitionLayouts.Resolved(Def())["attributes"]!["fillerOffsets"]!;

  // Fails when the footprint gains or loses a cell: the helve is eight fillers round its sunk stock.
  [Fact]
  public void The_footprint_is_eight_fillers_north_of_the_stock() {
    var cells = FillerOffsetsJson()
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .Order()
      .ToArray();

    Assert.Equal(
      new[]
      {
        (0, 1, -3),
        (0, 1, -2),
        (0, 1, -1),
        (0, 1, 0),
        (0, 2, -3),
        (0, 2, -2),
        (0, 2, -1),
        (0, 2, 0),
      },
      cells
    );
  }

  // Fails when the node moves off the ring cell, or the cell couples on one face only.
  [Fact]
  public void Only_the_ring_cell_hosts_the_mains_mpshaft_membership() {
    JToken ring = Assert.Single(
      FillerOffsetsJson(),
      o => o["behaviors"] is JArray
    );

    Assert.Equal(
      (0, 1, -2),
      ((int)ring["x"]!, (int)ring["y"]!, (int)ring["z"]!)
    );
    JToken member = Assert.Single((JArray)ring["behaviors"]!);
    Assert.Equal("mpshaft", (string)member["properties"]!["networkType"]!);
    Assert.True((bool)member["properties"]!["passThrough"]!);
    Assert.Equal("west", (string)member["face"]!);
  }

  [Theory]
  [InlineData("n", 0)]
  [InlineData("e", 270)]
  [InlineData("s", 180)]
  [InlineData("w", 90)]
  public void The_structure_angle_follows_the_orientation_variant(
    string orientation,
    int expected
  ) {
    Assert.Equal(expected, HelveBlock(orientation).StructureAngle);
  }

  // Fails when the ring cell is not turned with the footprint, so a west-facing helve looks for its ring east of
  // the stock.
  [Theory]
  [InlineData("n", 0, 1, -2)]
  [InlineData("e", 2, 1, 0)]
  [InlineData("s", 0, 1, 2)]
  [InlineData("w", -2, 1, 0)]
  public void The_ring_cell_turns_with_the_orientation(
    string orientation,
    int dx,
    int dy,
    int dz
  ) {
    BlockPos ring = HelveBlock(orientation).RingCell(new BlockPos(10, 5, 10));

    Assert.Equal(new BlockPos(10 + dx, 5 + dy, 10 + dz), ring);
  }

  #endregion

  #region Stages

  private static JArray Stages() => DefinitionStages.Of(Def());

  private static string[] RingElements =>
    DefinitionStages.Elements(Def(), "ring");

  private static (string Code, int Quantity)[] Bill(int stage) =>
    [
      .. ((JArray?)Stages()[stage]["requireStacks"] ?? []).Select(r =>
        ((string)r["code"]!, (int)r["quantity"]!)
      ),
    ];

  private static string[] Added(int stage) =>
    [.. Stages()[stage]["addElements"]!.Select(e => (string)e!)];

  // Fails when a stage is added or dropped, or the stock's stage pays at the block instead of the grid recipe.
  [Fact]
  public void Seven_stages_the_first_paid_by_the_grid_recipe() {
    Assert.Equal(7, Stages().Count);
    Assert.Empty(Bill(0));
    Assert.Equal(["Stock"], Added(0));
  }

  // Fails when the standards stage pays another count of standards, drops the bosses' two brass bushes, or pays other than one
  // bundle for the eight drawn bolts (HoldingDownNW, SW, NE, SE and the CapBoltS and CapBoltN of BossW and BossE).
  [Fact]
  public void The_standards_stage_pays_two_standards_and_a_bundle() {
    Assert.Equal(8, BlockBellyHelve.StandardBolts);
    Assert.Equal(
      [
        ("iiex:bellyhelve-standard", 2),
        ("iiex:bolt", 1),
        ("iiex:bush-brass", 2),
      ],
      Bill(1)
    );
    Assert.Equal(["Standards"], Added(1));
  }

  // Fails when the cam ring stage drops the plummers' two plain bearings, drops their drawn bolts (CapBoltS, CapBoltN, HoldingDownS, HoldingDownN on
  // PlummerW and PlummerE: eight, one bundle), pays a coupling box, or drops the plummers or a port's lip halves.
  [Fact]
  public void The_cam_ring_stage_pays_the_ring_and_a_bundle() {
    Assert.Equal(8, BlockBellyHelve.PlummerBolts);
    Assert.Equal(
      [
        ("iiex:bellyhelve-camring", 1),
        ("iiex:bolt", 1),
        ("iiex:bearing-plain", 2),
      ],
      Bill(2)
    );
    Assert.Contains("Plummers", Added(2));
    Assert.Equal(
      4,
      Added(2).Count(e => e.EndsWith("LipN") || e.EndsWith("LipS"))
    );
  }

  // Fails when a port picks a lip half with no main shaft blocktype to read its face from, instead of keeping both.
  [Fact]
  public void With_no_main_shaft_registered_a_port_keeps_both_halves() {
    using TestWorld world = PortLips.World(
      BlockBellyHelve.Definitions("iiex"),
      shafts: false
    );
    string[] staged = PortLips.Staged(RingElements);

    Assert.Equal(
      staged,
      UndrawnLips.Shown(
        PortLips.Block(world, "iiex:forming-bellyhelve-n"),
        world.World,
        staged
      )
    );
  }

  // Fails when a port stops showing the lip half its world face picks: facing north the east port draws LipN and
  // the west LipS, and facing south each draws the other.
  [Theory]
  [InlineData("n", "LipN", "LipS")]
  [InlineData("s", "LipS", "LipN")]
  public void A_port_shows_the_lip_half_its_world_face_picks(
    string side,
    string east,
    string west
  ) {
    using TestWorld world = PortLips.World(BlockBellyHelve.Definitions("iiex"));
    string[] shown = UndrawnLips.Shown(
      PortLips.Block(world, "iiex:forming-bellyhelve-" + side),
      world.World,
      PortLips.Staged(RingElements)
    )!;

    Assert.Contains($"{BlockBellyHelve.EastBar}/CouplingE{east}/*", shown);
    Assert.Contains($"{BlockBellyHelve.WestBar}/CouplingW{west}/*", shown);
    Assert.Contains($"{BlockBellyHelve.EastBar}/CouplingEJoint/*", shown);
    Assert.Contains($"{BlockBellyHelve.WestBar}/CouplingWJoint/*", shown);
    Assert.Equal(RingElements.Length - 2, shown.Length);
  }

  // Fails when stage 4 takes the cast helve instead of the worked one.
  [Fact]
  public void Stage_4_takes_the_worked_helve() {
    Assert.Equal(
      [("iiex:bellyhelve-helve", 1), ("iiex:helvelifter", 1)],
      Bill(3)
    );
    Assert.Equal(["Helve"], Added(3));
  }

  // Fails when the prop stage takes the cast stand or another count of bundles for the stand's four drawn bolts.
  [Fact]
  public void The_prop_stage_pays_the_worked_stand_one_bundle_and_the_post() {
    Assert.Equal(4, BlockBellyHelve.PropBolts);
    Assert.Equal(
      [
        ("iiex:bellyhelve-propstand", 1),
        ("iiex:bolt", 1),
        ("iiex:helveprop", 1),
      ],
      Bill(4)
    );
    Assert.Equal(["Prop"], Added(4));
  }

  // Fails when the anvil stage takes the cast anvil, or the faces are fitted before the anvil.
  [Fact]
  public void The_anvil_then_the_faces_close_the_build() {
    Assert.Equal([("iiex:bellyhelve-anvil", 1)], Bill(5));
    Assert.Equal(["Anvil"], Added(5));
    Assert.Equal([("iiex:helveface", 1), ("iiex:helvepad", 1)], Bill(6));
    Assert.Equal(["Faces"], Added(6));
  }

  // Fails when the frame pays other than the stock casting and three oak planks.
  [Fact]
  public void The_grid_recipe_pays_the_stock_and_three_oak_planks() {
    ExRecipeDef def = DefinitionGoldens
      .Collect("iiex", typeof(BlockBellyHelve).Assembly)
      .OfType<ExRecipeDef>()
      .Single(d => d.Code == "bellyhelve");
    JObject grid = (JObject)((JArray)def.ToJson()).Single();
    var bill = ((JObject)grid["ingredients"]!)
      .Properties()
      .ToDictionary(
        p => (string)p.Value["code"]!,
        p => (int?)p.Value["quantity"] ?? 1
      );

    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:cast-bellyhelve-stock"] = 1,
        ["game:plank-oak"] = 3,
      },
      bill
    );
    Assert.Equal("iiex:forming-bellyhelve-n", (string)grid["output"]!["code"]!);
  }

  #endregion

  #region The ring on the main

  private sealed class RingMember : BEBehaviorBellyHelveRing {
    public RingMember(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
      Connectors = [BlockFacing.WEST, BlockFacing.EAST];
    }
  }

  private static BlockCastIronShaft ShaftBlock() {
    var block = TestBlocks.Configure(
      new BlockCastIronShaft(),
      "iiex:mpenergy-shaft-main-we",
      703,
      ("type", "shaft"),
      ("size", "main"),
      ("orientation", "we")
    );
    block.SetNetworkTypeForTest("shaft");
    block.ApplyOrientationForTest("we");
    return block;
  }

  internal static readonly BlockPos Principal = new(0, 0, 0);
  private static readonly BlockPos Ring = new(0, 1, -2);
  private static readonly BlockPos West = new(-1, 1, -2);
  private static readonly BlockPos East = new(1, 1, -2);

  private static void PlantRcc(BlockEntity be, int completed, int stages) =>
    RccFake.Plant(be, completed, stages);

  // The helve on its principal with its ring cell between two free shafts, `completed` of its stages paid.
  internal static (TestWorld World, BlockEntityBellyHelve Helve) Scene(
    int completed,
    BlockEntityBellyHelve? helve = null,
    BlockEntity? west = null
  ) {
    BenchJobs.SeedShared();
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));

    helve ??= new BlockEntityBellyHelve();
    world.Place(Principal, HelveBlock("n"), helve);
    var ring = new BlockEntityStructureFiller { Principal = Principal };
    var member = new RingMember(ring) { NetworkSystem = world.Networks };
    ring.Behaviors.Add(member);
    world.Place(
      Ring,
      TestBlocks.Configure(new Block(), "iiex:bellyhelvering", 702),
      ring
    );
    world.Place(West, ShaftBlock(), west ?? new BlockEntityCastIronShaft());
    world.Place(East, ShaftBlock(), new BlockEntityCastIronShaft());
    world.Initialize(helve);
    PlantRcc(helve, completed, 7);
    foreach (BlockPos pos in new[] { Ring, West, East })
      world.AddNode(pos, "mpshaft");
    return (world, helve);
  }

  // Fails when the ring cell joins the main with the ring stage short of paid.
  [Fact]
  public void A_helve_short_of_its_ring_stage_leaves_the_main_in_two_halves() {
    var (world, _) = Scene(1);
    using (world) {
      Assert.NotSame(world.NetworkAt(West), world.NetworkAt(East));
    }
  }

  // Fails when paying the ring stage does not rebuild the run, so the halves stay two.
  [Fact]
  public void Paying_the_ring_stage_joins_the_main() {
    var (world, helve) = Scene(1);
    using (world) {
      PlantRcc(helve, 2, 7);
      helve.MarkDirty(true);

      Assert.Same(world.NetworkAt(West), world.NetworkAt(East));
      Assert.Same(world.NetworkAt(Ring), world.NetworkAt(East));
    }
  }

  // Fails when the ring joins at the ring stage's first paid stage rather than the last of the build.
  [Fact]
  public void A_finished_helve_has_the_main_through_its_ring() {
    var (world, helve) = Scene(6);
    using (world) {
      Assert.True(helve.RingFitted);
      Assert.Same(world.NetworkAt(West), world.NetworkAt(East));
    }
  }

  private static BlockCastIronShaft ShaftBlock(string orientation) {
    var block = TestBlocks.Configure(
      new BlockCastIronShaft(),
      $"iiex:mpenergy-shaft-main-{orientation}",
      703,
      ("type", "shaft"),
      ("size", "main"),
      ("orientation", orientation)
    );
    block.SetNetworkTypeForTest("shaft");
    block.ApplyOrientationForTest(orientation);
    return block;
  }

  // The rotateY a main shaft of the orientation is drawn at, from its definition.
  private static float ShaftRotateY(string orientation) =>
    (float)
      BlockCastIronShaft.Definitions("iiex").First().ToJson()["shapebytype"]![
        $"*-{orientation}"
      ]!["rotateY"]!;

  // Which way a positive turn of the drawn main moves the top of a shaft of the orientation, in world blocks.
  private static Vec3f DrawnTopMotion(string orientation) {
    var part = new TurningPart([]);
    var rotation = new Vec3f(0f, ShaftRotateY(orientation), 0f);
    float[] top = [0.5f, 1f, 0.5f, 1f];
    float[] from = Mat4f.MulWithVec4(
      BEBehaviorTurningParts.Compose(new Vec3f(), rotation, part, 0d),
      top
    );
    float[] to = Mat4f.MulWithVec4(
      BEBehaviorTurningParts.Compose(new Vec3f(), rotation, part, 0.01d),
      top
    );
    return new Vec3f(to[0] - from[0], to[1] - from[1], to[2] - from[2]);
  }

  // Fails when the helve reads the main's raw sign: facing s or w it then takes a main turning the ring's top toward
  // the head for one turning it away. The main runs through the ring (side 0) or ends in it from either side.
  [Theory]
  [InlineData("n", 0)]
  [InlineData("n", -1)]
  [InlineData("n", 1)]
  [InlineData("e", 0)]
  [InlineData("e", -1)]
  [InlineData("e", 1)]
  [InlineData("s", 0)]
  [InlineData("s", -1)]
  [InlineData("s", 1)]
  [InlineData("w", 0)]
  [InlineData("w", -1)]
  [InlineData("w", 1)]
  public void A_main_turning_the_rings_top_toward_the_head_reads_working(
    string orientation,
    int side
  ) {
    using var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    BlockBellyHelve block = HelveBlock(orientation);
    var helve = new BlockEntityBellyHelve();
    world.Place(Principal, block, helve);
    BlockPos ring = block.RingCell(Principal);
    bool alongX = orientation is "n" or "s";
    string shaftOrientation = alongX ? "we" : "ns";
    BlockFacing low = alongX ? BlockFacing.WEST : BlockFacing.NORTH;
    var filler = new BlockEntityStructureFiller { Principal = Principal };
    var member = new RingMember(filler);
    member.Connectors = [low, low.Opposite];
    member.NetworkSystem = world.Networks;
    filler.Behaviors.Add(member);
    world.Place(
      ring,
      TestBlocks.Configure(new Block(), "iiex:bellyhelvering", 702),
      filler
    );
    var shafts = new List<BlockPos>();
    if (side <= 0)
      shafts.Add(ring.AddCopy(low));
    if (side >= 0)
      shafts.Add(ring.AddCopy(low.Opposite));
    foreach (BlockPos pos in shafts)
      world.Place(
        pos,
        ShaftBlock(shaftOrientation),
        new BlockEntityCastIronShaft()
      );
    world.Initialize(helve);
    PlantRcc(helve, 6, 7);
    world.AddNode(ring, "mpshaft");
    foreach (BlockPos pos in shafts)
      world.AddNode(pos, "mpshaft");
    var net = (MpShaftNetwork)world.NetworkAt(ring)!;
    Assert.Same(net, world.NetworkAt(shafts[0]));
    net.OnTick(world.Accessor, 0.05f, world.Networks);

    Vec3f top = DrawnTopMotion(shaftOrientation);
    var head = new Vec3f(Principal.X - ring.X, 0f, Principal.Z - ring.Z);
    float towardHead = MathF.Sign(top.Dot(head));
    int shaft = net.Store.IndexOf(NodeKey.Centre(shafts[0]));
    net.Store.Mix(
      net.Store.GroupOf(shaft),
      1e9f,
      2f * towardHead / net.Store.RatioOf(shaft)
    );

    Assert.NotEqual(0f, towardHead);
    Assert.Equal(2f, helve.WorkingSpeedRadS, 2);
  }

  #endregion

  #region A stall

  // The helve as the train of a wheel's size and a drive too weak to lift it presents the run: the wheel's inertia and the
  // drive at the ring.
  private sealed class TrainHelve
    : BlockEntityBellyHelve,
      IMpEnergyProducer,
      IMpEnergyStorage,
      IMpEnergyConsumer {
    public float DriveNm;

    public float DriveTorque(float speed) => DriveNm;

    public float Inertia => 161_200f;

    float IMpEnergyConsumer.LoadTorque(float speed) => LoadTorque(speed);
  }

  private static string Info(BlockEntityBellyHelve helve) {
    var info = new StringBuilder();
    helve.GetBlockInfo(null!, info);
    return info.ToString();
  }

  // Fails when an empty pad's info names what the pad takes.
  [Fact]
  public void An_empty_pad_adds_no_line() {
    var (world, helve) = Scene(6);
    using (world) {
      Assert.Equal(
        ["iiex:bellyhelve-info-propped"],
        Info(helve).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
      );

      var pad = new TreeAttribute();
      pad.SetInt("kind", (int)PadWork.Break);
      helve.Pad.Load(pad);

      string info = Info(helve);
      Assert.Contains("bellyhelve-info-pad-pig", info);
    }
  }

  // Fails when the lay line shows no stock, or any item the pad does not take (mutant: the stock filter dropped or
  // inverted in LayLine).
  [Fact]
  public void The_lay_line_shows_the_stock_the_pad_takes_and_nothing_else() {
    var (world, helve) = Scene(6);
    using (world) {
      world.RegisterItem("iiex:stock-bloom");
      world.RegisterItem("iiex:stock-bloompile2");
      world.RegisterItem("iiex:stock-bloompile4");
      world.RegisterItem("game:ingot-blistersteel");
      world.RegisterItem("game:ingot-iron");
      var selection = new BlockSelection {
        Position = Principal.Copy(),
        SelectionBoxId = BlockBellyHelve.AnvilControl,
      };

      WorldInteraction lay = Assert.Single(
        helve.Block.GetPlacedBlockInteractionHelp(
          world.World,
          selection,
          null!
        ),
        line => line.ActionLangCode == "iiex:bellyhelve-help-lay"
      );

      Assert.Equal(
        [
          "game:ingot-blistersteel",
          "iiex:stock-bloompile2",
          "iiex:stock-bloompile4",
        ],
        lay.Itemstacks.Select(stack => stack.Collectible.Code.ToString())
          .Order()
      );
    }
  }

  // Fails when a second look at the lay line walks the collectibles again (mutant: LayLine takes LayStacks uncached).
  [Fact]
  public void The_lay_lines_stock_is_resolved_once_a_world() {
    var (world, helve) = Scene(6);
    using (world) {
      world.RegisterItem("iiex:stock-bloompile2");
      var selection = new BlockSelection {
        Position = Principal.Copy(),
        SelectionBoxId = BlockBellyHelve.AnvilControl,
      };
      ItemStack[] Lay() =>
        Assert
          .Single(
            helve.Block.GetPlacedBlockInteractionHelp(
              world.World,
              selection,
              null!
            ),
            line => line.ActionLangCode == "iiex:bellyhelve-help-lay"
          )
          .Itemstacks;

      ItemStack[] first = Lay();

      Assert.NotEmpty(first);
      Assert.Same(first, Lay());
    }
  }

  // The main's standing torque on the shaft beside the ring.
  private sealed class StandingShaft
    : BlockEntityCastIronShaft,
      IMpEnergyConsumer {
    public float LoadTorque(float speed) => 0f;

    float IMpEnergyConsumer.StandingNm => 4_197f;
  }

  // Replaces the ring's run with the ring cell and the shaft beside it, turning at `speed` rad/s under a drive of
  // `driveNm` at the ring.
  private static void SeedLine(TestWorld world, float speed, float driveNm) {
    var net = (MpShaftNetwork)world.NetworkAt(Ring)!;
    var store = new MpShaftStore();
    int group = store.AddGroup(speed, 0d);
    int ring = store.AddNode(NodeKey.Centre(Ring), group, 161_200f, 0f);
    int line = store.AddNode(NodeKey.Centre(West), group, 10f, 4_197f);
    store.SetDrive(ring, driveNm);
    store.TryAddEdge(ring, line, 1f, 1);
    ReflectionHelpers.SetField(net, "_store", store);
  }

  // Runs the helve on a main seeded at 1.2 rad/s for 300 s of 200 ms network steps, then 10 s more once the run has
  // stopped.
  private static (bool Reached, string Info, float Synced) Stall(
    float driveNm,
    bool propped
  ) {
    var helve = new TrainHelve { DriveNm = driveNm };
    var (world, _) = Scene(6, helve, new StandingShaft());
    using (world) {
      if (!propped)
        helve.TogglePropped();
      SeedLine(world, 1.2f, driveNm);
      var net = (MpShaftNetwork)world.NetworkAt(Ring)!;
      bool reached = false;
      int after = 0;
      for (int tick = 0; tick < 1500 + 50 && after < 50; tick++) {
        net.OnTick(world.Accessor, 0.2f, world.Networks);
        helve.AdvanceStroke(0.2f);
        reached |= net.Store.Speed(0) == 0f;
        if (reached)
          after++;
      }
      var saved = new TreeAttribute();
      helve.ToTreeAttributes(saved);
      return (reached, Info(helve), saved.GetFloat("helveSpeed"));
    }
  }

  // Fails when the helve does not stall to a halt on a drive below the wheel's own torque, or its halt is not synced
  // as a standstill: the info reads working and the clients are left the last speed above 0.
  [Fact]
  public void A_drive_too_weak_for_the_helve_stalls_the_run_to_a_standstill() {
    var (reached, info, synced) = Stall(4_966f, propped: false);

    Assert.True(reached);
    Assert.Equal(0f, synced);
    Assert.DoesNotContain("bellyhelve-info-working", info);
    Assert.Contains("bellyhelve-info-stalled", info);
  }

  // Fails when the stall comes from anything but the helve's load on a drive short of it: a drive of 5.8 kN m carries
  // the cams' mean load, and a propped helve draws none.
  [Theory]
  [InlineData(5_800f, false)]
  [InlineData(4_966f, true)]
  public void A_drive_that_carries_the_helve_never_stands(
    float driveNm,
    bool propped
  ) {
    var (reached, _, _) = Stall(driveNm, propped);

    Assert.False(reached);
  }

  // Fails when a helve stopped inside a lift asks the lift's peak at speed 0: a drive of 6.5 kN m, over the mean and
  // the standing torque (5.8) and under the peak and the standing torque (7.3), then never turns the run at all.
  [Fact]
  public void A_drive_between_the_mean_and_the_peak_restarts_a_helve_stopped_mid_lift() {
    var helve = new TrainHelve { DriveNm = 6_500f };
    var (world, _) = Scene(6, helve, new StandingShaft());
    using (world) {
      helve.TogglePropped();
      SeedLine(world, 0f, 6_500f);
      ReflectionHelpers.SetField(helve, "_loadPhase", 0.5f);
      var net = (MpShaftNetwork)world.NetworkAt(Ring)!;

      float fastest = 0f;
      for (int tick = 0; tick < 50; tick++) {
        net.OnTick(world.Accessor, 0.2f, world.Networks);
        helve.AdvanceStroke(0.2f);
        fastest = MathF.Max(fastest, net.Store.Speed(0));
      }

      Assert.True(fastest > 0f);
    }
  }

  #endregion

  #region No shaft

  // Ticks the ring's run once, then sets it turning at `speed` rad/s.
  private static MpShaftNetwork Turning(TestWorld world, float speed) {
    var net = (MpShaftNetwork)world.NetworkAt(Ring)!;
    net.OnTick(world.Accessor, 0.2f, world.Networks);
    ((float[])ReflectionHelpers.GetField(net.Store, "_speed")!)[0] = speed;
    return net;
  }

  // Fails when the ring cell brings no inertia of its own to the run: a main cell's.
  [Fact]
  public void The_ring_cell_carries_a_main_cells_inertia() {
    var (world, _) = Scene(6);
    using (world) {
      var net = (MpShaftNetwork)world.NetworkAt(Ring)!;
      net.OnTick(world.Accessor, 0.2f, world.Networks);

      int ring = net.Store.IndexOf(NodeKey.Centre(Ring));
      Assert.Equal(IiexValues.ShaftInertia, net.Store.InertiaOf(ring));
    }
  }

  // Fails when each read of the load is taken as a network step: three reads in one step move the cam phase three
  // times as far as one read.
  [Fact]
  public void Reads_of_the_load_within_one_step_move_its_phase_once() {
    float Phase(int reads) {
      var (world, helve) = Scene(6);
      using (world) {
        helve.TogglePropped();
        Turning(world, 1.85f);
        for (int read = 0; read < reads; read++)
          helve.LoadTorque(1.85f);
        return (float)ReflectionHelpers.GetField(helve, "_loadPhase")!;
      }
    }

    Assert.Equal(Phase(1), Phase(3), 4);
  }

  // Fails when the ring left on a run with no shaft keeps turning at its last speed under the cams' load and lands
  // blows: the helve on one main cell, turning, has that cell taken away.
  [Fact]
  public void A_ring_left_with_no_shaft_lands_no_blow() {
    var (world, helve) = Scene(6);
    using (world) {
      helve.TogglePropped();
      world.RemoveNode(East);
      Turning(world, 1.85f);
      world.RemoveNode(West);
      var net = (MpShaftNetwork)world.NetworkAt(Ring)!;

      int blows = 0;
      for (int tick = 0; tick < 50; tick++) {
        net.OnTick(world.Accessor, 0.2f, world.Networks);
        blows += helve.AdvanceStroke(0.2f);
      }

      Assert.Equal(0, blows);
    }
  }

  #endregion
}
