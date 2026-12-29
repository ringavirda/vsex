using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using IronIndustryExpanded.BlockStructures.Construction;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using IronIndustryExpanded.BlockStructures.Furnaces;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Machine behaviour for the shear: footprint, tooling and stroke.</summary>
public partial class ShearStationTests {
  private const string StockCode = "iiex:stock-pile2";
  private const string ProductCode = "iiex:squarebar";

  private const int Stages = 3;

  // The shear on its principal with `completed` as its last paid stage; the last stage is a finished machine.
  internal static (TestWorld World, BlockEntityShear Shear, BlockPos Pos) Shear(
    JobRegistry? jobs = null,
    int completed = Stages - 1,
    string orientation = "ns",
    string hand = "shear"
  ) {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    world.RegisterItem(StockCode);
    world.RegisterItem(ProductCode);

    Block block = TestBlocks.Configure(
      new BlockShear(),
      $"iiex:forming-{hand}-" + FormerOrientations.Shear(orientation),
      1,
      ("type", hand),
      ("orientation", FormerOrientations.Shear(orientation))
    );
    var pos = new BlockPos(0, 1, 0);
    var shear = new TestShear(jobs);
    Runs.Add(shear, System.Tuple.Create(world, pos));
    world.Place(pos, block, shear);
    shear.Behaviors.Add(Constructable(shear, completed));
    world.Initialize(shear);
    PlantRcc(shear, completed);
    return (world, shear, pos);
  }

  private sealed class LoadedRcc(BlockEntity be) : ExRightClickConstructable(be) {
    public override void Initialize(ICoreAPI api, JsonObject properties) { }

    public override void OnBlockBroken(IPlayer? byPlayer = null) { }
  }

  // Reads its stages during Initialize, after the behaviours added before it, as a loaded save does.
  private sealed class LateRcc(BlockEntity be, int completed)
    : ExRightClickConstructable(be) {
    public override void Initialize(ICoreAPI api, JsonObject properties) =>
      Plant(this, completed);
  }

  private static void Plant(ExRightClickConstructable rcc, int completed) =>
    ReflectionHelpers.SetField(
      rcc,
      "rcc",
      new ExRightClickConstruction {
        Stages =
        [
          .. DefinitionStages
            .Names(BlockShear.Definitions)
            .Select(name => new ExConstructionStage { Name = name! }),
        ],
        CurrentCompletedStage = completed,
      }
    );

  private static ExRightClickConstructable Constructable(
    BlockEntityShear shear,
    int completed
  ) {
    var rcc = new LoadedRcc(shear);
    Plant(rcc, completed);
    return rcc;
  }

  private static void PlantRcc(BlockEntityShear shear, int completed) {
    ExRightClickConstructable rcc = Constructable(shear, completed);
    shear.Behaviors.RemoveAll(b => b is ExRightClickConstructable);
    shear.Behaviors.Add(rcc);
  }

  // Bypasses the shared process catalogue other suites read.
  private sealed class TestShear : BlockEntityShear {
    internal TestShear(JobRegistry? jobs) {
      if (jobs != null)
        Jobs = jobs;
    }

    // The sense a shear placed with its shaft's positive end north or west would draw its crank in.
    internal int? Sign;

    protected override int DrawSign => Sign ?? base.DrawSign;
  }

  private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
    BlockEntityShear,
    System.Tuple<TestWorld, BlockPos>
  > Runs = new();

  internal static JobRegistry Registry(
    int count = 2,
    int minTier = 0,
    float minTorque = 0f,
    float stage = 1.0f
  ) =>
    Holding(
      StockCode,
      ProductCode,
      count,
      stage,
      "grooved",
      torque: minTorque,
      tier: minTier
    );

  internal static ItemStack Stock(
    TestWorld world,
    int cropped = 0,
    float thickness = 1.0f
  ) {
    var stack = new ItemStack(world.GetItem(new AssetLocation(StockCode))!);
    new WorkPiece(Tests.Stock.Pile2, thickness, 0f, "grooved", cropped).ToStack(
      stack
    );
    return stack;
  }

  internal static ItemStack Blades(TestWorld world, int tier) {
    Item item = world.RegisterItem($"iiex:shearblade-tier{tier}");
    item.Attributes = new Vintagestory.API.Datastructures.JsonObject(
      Newtonsoft.Json.Linq.JToken.Parse(
        $$"""{ "machinetool": { "schema": 2, "tier": {{tier}}, "kind": "shearblade" } }"""
      )
    );
    return new ItemStack(item);
  }

  #region The footprint is the owner's layout

  // Fails when the block's own network type is not mpshaft, which the placement and wrench checks read.
  [Fact]
  public void The_shear_block_is_a_node_of_the_mpshaft_type() {
    Assert.Equal("mpshaft", new BlockShear().NetworkType);
  }

  // Fails when the footprint is not the planned seven cells: the bed's four along x and the row above all but the
  // gear cell (mutant: the shaft's north cell kept as a filler).
  [Fact]
  public void The_shear_reserves_seven_cells_along_its_four_cell_bed() {
    // Reads the shipped definition; a placed block here carries no attributes.
    Newtonsoft.Json.Linq.JToken? offsets = DefinitionLayouts
      .Resolved(BlockShear.Definitions("iiex").First())["attributes"]
      ?["fillerOffsets"];
    Assert.NotNull(offsets);

    var cells = StructureFillers
      .ReadOffsets(new JsonObject(offsets))
      .ToDictionary(c => (c.Offset.X, c.Offset.Y, c.Offset.Z));

    Assert.Equal(
      [(-2, 0, 0), (-2, 1, 0), (-1, 0, 0), (-1, 1, 0), (0, 1, 0), (1, 0, 0)],
      cells.Keys.Order()
    );
    Assert.All(cells.Values, c => Assert.NotNull(c.CollisionBoxes));
  }

  [Fact]
  public void The_blade_nest_rotates_with_the_placed_orientation() {
    (TestWorld world, _, BlockPos pos) = Shear();
    var authored = (BlockShear)world.GetBlock(pos);

    // ns is the authored frame; the nest sits one cell west of the principal.
    Assert.Equal(pos.AddCopy(-1, 0, 0), authored.NestCell(pos));

    Block rotated = TestBlocks.Configure(
      new BlockShear(),
      "iiex:forming-shear-w",
      2,
      ("type", "shear"),
      ("orientation", "w")
    );
    Assert.Equal(90, ((BlockShear)rotated).StructureAngle);
    Assert.NotEqual(
      authored.NestCell(pos),
      ((BlockShear)rotated).NestCell(pos)
    );
  }

  #endregion

  #region Construction

  private static JArray StageTable() =>
    DefinitionStages.Of(BlockShear.Definitions("iiex").First());

  private static string[] ShaftElements =>
    DefinitionStages.Elements(BlockShear.Definitions("iiex").First(), "shafts");

