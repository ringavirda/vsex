using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Machines;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using IronIndustryExpanded.Recipes;
using IronIndustryExpanded.Recipes.Grid;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lathe's frame recipe and its four stages, and what an unbuilt lathe refuses.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheConstructionTests : IClassFixture<IiexWorld> {
  internal const int Stages = 5;

  private const string Blank = "test:blank";
  private const string Turned = "test:turned";

  private readonly IiexWorld _shared;
  private readonly TestWorld _world;

  public LatheConstructionTests(IiexWorld shared) {
    _shared = shared;
    _world = shared.World;
    _world.Calendar.SpeedOfTime.Returns(60f);
    _world.Calendar.CalendarSpeedMul.Returns(0.5f);
    _world.RegisterItem(Blank);
    _world.RegisterItem(Turned);
    Item cutter = _world.RegisterItem("test:cutter");
    cutter.Durability = 3;
    cutter.Attributes = new Vintagestory.API.Datastructures.JsonObject(
      JObject.FromObject(MachineTool.Tier(2, "cutter", null, 1))
    );
  }

  /// <summary>Gives the lathe's animator a construction with <paramref name="completed"/> stages paid.</summary>
  internal static void Plant(BlockEntityLathe lathe, int completed) =>
    RccFake.Plant(lathe, completed, Stages);

  private static JArray StageTable() =>
    DefinitionStages.Of(BlockLathe.Definitions("iiex").First());

  private static (string Code, int Quantity)[] Bill(int stage) =>
    [
      .. ((JArray?)StageTable()[stage]["requireStacks"] ?? []).Select(r =>
        ((string)r["code"]!, (int)r["quantity"]!)
      ),
    ];

  private static string[] Added(int stage) =>
    [.. StageTable()[stage]["addElements"]!.Select(e => (string)e!)];

  private static JArray Frame() =>
    (JArray)
      FormingRecipeDefinitions
        .Definitions("iiex")
        .Single(d => d.Code == "lathe")
        .ToJson();

  private static JsonArray Steps(string recipe) =>
    JsonNode.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "config",
          "craftsequences",
          "workbench.json"
        )
      )
    )!["sequences"]!
      .AsArray()
      .Single(s => (string)s!["recipe"]! == recipe)!["steps"]!.AsArray();

  // Fails when the frame takes another count of soles (five for the six the bed stands on) or of bed sections, drops a
  // casting or the bolts, loses the diagram, or makes another block.
  [Fact]
  public void Lathe_frame_takes_its_diagram_and_castings() {
    JToken form = Assert.Single(Frame());
    JToken ingredients = form["ingredients"]!;

    Assert.Equal("SBWT_", (string)form["ingredientPattern"]!);
    Assert.Equal(
      [
        ("iiex:castsoleplate-half", 6),
        ("iiex:lathe-bedsection", 5),
        ("iiex:lathe-headstock", 1),
        ("iiex:bolt", 3),
      ],
      "SBWT".Select(c =>
        (
          (string)ingredients[c.ToString()]!["code"]!,
          (int)ingredients[c.ToString()]!["quantity"]!
        )
      )
    );
    Assert.Equal("iiex:diagram-lathe", (string)form["attributes"]!["diagram"]!);
    Assert.False((bool)form["attributes"]![RecipeDiagram.ConsumeAttribute]!);
    Assert.Equal("iiex:forming-lathe-n", (string)form["output"]!["code"]!);
  }

  // Fails when a step is added to the frame's bench sequence, or the two run the other way round.
  [Fact]
  public void Frame_steps_are_wrench_then_scraper() {
    Assert.Equal(
      ["game:wrench-*", "iiex:scraper-*"],
      Steps("iiex:lathe (from diagram)").Select(s => (string)s!["tool"]!)
    );
  }

  // Fails when the frame is paid on the block rather than at the bench, or a stage is added or dropped.
  [Fact]
  public void The_frame_is_stage_one_and_four_stages_follow() {
    Assert.Equal(Stages, StageTable().Count);
    Assert.Empty(Bill(0));
    Assert.Equal(["Base"], Added(0));
  }

  // Fails when the spindle stage drops the set, a casting, the spindle's pinion or the drawn wrought stock, or pays
  // another count of one.
  [Fact]
  public void Stage_2_pays_the_spindle_set() {
    Assert.Equal(
      [
        ("iiex:assembly-lathespindle", 1),
        ("iiex:lathe-faceplate", 1),
        ("iiex:lathe-poppet", 1),
        ("iiex:pinion", 1),
        ("game:metalplate-iron", 1),
        ("game:rod-iron", 7),
        ("iiex:bolt", 1),
      ],
      Bill(1)
    );
    Assert.Equal(["SpindleGroup"], Added(1));
  }

  // Fails when the gear stage drops the drive shaft, the back shaft, a gear or the shaft key, or pays a coupling box.
  [Fact]
  public void Stage_3_pays_the_drive_and_back_shafts() {
    Assert.Equal(
      [
        ("iiex:mpenergy-shaft-main-ns", 1),
        ("iiex:turnedrod-iron", 1),
        ("iiex:pinion", 2),
        ("iiex:spurgear", 1),
        ("iiex:shaftkey", 1),
      ],
      Bill(2)
    );
    Assert.Equal(["GearGroup"], Added(2));
  }

  // Fails when the turret castings stage pays a worked swing plate for the cast one, drops a feed screw of the seven
  // the drawing carries, a change wheel or the bolts of its nuts, or takes a forged part, a plate or a rod.
  [Fact]
  public void Stage_4_pays_the_turret_castings_screws_and_pinions() {
    Assert.Equal(
      [
        ("iiex:lathe-saddle", 1),
        ("iiex:lathe-crossslide", 1),
        ("iiex:lathe-brackets", 1),
        ("iiex:feedscrew", 7),
        ("iiex:pinion", 3),
        ("iiex:bolt", 1),
      ],
      Bill(3)
    );
  }

  // Fails when the forged stage loses a plate, a rod, a rack bar, a crank handle or the lever, or pays a fastener
  // its elements do not draw.
  [Fact]
  public void Stage_5_pays_the_forged_parts() {
    Assert.Equal(
      [
        ("game:metalplate-iron", 3),
        ("game:rod-iron", 9),
        ("iiex:rackbar", 5),
        ("iiex:crankhandle", 2),
        ("iiex:lever", 1),
      ],
      Bill(4)
    );
  }

  // Fails when a forged element is drawn with the castings, a cast element waits for the forged stage, or a turret
  // element is drawn twice or never.
  [Fact]
  public void The_forged_turret_elements_draw_only_in_stage_5() {
    string[] forged =
    [
      "TurretGroup/Rack",
      "TurretGroup/Turret/SaddleGuideW/TurretTop/ToolBox",
      "TurretGroup/Turret/SaddleGuideW/TurretTop/CutterRod",
      "TurretGroup/Turret/SaddleGuideW/TurretTop/TopScrewBoss/HandleTop/TopCrank",
      "TurretGroup/Turret/Apron/NutLever",
      "TurretGroup/Turret/Apron/Handle/CrankShaft",
      "TurretGroup/Turret/Apron/Handle/HandleStub",
      "TurretGroup/Turret/Apron/Handle/HandleCrank",
    ];
    Assert.Equal(forged.Order(), Added(4).Order());
    Assert.Empty(Added(3).Intersect(forged));
    Assert.All(Added(3), e => Assert.StartsWith("TurretGroup/", e));
    Assert.Contains("TurretGroup/SwingPlate", Added(3));
    Assert.Contains("TurretGroup/Turret/Apron/ApronSlab", Added(3));

    string[] shapeFaceful =
    [
      .. Faceful(TurretShape(), "TurretGroup").Where(e => e != "TurretGroup"),
    ];
    string[] drawn =
    [
      .. Added(3).Concat(Added(4)).SelectMany(e => Faceful(Subtree(e), e)),
    ];
    Assert.Equal(shapeFaceful.Order(), drawn.Order());
  }

  private static JObject TurretShape() =>
    (JObject)
      JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            "forming",
            "lathe.json"
          )
        )
      )["elements"]!.Single(e => (string)e["name"]! == "TurretGroup");

  private static JObject Subtree(string path) {
    JObject node = TurretShape();
    foreach (string name in path.Split('/').Skip(1))
      node = (JObject)node["children"]!.Single(c => (string)c["name"]! == name);
    return node;
  }

  private static IEnumerable<string> Faceful(JObject node, string path) {
    if (node["faces"] is JObject { HasValues: true })
      yield return path;
    foreach (JObject child in node["children"] ?? new JArray())
      foreach (string e in Faceful(child, $"{path}/{child["name"]}"))
        yield return e;
  }

  // Fails when a stage adds a group the runtime shape does not have, or the shape gains a group no stage adds.
  [Fact]
  public void The_stages_add_the_groups_of_the_runtime_shape() {
    string[] groups =
    [
      .. JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            "forming",
            "lathe.json"
          )
        )
      )["elements"]!.Select(e => (string)e["name"]!),
    ];
    // The chip piles are drawn by the block entity by chip count, not by a construction stage.
    string[] drawnByCount = ["ChipPile1", "ChipPile2", "ChipPile3"];
    string[] added =
    [
      .. Enumerable
        .Range(0, Stages)
        .SelectMany(Added)
        .Select(e => e.Split('/')[0])
        .Distinct(),
    ];

    Assert.Equal(groups.Order(), added.Concat(drawnByCount).Order());
  }

  private sealed class TestLathe : BlockEntityLathe {
    public readonly TestCuts JobSet = new();
    private readonly ToolJobBridge _bridge = new();

    protected override JobRegistry Jobs =>
      _bridge.Of(
        ToolJobBridge.Shipped("iiex:lathe"),
        JobSet,
        Materials,
        Api?.World
      );

    public BlockPos Drive => DriveCell;
  }

  private sealed record Stand(TestLathe Lathe, BlockPos Pos, Block Block);

  private Stand Stood(int completed) {
    BlockPos cell = _shared.Cell(6);
    var pos = new BlockPos(cell.X + 4, 0, cell.Z + 1);
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:forming-lathe-n")
    );
    var lathe = new TestLathe();
    lathe.JobSet.Contribute([
      new MachiningJob(
        "turn",
        Blank,
        Turned,
        1,
        "castiron",
        null,
        140_000_000f,
        0,
        1,
        null,
        [],
        [],
        "feed-l1"
      ),
    ]);
    block.OnBlockPlaced(_world.World, pos);
    _world.Place(pos, block, lathe);
    _world.Initialize(lathe);
    Plant(lathe, completed);
    lathe.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack = new ItemStack(
      _world.World.GetItem(new AssetLocation("test:cutter"))
    );
    return new Stand(lathe, pos, block);
  }

  private bool Start(Stand s, TestPlayer player, string control) {
    Cuboidf? rest = MovingBoxes.Carries(s.Block, control)
      ? LatheStationTests.BoxAt(s.Block, control, null)
      : null;
    return ((IFillerInteractionTarget)s.Block).OnFillerInteractStart(
      _world.World,
      player.Player,
      new BlockSelection {
        Position = s.Pos,
        SelectionBoxId = control,
        HitPosition =
          rest == null
            ? new Vec3d()
            : new Vec3d(
              (rest.X1 + rest.X2) / 32f,
              (rest.Y1 + rest.Y2) / 32f,
              (rest.Z1 + rest.Z2) / 32f
            ),
      },
      s.Pos
    );
  }

  private TestPlayer Player(string? held = null) {
    TestPlayer player = TestPlayer.Create(_world);
    player.Hold(
      held == null
        ? null
        : new ItemStack(_world.World.GetItem(new AssetLocation(held)))
    );
    return player;
  }

  // Fails when the finished lathe's construction takes a click that no control takes.
  [Fact]
  public void Built_lathe_leaves_its_own_cell_to_the_held_item() {
    Stand built = Stood(Stages - 1);
    using var rig = BuiltClickRig.Stand(built.Lathe, built.Block, Stages);
    Assert.False(Start(built, Player(Blank), null!));
  }

  // Fails when the turret's hold reaches an unbuilt lathe (the built test dropped from the turret's handler): the
  // held click is then taken and the cut runs on a frame.
  [Fact]
  public void Unbuilt_lathe_takes_no_hold() {
    Stand open = Stood(Stages - 2);
    open.Lathe.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = new(
      _world.World.GetItem(new AssetLocation(Blank))
    );
    MpRunSeed.Turn(_world, open.Lathe.Drive, 5f);

    Assert.False(Start(open, Player(), BlockLathe.TurretControl));
    Assert.False(Start(open, Player(), BlockLathe.TailstockControl));
    Assert.False(open.Lathe.IsRunning);

    Stand built = Stood(Stages - 1);
    Assert.True(Start(built, Player(), BlockLathe.TurretControl));
    Assert.True(built.Lathe.IsRunning);
  }

  // Fails when the chuck takes a piece on an unbuilt lathe (the built test dropped from the chuck's handler): the
  // piece is mounted and the tailstock slides to its pose.
  [Fact]
  public void Unbuilt_lathe_takes_no_piece() {
    Stand open = Stood(Stages - 2);

    Assert.False(Start(open, Player(Blank), BlockLathe.ChuckControl));
    Assert.Null(
      open.Lathe.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack
    );
    Assert.Equal(LathePose.Idle, open.Lathe.CurrentPose.Rest);

    Stand built = Stood(Stages - 1);
    built.Lathe.SetFor = built.Lathe.PoseKey(Blank);
    Assert.True(Start(built, Player(Blank), BlockLathe.ChuckControl));
    Assert.Equal("feed-l1", built.Lathe.CurrentPose.Rest);
  }

  // Fails when the cutter cell fits a cutter on an unbuilt lathe (the built test dropped from the cutter's handler).
  [Fact]
  public void Unbuilt_lathe_takes_no_cutter() {
    Stand open = Stood(Stages - 2);
    open.Lathe.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack = null;

    Assert.False(Start(open, Player("test:cutter"), BlockLathe.CutterControl));

    Assert.Null(
      open.Lathe.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack
    );
  }

  /// <summary>The lathe's stage costs under the cheap recipe level.</summary>
  [Collection(SharedIiex.Name)]
  public class CheapCosts(SharedIiex shared) {
    private static JArray Rcc(TestWorld world, int stage) =>
      (JArray)
        world
          .World.GetBlock(new AssetLocation("iiex:forming-lathe-n"))
          .BlockEntityBehaviors.First(b =>
            b.Name == "ExRightClickConstructable"
          )
          .properties.Token["stages"]![stage]["requireStacks"]!;

    private static int Taken(JArray stage, string code) =>
      (int)stage.Single(r => (string)r["code"]! == code)["quantity"]!;

    // Fails when the lathe has no row in the cost catalogue, so the cheap level leaves its plates and rods whole, or the cheap
    // level rounds nine rods to four rather than five.
    [Fact]
    public void Cheap_level_halves_wrought() {
      TestWorld world = shared.World;
      using var cheap = new CheapLevel(world);

      JArray spindle = Rcc(world, 1);
      Assert.Equal(1, Taken(spindle, "game:metalplate-iron"));
      Assert.Equal(4, Taken(spindle, "game:rod-iron"));
      Assert.Equal(1, Taken(spindle, "iiex:bolt"));

      JArray gears = Rcc(world, 2);
      Assert.Equal(1, Taken(gears, "iiex:shaftkey"));
      Assert.DoesNotContain(gears, r => (string)r["code"]! == "iiex:bolt");

      Assert.Equal(1, Taken(Rcc(world, 3), "iiex:bolt"));

      JArray turret = Rcc(world, 4);
      Assert.Equal(2, Taken(turret, "game:metalplate-iron"));
      Assert.Equal(5, Taken(turret, "game:rod-iron"));
      Assert.DoesNotContain(turret, r => (string)r["code"]! == "iiex:bolt");
    }
  }
}