  private static (string Code, int Quantity)[] Bill(int stage) =>
    [
      .. ((JArray?)StageTable()[stage]["requireStacks"] ?? []).Select(r =>
        ((string)r["code"]!, (int)r["quantity"]!)
      ),
    ];

  private static string[] Added(int stage) =>
    [.. StageTable()[stage]["addElements"]!.Select(e => (string)e!)];

  // Fails when a stage is added or dropped, or the frame's stage is paid at the block instead of the grid recipe.
  [Fact]
  public void Three_stages_the_frame_paid_by_the_grid_recipe() {
    Assert.Equal(Stages, StageTable().Count);
    Assert.Empty(Bill(0));
    Assert.Equal(["Base"], Added(0));
  }

  // Fails when the shafts stage drops a part its drawing carries (four bearing blocks, the drive shaft with its
  // pinion, the crankshaft with its spur), pays another count of one, or stops drawing both ports' lip halves.
  [Fact]
  public void The_shafts_stage_pays_what_the_shaft_group_draws() {
    Assert.Equal(
      [
        ("iiex:bearing-plain", 4),
        ("iiex:mpenergy-shaft-main-ns", 1),
        ("iiex:turnedrod-iron", 1),
        ("iiex:spurgear", 1),
        ("iiex:pinion", 1),
        ("iiex:bolt", BoltBundles.Of(BlockShear.ShaftBolts)),
      ],
      Bill(1)
    );
    Assert.Equal(
      [
        "ShaftGroup/DriveBearingN",
        "ShaftGroup/DriveBearingS",
        "ShaftGroup/CrankBearingN",
        "ShaftGroup/CrankBearingS",
      ],
      Added(1).Where(e => e.Contains("Bearing"))
    );
    Assert.Equal(4, Added(1).Count(e => e.Contains("Lip")));
  }

  // Fails when a port picks a lip half with no main shaft blocktype to read its face from, instead of keeping both.
  [Fact]
  public void With_no_main_shaft_registered_a_port_keeps_both_halves() {
    using TestWorld world = PortLips.World(
      BlockShear.Definitions("iiex"),
      shafts: false
    );
    string[] staged = PortLips.Staged(ShaftElements);

    Assert.Equal(
      staged,
      UndrawnLips.Shown(
        PortLips.Block(world, "iiex:forming-shear-n"),
        world.World,
        staged
      )
    );
  }

  // Fails when a port stops showing the lip half its world face picks: placed either way the drawing's north port
  // draws LipS and its south port LipN, and turned 180 each draws the other.
  [Theory]
  [InlineData("n", false, "LipS", "LipN")]
  [InlineData("w", false, "LipS", "LipN")]
  [InlineData("n", true, "LipN", "LipS")]
  [InlineData("w", true, "LipN", "LipS")]
  public void A_port_shows_the_lip_half_its_world_face_picks(
    string orientation,
    bool turned,
    string north,
    string south
  ) {
    using TestWorld world = PortLips.World(BlockShear.Definitions("iiex"));
    Block block = PortLips.Block(world, "iiex:forming-shear-" + orientation);
    string[] shown = UndrawnLips.Shown(
      turned ? PortLips.Turned(block) : block,
      world.World,
      PortLips.Staged(ShaftElements)
    )!;

    Assert.Contains($"ShaftGroup/Shaft/CouplingN{north}/*", shown);
    Assert.Contains($"ShaftGroup/Shaft/CouplingS{south}/*", shown);
    Assert.Contains("ShaftGroup/Shaft/CouplingNJoint/*", shown);
    Assert.Contains("ShaftGroup/Shaft/CouplingSJoint/*", shown);
    Assert.Equal(ShaftElements.Length - 2, shown.Length);
  }

  // Fails when the cutter stage takes another count of rods or bolt bundles or adds the cutter before the shafts.
  [Fact]
  public void The_cutter_stage_pays_two_rods_and_a_bundle() {
    Assert.Equal([("game:rod-iron", 2), ("iiex:bolt", 1)], Bill(2));
    Assert.Equal(1, BoltBundles.Of(BlockShear.CutterBolts));
    Assert.Equal(1, BoltBundles.Of(BlockShear.ShaftBolts));
    Assert.Equal(["CutterGroup"], Added(2));
  }

  // The element names the stages up to `stage` reveal, each group with its whole subtree.
  private static HashSet<string> Drawn(int stage) {
    JArray elements = (JArray)
      JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            "forming",
            "shear.json"
          )
        )
      )["elements"]!;
    var names = new HashSet<string>();
    void Walk(JToken e) {
      names.Add((string)e["name"]!);
      foreach (JToken child in (JArray?)e["children"] ?? [])
        Walk(child);
    }
    foreach (
      string group in Enumerable
        .Range(0, stage + 1)
        .SelectMany(Added)
        .Select(Top)
        .Distinct()
    )
      Walk(elements.Single(e => (string)e["name"]! == group));
    return names;
  }

  // The top-level group a stage path lies in.
  private static string Top(string path) => path.Split('/')[0];

  private static readonly string[] BearingGroups =
  [
    "DriveBearingN",
    "DriveBearingS",
    "CrankBearingN",
    "CrankBearingS",
  ];

  // Fails when the frame's stage draws a bearing block, or the shafts stage that pays the four bearings draws fewer
  // than the four with their crank bushes.
  [Fact]
  public void The_bearings_are_drawn_at_the_stage_that_pays_them() {
    HashSet<string> frame = Drawn(0);
    HashSet<string> shafts = Drawn(1);

    Assert.Empty(
      frame.Where(n => n.Contains("Bearing") || n.StartsWith("CrankBush"))
    );
    foreach (string name in BearingGroups.Concat(["CrankBushN", "CrankBushS"]))
      Assert.Contains(name, shafts);
    Assert.Equal(4, shafts.Count(n => n.Contains("Bearing")));
  }

  // Fails when a stage adds a group the runtime shape does not have, or the shape gains a group no stage adds.
  [Fact]
  public void The_stages_add_the_groups_of_the_runtime_shape() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "forming",
      "shear.json"
    );
    string[] groups =
    [
      .. JObject.Parse(File.ReadAllText(path))["elements"]!.Select(e =>
        (string)e["name"]!
      ),
    ];
    string[] added =
    [
      .. Enumerable.Range(0, Stages).SelectMany(Added).Select(Top).Distinct(),
    ];

    Assert.Equal(groups.Order(), added.Order());
  }

  // Fails when a shear short of its last stage takes stock.
  [Fact]
  public void A_shear_short_of_its_last_stage_takes_no_stock() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    PlantRcc(shear, Stages - 2);

    ShearDecision decision = shear.TryCrop(Stock(world));

    Assert.False(decision.Accepted);
    Assert.False(shear.IsStroking);
  }

  // Fails when a shear short of its last stage takes blades.
  [Fact]
  public void A_shear_short_of_its_last_stage_takes_no_blades() {
    (TestWorld world, BlockEntityShear shear, _) = Shear(completed: Stages - 2);

    Assert.False(shear.TryFitBlades(Blades(world, 1), out _));
    Assert.False(shear.HasBlades);
  }

  // Fails when a shear short of its last stage loads the run with its standing torque.
  [Fact]
  public void A_shear_short_of_its_last_stage_adds_no_standing_torque() {
    (_, BlockEntityShear shear, _) = Shear(completed: Stages - 2);

    Assert.Equal(0f, shear.StandingNm);
  }

  #endregion

  #region Tooling

  [Fact]
  public void Blades_fit_and_swap_out_what_was_there() {
    (TestWorld world, BlockEntityShear shear, _) = Shear();
    Assert.False(shear.HasBlades);
    Assert.Equal(-1, shear.BladeTier);

    Assert.True(shear.TryFitBlades(Blades(world, 1), out ItemStack? none));
    Assert.Null(none);
    Assert.Equal(1, shear.BladeTier);

    Assert.True(shear.TryFitBlades(Blades(world, 2), out ItemStack? previous));
    Assert.Equal(2, shear.BladeTier);
    Assert.Equal(1, MachineTool.TierOf(previous));
  }

  [Fact]
  public void Anything_that_is_not_tooling_is_refused() {
    (TestWorld world, BlockEntityShear shear, _) = Shear();

    Assert.False(shear.TryFitBlades(Stock(world), out _));
    Assert.False(shear.HasBlades);
  }

  // Fails when a machine tool of another kind fits the nest as blades (mutant: TryFitBlades checks IsTool alone).
  [Fact]
  public void A_machine_cutter_is_refused_as_blades() {
    (TestWorld world, BlockEntityShear shear, _) = Shear();
    Item cutter = world.RegisterItem("iiex:machinecutter-iron");
    cutter.Attributes = new Vintagestory.API.Datastructures.JsonObject(
      Newtonsoft.Json.Linq.JToken.Parse(
        """{ "machinetool": { "schema": 2, "tier": 1, "kind": "cutter" } }"""
      )
    );

    Assert.False(shear.TryFitBlades(new ItemStack(cutter), out _));
    Assert.False(shear.HasBlades);
  }

  #endregion

  #region The stroke

  [Fact]
  public void A_crop_yields_one_product_and_the_remainder_with_one_more_tallied() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      Registry(count: 4)
    );
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);

    ShearDecision decision = shear.TryCrop(Stock(world));
    Assert.True(decision.Accepted);

    Advance(shear, seconds: 14f);

    // Remainder stays stock at the same stage: crop, not convert.
    Assert.Equal(2, world.Drops.Count);
    ItemStack product = world.Drops.Single(d =>
      d.Collectible.Code.ToShortString() == ProductCode
    );
    Assert.Equal(1, product.StackSize);

    ItemStack remainder = world.Drops.Single(d =>
      d.Collectible.Code.ToShortString() == StockCode
    );
    WorkPiece? piece = WorkPiece.FromStack(remainder);
    Assert.NotNull(piece);
    Assert.Equal(1, piece.Cropped);
    Assert.Equal(1.0f, piece.Thickness);
  }

  [Fact]
  public void A_worked_out_piece_is_refused_rather_than_cut_again() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      Registry(count: 2)
    );
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);

    ShearDecision decision = shear.TryCrop(Stock(world, cropped: 2));

    Assert.Equal(ShearVerdict.Spent, decision.Verdict);
    Assert.False(shear.IsStroking);
  }

  [Fact]
  public void A_run_at_rest_holds_the_stroke() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    shear.TryCrop(Stock(world));
    Advance(shear, seconds: 2f);
    float held = shear.Remaining;

    Stopped(world, pos);
    Advance(shear, seconds: 10f);

    // Held, not lost: the stroke resumes when the run does.
    Assert.True(shear.IsStroking);
    Assert.Equal(held, shear.Remaining);
    Assert.Empty(world.Drops);
  }

  [Fact]
  public void A_wrench_frees_a_held_piece_with_its_tally_untouched() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    shear.TryCrop(Stock(world, cropped: 1));

    ItemStack? freed = shear.ReleaseStuckPiece();

    Assert.NotNull(freed);
    Assert.False(shear.IsStroking);
    // Uncommitted crop: the piece keeps the tally it went in with.
    Assert.Equal(1, WorkPiece.FromStack(freed)!.Cropped);
  }

  #endregion

  #region Drive

  // Fails when a crop declared on a game-domain item is looked up under the item's short code.
  [Fact]
  public void A_whole_item_job_on_a_game_item_is_found_by_its_full_code() {
    JobRegistry jobs = Holding("game:metalplate-iron", "iiex:nailplate", 2);
    (TestWorld world, BlockEntityShear shear, _) = Shear(jobs);
    var plate = new ItemStack(world.RegisterItem("game:metalplate-iron"));

    Assert.Equal("iiex:nailplate", shear.JobFor(plate)?.Output);
  }

  // Fails when a stroke asks the run for drive before it starts.
  [Fact]
  public void A_stroke_starts_on_a_turning_run_whatever_its_load() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      Registry(minTorque: 500f)
    );
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos, speed: 2f, torque: 0.25f);

    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    Assert.True(shear.IsStroking);
  }

  // Fails when the shear's port is not on the mpshaft run, or its principal reads a share of the load and standing
  // torque (mutant: both divided by 2 again).
  [Fact]
  public void Shear_turns_on_the_main_port() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      Registry(minTorque: 0.2f)
    );
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos, speed: 2f, torque: 1f);

    Assert.Equal("mpshaft", world.NetworkAt(pos)!.NetworkType);
    Assert.Equal(2f, MpRun.Read(world.Networks, NodeKey.Centre(pos)).SpeedRadS);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    IntoCut(shear, speed: 2f);
    float arc = StrokeCut.Arc(
      1f,
      BlockEntityShear.BladeTravelVx,
      BlockEntityShear.CrankRatio
    );
    Assert.Equal(
      IiexValues.ShearHotStrength * IiexValues.ShearColdMultiplier / arc,
      shear.LoadTorque(2f),
      1
    );
    Assert.Equal(IiexValues.ShearStandingNm, shear.StandingNm);
  }

  [Fact]
  public void A_press_at_rest_is_taken_and_strokes_when_the_run_turns() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    shear.TryFitBlades(Blades(world, 1), out _);
    Stopped(world, pos);

    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    Advance(shear, seconds: 5f);
    Assert.Equal(
      BlockEntityShear.CrankRatio * (ShearCrank.CloseRad - shear.Crank),
      shear.Remaining,
      3
    );
    float held = shear.Remaining;

    Turning(world, pos);
    Advance(shear, seconds: 2f);
    Assert.True(shear.Remaining < held);
  }

  [Fact]
  public void The_load_is_on_only_in_the_cut() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      Registry(minTorque: 0.2f)
    );
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos, speed: 2f, torque: 1f);
    shear.TryCrop(Stock(world));

    Assert.Equal(0f, shear.LoadTorque(2f));
    IntoCut(shear, speed: 2f);
    Assert.True(shear.LoadTorque(2f) > 0f);
    Advance(shear, seconds: 1.5f);
    Assert.Equal(0f, shear.LoadTorque(2f));
  }

  // Fails when the cut's share is taken from the signed speed: a backward run at a tick that only starts into the cut
  // charges the cut's in-cut flag, nothing here, not the share the same speed forward charges.
  [Fact]
  public void A_backward_run_charges_the_cut_a_forward_one_does() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      Registry(minTorque: 0.2f)
    );
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos, speed: 2f, torque: 1f);
    shear.TryCrop(Stock(world));
    for (
      int tick = 0;
      tick < 240 && shear.IsStroking && shear.LoadTorque(2f) == 0f;
      tick++
    )
      Roll(shear, 0.05f);

    float forward = shear.LoadTorque(2f);

    Assert.True(forward > 0f);
    Assert.Equal(0f, shear.LoadTorque(0f));
    Assert.Equal(forward, shear.LoadTorque(-2f), 3);
  }

  // Fails when a run at rest sheds the load of a cut it stopped in.
  [Fact]
  public void A_stroke_stopped_in_the_cut_holds_its_load() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      Registry(minTorque: 0.2f)
    );
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos, speed: 2f, torque: 1f);
    shear.TryCrop(Stock(world));

    Assert.Equal(0f, shear.LoadTorque(0f));
    IntoCut(shear, speed: 2f);
    float turning = shear.LoadTorque(2f);

    Assert.True(turning > 0f);
    Assert.Equal(turning, shear.LoadTorque(0f), 3);
  }

  [Fact]
  public void The_held_stroke_says_so() {
    string info = StalledWith(beltSlips: false, tempC: 1300f);

    Assert.Contains("stroke-held", info);
    Assert.DoesNotContain("shear-held-cold", info);
    Assert.DoesNotContain("stroke-held-belt", info);
  }

  // Fails when a stalled shear on a slipping belt names the heat or no cause (mutant: StalledLine ignores the belt
  // flag), whether the piece is hot or cold.
  [Theory]
  [InlineData(1300f)]
  [InlineData(20f)]
  public void A_stalled_shear_on_a_slipping_belt_names_the_belt(float tempC) {
    string info = StalledWith(beltSlips: true, tempC);

    Assert.Contains("stroke-held-belt", info);
    Assert.DoesNotContain("shear-held-cold", info);
  }

  // Fails when a stalled cold piece on a holding belt gets the plain stall line (mutant: StalledLine ignores the
  // piece's heat).
  [Fact]
  public void A_stalled_cold_piece_is_named_cold() {
    string info = StalledWith(beltSlips: false, tempC: 20f);

    Assert.Contains("shear-held-cold", info);
    Assert.DoesNotContain("stroke-held-belt", info);
  }

  // Fails when a stalled cold piece no heater takes is told to heat it (mutant: StalledLine skips the heater's
  // refusal), or one a heater takes is not (mutant: the refusal test inverted).
  [Theory]
  [InlineData(1.0f, "shear-held-cold")]
  [InlineData(0.5f, "shear-held-cold-noheater")]
  public void A_stalled_cold_piece_names_the_flywheel_when_no_heater_takes_it(
    float thickness,
    string line
  ) {
    HollowFireLayout.Refusal expected =
      thickness < 1f
        ? HollowFireLayout.Refusal.TooLong
        : HollowFireLayout.Refusal.None;
    Assert.Equal(
      expected,
      HollowFireLayout.Admit(
        new WorkPiece(Tests.Stock.Pile2, thickness, 0f, "grooved", 0)
      )
    );

    string info = StalledWith(false, 20f, thickness);

    Assert.Contains(
      "iiex:" + line,
      info.Split(['\r', '\n'], System.StringSplitOptions.RemoveEmptyEntries)
    );
  }

  // Fails when the stroking readout drops the cut's draw (mutant: the line is not appended) or the piece's heat
  // (mutant: the line is not appended).
  [Fact]
  public void A_stroke_reads_the_cut_s_draw_and_the_piece_s_heat() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    ItemStack stock = Stock(world);
    stock.Collectible.SetTemperature(world.World, stock, 900f);
    shear.TryCrop(stock);

    string info = Info(shear);

    Assert.Contains("shear-cut-draw", info);
    Assert.Contains("shear-piece-heat", info);
    Assert.DoesNotContain("shear-cut-draw", Info(Shear().Shear));
  }

  // Fails when the nest draws blades it holds none of (mutant: HiddenElements returns null) or hides fitted ones
  // (mutant: HiddenElements ignores the blades).
  [Fact]
  public void A_bare_nest_hides_the_blades_and_a_fitted_one_shows_them() {
    (TestWorld world, BlockEntityShear shear, _) = Shear();

    Assert.Equal(["CutterTop", "CutterBottom"], shear.HiddenElements());

    shear.TryFitBlades(Blades(world, 1), out _);

    Assert.Null(shear.HiddenElements());
  }

  private static string StalledWith(
    bool beltSlips,
    float tempC,
    float thickness = 1.0f
  ) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      Registry(stage: thickness)
    );
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    ItemStack stock = Stock(world, thickness: thickness);
    stock.Collectible.SetTemperature(world.World, stock, tempC);
    shear.TryCrop(stock);
    Assert.DoesNotContain("stroke-held", Info(shear));
    Stopped(world, pos);
    if (beltSlips) {
      var tree = new TreeAttribute();
      shear.ToTreeAttributes(tree);
      tree.SetBool("shearBeltSlips", true);
      shear.FromTreeAttributes(tree, world.World);
    }
    return Info(shear);
  }

  // Fails when a shear short of its last stage prints its blades line.
  [Fact]
  public void An_unfinished_shear_prints_no_blades_line_and_a_built_one_does() {
    (_, BlockEntityShear unfinished, _) = Shear(completed: Stages - 2);
    (_, BlockEntityShear built, _) = Shear();

    Assert.DoesNotContain("shear-blades", Info(unfinished));
    Assert.Contains("shear-blades-none", Info(built));
  }

  #endregion

  #region The run

  private sealed class DrivenShaft : BlockEntityCastIronShaft, IMpEnergyProducer {
    public float Drive { get; set; }

    public float DriveTorque(float speed) => Drive;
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

  private static readonly BlockPos South = new(0, 1, 1);
  private static readonly BlockPos North = new(0, 1, -1);

  private sealed class OpenShear : BlockShear {
    public bool Shape(IBlockAccessor world, BlockPos pos, BlockFacing face) =>
      ShapeConnectorAt(world, pos, face);
  }

  private static BlockShear Configured(BlockShear raw) {
    var block = (BlockShear)
      TestBlocks.Configure(
        raw,
        "iiex:forming-shear-n",
        1,
        ("type", "shear"),
        ("orientation", "n")
      );
    block.SetNetworkTypeForTest("mpshaft");
    block.ApplyOrientationForTest("n");
    return block;
  }

  private static BlockShear ShearBlock() => Configured(new BlockShear());

  // The shear on its principal between a driven shaft to the south and a free one to the north, `completed` stages
  // paid.
  private static (TestWorld World, BlockEntityShear Shear) Line(int completed) {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    var shear = new TestShear(null);
    var block = ShearBlock();
    world.Place(new BlockPos(0, 1, 0), block, shear);
    world.Place(South, ShaftBlock(), new DrivenShaft { Drive = 1000f });
    world.Place(North, ShaftBlock(), new DrivenShaft());
    shear.Behaviors.Add(Constructable(shear, completed));
    world.Initialize(shear);
    PlantRcc(shear, completed);
    foreach (BlockPos pos in new[] { new BlockPos(0, 1, 0), South, North })
      world.AddNode(pos, "mpshaft");
    return (world, shear);
  }

  private static float SpeedAt(TestWorld world, BlockPos pos) {
    var store = ((MpShaftNetwork)world.NetworkAt(pos)!).Store;
    return store.Nodes.TryGetValue(NodeKey.Centre(pos), out int node)
      ? store.NodeSpeed(node)
      : 0f;
  }

  private static void Tick(TestWorld world, int times) {
    var run = (MpShaftNetwork)world.NetworkAt(South)!;
    for (int i = 0; i < times; i++)
      run.OnTick(world.Accessor, 0.2f, world.Networks);
  }

  // Fails when a frame short of its shaft stage still joins the shafts at its two ends into one run.
  [Fact]
  public void A_frame_short_of_its_shafts_joins_no_run() {
    var (world, _) = Line(completed: 0);
    using (world) {
      Assert.NotSame(world.NetworkAt(South), world.NetworkAt(North));
    }
  }

  // Fails when a frame short of its shaft stage carries the drive through, so the far shaft turns through it.
  [Fact]
  public void A_bare_frame_turns_nothing_beyond_it() {
    var (world, _) = Line(completed: 0);
    using (world) {
      Tick(world, 150);

      Assert.True(SpeedAt(world, South) > 1f, "the driven side turns");
      Assert.Equal(0f, SpeedAt(world, North), 3);
    }
  }

  // Fails when paying the shaft stage does not rebuild the run, so the shafts stay two.
  [Fact]
  public void Paying_the_shaft_stage_joins_the_shafts() {
    var (world, shear) = Line(completed: 0);
    using (world) {
      PlantRcc(shear, 1);
      shear.MarkDirty(true);
      Tick(world, 150);

      Assert.Same(world.NetworkAt(South), world.NetworkAt(North));
      Assert.True(SpeedAt(world, North) > 1f, "the far side turns");
    }
  }

  // Fails when the frame does not answer its drawn shaft ends to a neighbour's orientation pass, so a shaft beside
  // an unbuilt frame cannot orient toward it and is turned away.
  [Fact]
  public void An_unbuilt_frame_shows_its_shaft_ends_to_a_neighbours_orientation() {
    var (world, _) = Line(completed: 0);
    using (world) {
      var open = (OpenShear)Configured(new OpenShear());
      var pos = new BlockPos(0, 1, 0);

      foreach (
        BlockFacing face in new[] { BlockFacing.NORTH, BlockFacing.SOUTH }
      ) {
        Assert.False(open.HasConnectorAt(world.Accessor, pos, face), $"{face}");
        Assert.True(open.Shape(world.Accessor, pos, face), $"{face}");
      }
    }
  }

  // Fails when the shipped footprint holds the shaft's north end or a cell with a node of its own on the run (mutant:
  // the shaft's north cell kept as a filler hosting a network member).
  [Fact]
  public void A_shaft_against_the_principals_north_face_joins_the_shears_run() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    world.RegisterBlockEntityBehaviorFactory(
      TestWorld.NetworkMemberClass,
      be => new BEBehaviorNetworkMember(be)
    );
    BlockShear block = ShearBlock();
    block.Attributes = new JsonObject(
      DefinitionLayouts.Resolved(BlockShear.Definitions("iiex").First())[
        "attributes"
      ]!
    );
    var pos = new BlockPos(0, 1, 0);
    var shear = new TestShear(null);
    world.Place(pos, block, shear);
    world.Initialize(shear);
    PlantRcc(shear, Stages - 1);
    world.AddNode(pos, "mpshaft");
    List<FillerCell> cells = StructureFillers.FootprintCells(
      block,
      pos,
      block.StructureAngle
    );
    foreach (FillerCell cell in cells)
      world.PlaceFiller(cell.Pos, cell.Behaviors, principal: pos);
    BlockPos shaft = pos.AddCopy(0, 0, -1);

    Assert.DoesNotContain(cells, c => c.Pos.Equals(shaft));
    world.PlaceNode(shaft, "mpshaft", "ns");

    Assert.Same(world.NetworkAt(pos), world.NetworkAt(shaft));
    Assert.Equal(2, world.NetworkAt(pos)!.Nodes.Count);
  }

  // Fails when Initialize does not rebuild the run for a shaft stage already paid, so shafts loaded before the
  // shear stay two.
  [Fact]
  public void A_shear_loaded_with_its_shafts_fitted_joins_the_run() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    world.Place(South, ShaftBlock(), new DrivenShaft { Drive = 1000f });
    world.Place(North, ShaftBlock(), new DrivenShaft());
    world.AddNode(South, "mpshaft");
    world.AddNode(North, "mpshaft");
    using (world) {
      Assert.NotSame(world.NetworkAt(South), world.NetworkAt(North));

      var shear = new TestShear(null);
      world.Place(new BlockPos(0, 1, 0), ShearBlock(), shear);
      shear.Behaviors.Add(new LateRcc(shear, 1));
      world.Initialize(shear);

      Assert.Same(world.NetworkAt(South), world.NetworkAt(North));
    }
  }

  #endregion

  #region Routing of a click

  private sealed class Recorder(Block block) : BlockBehavior(block) {
    public int Starts;
    public int Steps;
    public int Stops;

    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel,
      ref EnumHandling handling
    ) {
      Starts++;
      handling = EnumHandling.PreventDefault;
      return true;
    }

    public override bool OnBlockInteractStep(
      float secondsUsed,
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel,
      ref EnumHandling handling
    ) {
      Steps++;
      handling = EnumHandling.PreventDefault;
      return true;
    }

    public override int GetPlacedBlockInteractionHelpCount(
      IWorldAccessor world,
      BlockSelection selection,
      IPlayer forPlayer,
      ref EnumHandling handling
    ) => 1;

    public override WorldInteraction[] GetPlacedBlockInteractionHelp(
      IWorldAccessor world,
      BlockSelection selection,
      IPlayer forPlayer,
      ref EnumHandling handling
    ) => [new WorldInteraction { ActionLangCode = "construction-help" }];

    public override void OnBlockInteractStop(
      float secondsUsed,
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel,
      ref EnumHandling handling
    ) {
      Stops++;
      handling = EnumHandling.PreventDefault;
    }
  }

  // The shear with the construction's place held by a recorder, and the player holding a wrench.
  private static (
    TestWorld World,
    BlockPos Pos,
    BlockShear Block,
    Recorder Construction,
    TestPlayer Player
  ) Clicked(int completed) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      completed: completed
    );
    shear.Behaviors.Add(Constructable(shear, completed));
    var block = (BlockShear)world.GetBlock(pos);
    var recorder = new Recorder(block);
    block.BlockBehaviors = [recorder];
    block.CollectibleBehaviors = [recorder];
    TestPlayer player = world.Player();
    player.Hold(new ItemStack(world.RegisterItem("game:wrench-iron")));
    return (world, pos, block, recorder, player);
  }

  // Fails when a click on a filler of an unbuilt shear reaches the crop and never the construction, which is what
  // removing the IsConstructed gate of Work does to a wrench click on the nest.
  [Fact]
  public void An_unbuilt_shears_filler_click_goes_to_the_construction() {
    var (world, pos, block, construction, player) = Clicked(Stages - 2);

    Assert.True(
      ((IFillerInteractionTarget)block).OnFillerInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = pos },
        block.NestCell(pos)
      )
    );

    Assert.Equal(1, construction.Starts);
  }

  // Fails when a built shear hands a click on its filler to the construction.
  [Fact]
  public void A_built_shears_filler_click_never_reaches_the_construction() {
    var (world, pos, block, construction, player) = Clicked(Stages - 1);

    ((IFillerInteractionTarget)block).OnFillerInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = pos },
      pos.AddCopy(1, 0, 0)
    );

    Assert.Equal(0, construction.Starts);
  }

  // Fails when the hold of a click on a built shear's filler goes to the construction, or an unbuilt one's does not.
  [Fact]
  public void The_hold_goes_to_the_construction_only_while_unbuilt() {
    var (world, pos, block, construction, player) = Clicked(Stages - 2);
    var sel = new BlockSelection { Position = pos };

    Assert.True(
      block.OnFillerInteractStep(0.5f, world.World, player.Player, sel, pos)
    );
    block.OnFillerInteractStop(1f, world.World, player.Player, sel, pos);
    Assert.Equal((1, 1), (construction.Steps, construction.Stops));

    var (builtWorld, builtPos, builtBlock, built, builtPlayer) = Clicked(
      Stages - 1
    );
    var builtSel = new BlockSelection { Position = builtPos };
    Assert.False(
      builtBlock.OnFillerInteractStep(
        0.5f,
        builtWorld.World,
        builtPlayer.Player,
        builtSel,
        builtPos
      )
    );
    builtBlock.OnFillerInteractStop(
      1f,
      builtWorld.World,
      builtPlayer.Player,
      builtSel,
      builtPos
    );
    Assert.Equal((0, 0), (built.Steps, built.Stops));
  }

  // Fails when a filler of an unbuilt shear shows no help, or a built shear's filler away from the nest shows the
  // construction's.
  [Fact]
  public void An_unbuilt_shears_fillers_show_the_next_stages_help() {
    var (world, pos, block, _, player) = Clicked(Stages - 2);
    var sel = new BlockSelection { Position = pos };
    BlockPos filler = pos.AddCopy(1, 0, 0);

    Assert.Equal(
      "construction-help",
      Assert
        .Single(
          block.GetFillerInteractionHelp(
            world.World,
            sel,
            player.Player,
            filler
          )
        )
        .ActionLangCode
    );

    var (builtWorld, builtPos, builtBlock, _, builtPlayer) = Clicked(
      Stages - 1
    );
    Assert.Equal(
      ["iiex:shear-help-needblades"],
      builtBlock
        .GetFillerInteractionHelp(
          builtWorld.World,
          new BlockSelection { Position = builtPos },
          builtPlayer.Player,
          builtPos.AddCopy(1, 0, 0)
        )
        .Select(l => l.ActionLangCode)
    );
  }

  private static string[] HelpAt(
    TestWorld world,
    BlockPos pos,
    BlockPos cell,
    ItemStack? held = null
  ) {
    TestPlayer player = world.Player();
    if (held != null)
      player.Hold(held);
    return
    [
      .. ((BlockShear)world.GetBlock(pos))
        .GetFillerInteractionHelp(
          world.World,
          new BlockSelection { Position = pos },
          player.Player,
          cell
        )
        .Select(l => l.ActionLangCode),
    ];
  }

  // Fails when the take-blades line shows with no blades fitted, or the crop line shows off the cells under the
  // blade.
  [Fact]
  public void The_take_blades_line_shows_only_with_blades_fitted() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    BlockPos nest = ((BlockShear)world.GetBlock(pos)).NestCell(pos);

    Assert.Equal(
      ["iiex:shear-help-crop", "iiex:shear-help-needblades"],
      HelpAt(world, pos, nest)
    );
    Assert.Equal(
      ["iiex:shear-help-needblades"],
      HelpAt(world, pos, pos.AddCopy(1, 0, 0))
    );

    shear.TryFitBlades(Blades(world, 1), out _);

    Assert.Equal(
      ["iiex:shear-help-crop", "iiex:shear-help-takeblades"],
      HelpAt(world, pos, nest)
    );
  }

  // Fails when the fit line shows with no blades in hand (mutant: the line added whatever is held), is missing with a set in hand
  // over a shear that has blades (mutant: the held test dropped for the fitted one), or the lacking line shows once blades are fitted.
  [Fact]
  public void The_fit_line_shows_only_with_blades_in_hand() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    BlockPos nest = ((BlockShear)world.GetBlock(pos)).NestCell(pos);

    Assert.Equal(
      ["iiex:shear-help-crop", "iiex:shear-help-fitblades"],
      HelpAt(world, pos, nest, Blades(world, 1))
    );
    Assert.DoesNotContain(
      "iiex:shear-help-fitblades",
      HelpAt(world, pos, nest, Stock(world))
    );

    shear.TryFitBlades(Blades(world, 1), out _);

    Assert.Equal(
      [
        "iiex:shear-help-crop",
        "iiex:shear-help-fitblades",
        "iiex:shear-help-takeblades",
      ],
      HelpAt(world, pos, nest, Blades(world, 2))
    );
    Assert.DoesNotContain(
      "iiex:shear-help-needblades",
      HelpAt(world, pos, nest)
    );
  }

  // Fails when the crop line shows at the nest alone (mutant: the far end left out of UnderBlade) or at a cell the
  // blade does not run over.
  [Theory]
  [InlineData("ns", -1, true)]
  [InlineData("ns", -2, true)]
  [InlineData("ns", 1, false)]
  [InlineData("we", -1, true)]
  [InlineData("we", -2, true)]
  [InlineData("we", 1, false)]
  public void The_crop_line_shows_at_every_cell_under_the_blade(
    string orientation,
    int along,
    bool shown
  ) {
    (TestWorld world, _, BlockPos pos) = Shear(
      Registry(),
      orientation: orientation
    );
    var block = (BlockShear)world.GetBlock(pos);
    BlockPos nest = block.NestCell(pos);
    BlockPos cell = new(
      pos.X + (nest.X - pos.X) * -along,
      pos.Y,
      pos.Z + (nest.Z - pos.Z) * -along,
      pos.dimension
    );

    Assert.Equal(
      shown,
      HelpAt(world, pos, cell).Contains("iiex:shear-help-crop")
    );
  }

  // Fails when a click with stock at the far end of the blade is dropped (mutant: the far end left out of
  // UnderBlade) or one at the gear cell is taken.
  [Theory]
  [InlineData("ns", -1, true)]
  [InlineData("ns", -2, true)]
  [InlineData("ns", 1, false)]
  [InlineData("we", -1, true)]
  [InlineData("we", -2, true)]
  [InlineData("we", 1, false)]
  public void Stock_is_taken_at_every_cell_under_the_blade(
    string orientation,
    int along,
    bool taken
  ) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      Registry(),
      orientation: orientation
    );
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    var block = (BlockShear)world.GetBlock(pos);
    BlockPos nest = block.NestCell(pos);
    BlockPos cell = new(
      pos.X + (nest.X - pos.X) * -along,
      pos.Y,
      pos.Z + (nest.Z - pos.Z) * -along,
      pos.dimension
    );
    TestPlayer player = world.Player();
    player.Hold(Stock(world));

    bool handled = ((IFillerInteractionTarget)block).OnFillerInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = pos },
      cell
    );

    Assert.Equal(taken, shear.IsStroking);
    Assert.Equal(taken, handled);
  }

  // Fails when the next-stroke line shows with no piece waiting, or the crop line stays while one waits, or the free
  // line is missing between strokes.
  [Fact]
  public void The_next_stroke_line_shows_only_between_strokes() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      WholeItemRegistry(2)
    );
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    BlockPos nest = ((BlockShear)world.GetBlock(pos)).NestCell(pos);
    StockForm probe = Probe(1f, 1f);
    Tests.Stock.Register(probe);
    try {
      Assert.True(shear.TryCrop(Piece(world, probe, 1f, HotC)).Accepted);
      Assert.DoesNotContain(
        "iiex:shear-help-nextstroke",
        HelpAt(world, pos, nest)
      );
      for (int tick = 0; tick < 240 && shear.IsStroking; tick++)
        Roll(shear, 0.25f);

      string[] waiting = HelpAt(world, pos, nest);

      Assert.Contains("iiex:shear-help-nextstroke", waiting);
      Assert.DoesNotContain("iiex:shear-help-crop", waiting);
      Assert.Contains("iiex:shear-help-free", waiting);
    } finally {
      Tests.Stock.Unregister(probe.Name);
    }
  }

  // Fails when the click for the next stroke is taken at the nest alone (mutant: the second-stroke test in
  // Work asks the nest cell).
  [Theory]
  [InlineData(-1, true)]
  [InlineData(-2, true)]
  [InlineData(1, false)]
  public void The_next_stroke_is_begun_from_every_cell_under_the_blade(
    int along,
    bool begun
  ) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      WholeItemRegistry(2)
    );
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    var block = (BlockShear)world.GetBlock(pos);
    BlockPos nest = block.NestCell(pos);
    BlockPos cell = new(
      pos.X + (nest.X - pos.X) * -along,
      pos.Y,
      pos.Z + (nest.Z - pos.Z) * -along,
      pos.dimension
    );
    StockForm probe = Probe(1f, 1f);
    Tests.Stock.Register(probe);
    try {
      Assert.True(shear.TryCrop(Piece(world, probe, 1f, HotC)).Accepted);
      for (int tick = 0; tick < 240 && shear.IsStroking; tick++)
        Roll(shear, 0.25f);
      Assert.True(shear.IsWaiting);
      Assert.False(shear.StrokeRuns);

      ((IFillerInteractionTarget)block).OnFillerInteractStart(
        world.World,
        world.Player().Player,
        new BlockSelection { Position = pos },
        cell
      );

      Assert.Equal(begun, shear.IsStroking);
    } finally {
      Tests.Stock.Unregister(probe.Name);
    }
  }

  // Fails when stock offered during a turning stroke is told to take the piece out, or a standing one to wait.
  [Theory]
  [InlineData(1f, "iiex-bench-midstroke")]
  [InlineData(0f, "iiex-bench-busy")]
  public void Stock_offered_under_a_stroke_is_told_what_frees_the_shear(
    float speed,
    string error
  ) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos, speed);
    var block = (BlockShear)world.GetBlock(pos);
    TestPlayer player = world.Player();
    player.Hold(Stock(world));
    var sel = new BlockSelection { Position = pos };
    ((IFillerInteractionTarget)block).OnFillerInteractStart(
      world.World,
      player.Player,
      sel,
      block.NestCell(pos)
    );
    Assert.True(shear.IsStroking);
    player.Hold(Stock(world));

    ((IFillerInteractionTarget)block).OnFillerInteractStart(
      world.World,
      player.Player,
      sel,
      block.NestCell(pos)
    );

    Assert.Equal(
      error,
      Assert
        .Single(
          player.ServerPlayer!.ReceivedCalls(),
          c => c.GetMethodInfo().Name == "SendIngameError"
        )
        .GetArguments()[0]
    );
  }

  // Fails when a refused blade click says nothing: FitBlades or TakeBlades sends no error with a piece in the shear.
  [Theory]
  [InlineData(true, 1f, "iiex-bench-midstroke")]
  [InlineData(true, 0f, "iiex-bench-busy")]
  [InlineData(false, 1f, "iiex-bench-midstroke")]
  [InlineData(false, 0f, "iiex-bench-busy")]
  public void Blades_changed_under_a_stroke_are_told_why_not(
    bool fit,
    float speed,
    string error
  ) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos, speed);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);

    Assert.Equal(error, BladeClick(world, pos, fit ? Blades(world, 2) : null));
    Assert.Equal(1, shear.BladeTier);
  }

  // Fails when taking blades from an empty nest says nothing.
  [Fact]
  public void Taking_blades_from_an_empty_nest_says_none_are_fitted() {
    (TestWorld world, BlockEntityShear _, BlockPos pos) = Shear(Registry());

    Assert.Equal("iiex-shear-nobladeset", BladeClick(world, pos, null));
  }

  // Right-clicks the nest with `held`, sneaking when it is null, and returns the one error's code.
  private static object? BladeClick(
    TestWorld world,
    BlockPos pos,
    ItemStack? held
  ) {
    var block = (BlockShear)world.GetBlock(pos);
    TestPlayer player = world.Player();
    if (held != null)
      player.Hold(held);
    player.Player.Entity.Controls.ShiftKey = held == null;

    ((IFillerInteractionTarget)block).OnFillerInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = pos },
      block.NestCell(pos)
    );

    return Assert
      .Single(
        player.ServerPlayer!.ReceivedCalls(),
        c => c.GetMethodInfo().Name == "SendIngameError"
      )
      .GetArguments()[0];
  }

  // Fails when the free line shows with no piece under the blades, or is missing while one is.
  [Fact]
  public void The_free_line_shows_only_while_stroking() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    BlockPos nest = ((BlockShear)world.GetBlock(pos)).NestCell(pos);

    Assert.DoesNotContain("iiex:shear-help-free", HelpAt(world, pos, nest));

    Assert.True(shear.TryCrop(Stock(world)).Accepted);

    Assert.Contains("iiex:shear-help-free", HelpAt(world, pos, nest));
  }

  // Fails when a refused piece is reported without its own name or without what the shear takes.
  [Fact]
  public void A_refused_piece_is_named_with_what_the_shear_takes() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    TestPlayer player = world.Player();
    var held = new ItemStack(world.GetItem(new AssetLocation(ProductCode)));
    player.Hold(held);

    ((IFillerInteractionTarget)world.GetBlock(pos)).OnFillerInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = pos },
      ((BlockShear)world.GetBlock(pos)).NestCell(pos)
    );

    object?[] args =
    [
      .. player
        .ServerPlayer!.ReceivedCalls()
        .Single(c =>
          c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
        )
        .GetArguments(),
    ];
    Assert.Equal("iiex-shear-nojob", args[0]);
    var named = Assert.IsType<object[]>(args[2]);
    Assert.Equal(held.GetName(), named[0]);
    Assert.Equal(shear.TakenNames(), named[1]);
    Assert.Contains(
      new ItemStack(world.GetItem(new AssetLocation(StockCode))).GetName(),
      (string)named[1]
    );
  }

  // Fails when the status line leaves out what the shear takes.
  [Fact]
  public void The_status_names_what_the_shear_takes() {
    (TestWorld world, BlockEntityShear shear, _) = Shear(Registry());

    Assert.Contains(
      new ItemStack(world.GetItem(new AssetLocation(StockCode))).GetName(),
      shear.TakenNames()
    );
  }

  #endregion

  #region Teardown

  [Fact]
  public void Breaking_the_shear_gives_back_the_blades_and_any_held_piece() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    shear.TryCrop(Stock(world));

    shear.OnBlockBroken();

    Assert.Contains(world.Drops, d => MachineTool.TierOf(d) == 1);
    Assert.Contains(
      world.Drops,
      d => d.Collectible.Code.ToShortString() == StockCode
    );
  }

  #endregion

  #region Helpers

  internal static void Turning(
    TestWorld world,
    BlockPos pos,
    float speed = 1f,
    float torque = 100f,
    double angle = 0d
  ) => MpRunSeed.Turn(world, pos, speed, torque * 1000f, angle: angle);

  private static void Stopped(TestWorld world, BlockPos pos) =>
    Turning(world, pos, speed: 0f, torque: 0f);

  private static string Info(BlockEntityShear shear) {
    var info = new System.Text.StringBuilder();
    shear.AppendStatus(info);
    return info.ToString();
  }

  // Runs the stroke on to the middle of its cut, which ends at the close the stroke ends on.
  private static void IntoCut(BlockEntityShear shear, float speed) {
    float arc = StrokeCut.Arc(
      1f,
      BlockEntityShear.BladeTravelVx,
      BlockEntityShear.CrankRatio
    );
    Advance(shear, (shear.Remaining - arc / 2f) / speed);
  }

  // Steps in 250 ms increments, matching the production clock.
  private static void Advance(BlockEntityShear shear, float seconds) {
    for (float t = 0; t < seconds; t += 0.25f)
      Roll(shear, 0.25f);
  }

  // One tick as the game runs it: the run's node turns by its speed, then the shear's stroke advances.
  internal static void Roll(BlockEntityShear shear, float dt) {
    (TestWorld world, BlockPos pos) = Runs.TryGetValue(shear, out var run)
      ? (run.Item1, run.Item2)
      : throw new System.InvalidOperationException("Not a shear of Shear().");
    MpRunReading now = MpRun.Read(world.Networks, NodeKey.Centre(pos));
    MpRunSeed.Turn(
      world,
      pos,
      now.SpeedRadS,
      100_000f,
      angle: now.AngleRad + now.SpeedRadS * dt
    );
    shear.AdvanceStroke(dt);
  }

  #endregion

  // Fails when the shear crops a square the heading machine began (mutant: the RefusePartWorked call dropped from
  // Crop). The unmarked square is the control: it is cut.
  [Theory]
  [InlineData(2)]
  [InlineData(0)]
  public void A_part_worked_square_is_not_cropped(int strokes) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      Holding("iiex:stock-smallsquare", ProductCode, 2, 0.5f, "grooved")
    );
    world.RegisterItem("iiex:stock-smallsquare");
    BenchDies.Register(world);
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    var block = (BlockShear)world.GetBlock(pos);
    var square = new ItemStack(
      world.World.GetItem(new AssetLocation("iiex:stock-smallsquare"))
    );
    new WorkPiece(
      Tests.Stock.SmallSquare,
      Tests.Stock.SmallSquare.BaseThickness,
      0f,
      "grooved"
    ).ToStack(square);
    square.Collectible.SetTemperature(world.World, square, HotC);
    if (strokes > 0)
      square.Attributes.SetInt(
        BlockEntityFastenerBench.StrokesDoneKey,
        strokes
      );
    TestPlayer player = world.Player();
    player.Hold(square);

    ((IFillerInteractionTarget)block).OnFillerInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = pos },
      block.NestCell(pos)
    );

    Assert.Equal(strokes == 0, shear.IsStroking);
    Assert.Equal(strokes == 0, player.ActiveSlot.Empty);
    player
      .ServerPlayer!.Received(strokes > 0 ? 1 : 0)
      .SendIngameError("iiex-partworked-riveter");
  }

  // Fails when a crop takes the whole stack from the hand (mutant: TakeOut(1) in BlockShear.Crop replaced by the stack's size).
  [Fact]
  public void A_crop_takes_one_stock_piece_from_a_stack() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    var block = (BlockShear)world.GetBlock(pos);
    TestPlayer player = world.Player();
    ItemStack stack = Stock(world);
    stack.StackSize = 3;
    player.Hold(stack);

    ((IFillerInteractionTarget)block).OnFillerInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = pos },
      block.NestCell(pos)
    );

    Assert.True(shear.IsStroking);
    Assert.Equal(2, player.ActiveSlot.Itemstack!.StackSize);
  }
}
