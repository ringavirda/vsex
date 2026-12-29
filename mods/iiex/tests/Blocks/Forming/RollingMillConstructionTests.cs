using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Machines;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using IronIndustryExpanded.Recipes;
using IronIndustryExpanded.Recipes.Grid;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The rolling mill's frame recipe and its eleven stages, and what an unbuilt mill refuses.</summary>
public class RollingMillConstructionTests {
  private const int Stages = 11;

  private static JArray StageTable() =>
    DefinitionStages.Of(BlockRollingMill.Definitions("iiex").Single());

  private static string[] Added(int stage) =>
    [.. StageTable()[stage]["addElements"]!.Select(e => (string)e!)];

  private static JToken Frame() =>
    Assert.Single(
      (JArray)
        FormingRecipeDefinitions
          .Definitions("iiex")
          .Single(d => d.Code == "rollingmill")
          .ToJson()
    );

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

  private static JObject Shape(string name) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          name + ".json"
        )
      )
    );

  private static string[] Paths(JToken elements, string prefix = "") =>
    [
      .. elements.SelectMany(e =>
      {
        string path = prefix + (string)e["name"]!;
        return new[] { path }.Concat(
          Paths(e["children"] ?? new JArray(), path + "/")
        );
      }),
    ];

  // Fails when the frame takes another count of bolts than the four the bed stands on, drops the cast bed or the
  // diagram, keeps the hammer or the spur gear of the whole-machine recipe, or makes another block.
  [Fact]
  public void Frame_takes_its_diagram_the_bed_and_four_bolts() {
    JToken form = Frame();
    JToken ingredients = form["ingredients"]!;

    Assert.Equal("BT_", (string)form["ingredientPattern"]!);
    Assert.Equal(
      [("iiex:cast-rollingmill-bed", 1), ("iiex:bolt", 1)],
      "BT".Select(c =>
        (
          (string)ingredients[c.ToString()]!["code"]!,
          (int)ingredients[c.ToString()]!["quantity"]!
        )
      )
    );
    Assert.Equal(
      "iiex:diagram-rollingmill",
      (string)form["attributes"]!["diagram"]!
    );
    Assert.False((bool)form["attributes"]![RecipeDiagram.ConsumeAttribute]!);
    Assert.Equal(
      "iiex:forming-rollingmill-n",
      (string)form["output"]!["code"]!
    );
  }

  // Fails when a step is added to the frame's bench sequence, or the wrench step takes another count of hits.
  [Fact]
  public void Frame_step_is_one_wrench_step_of_two_hits() {
    JsonArray steps = Steps("iiex:rolling mill (from diagram)");

    Assert.Equal(["game:wrench-*"], steps.Select(s => (string)s!["tool"]!));
    Assert.Equal(2, (int)steps.Single()!["hits"]!);
  }

  // Fails when a stage is added or dropped, the bed is paid on the block rather than at the bench, or the stage
  // table loses a stage's paths.
  [Fact]
  public void The_mill_has_eleven_stages_on_the_pages_paths() {
    Assert.Equal(Stages, StageTable().Count);
    Assert.Null(StageTable()[0]["requireStacks"]);
    Assert.All(
      Enumerable.Range(1, Stages - 1),
      i => Assert.Equal("game:wrench-*", (string?)StageTable()[i]["tool"])
    );
    Assert.Equal(
      [
        "bed",
        "standard-west",
        "standard-east",
        "chocks",
        "pinion-stand",
        "lower-shafts",
        "top-shaft",
        "hangers",
        "screws",
        "apron-north",
        "apron-south",
      ],
      StageTable().Select(s => (string)s["name"]!)
    );
  }

  private static (string Code, int Quantity)[] Bill(int stage) =>
    [
      .. ((JArray?)StageTable()[stage]["requireStacks"] ?? []).Select(r =>
        ((string)r["code"]!, (int)r["quantity"]!)
      ),
    ];

  private static readonly Dictionary<int, (string Code, int Quantity)[]> Bills =
    new() {
      [1] =
      [
        ("iiex:rollingmill-standard", 1),
        ("iiex:rollingmill-screwbox", 1),
        ("iiex:bolt", 1),
      ],
      [2] =
      [
        ("iiex:rollingmill-standard", 1),
        ("iiex:rollingmill-screwbox", 1),
        ("iiex:bolt", 1),
      ],
      [3] = [("iiex:rollingmill-chock", 2), ("iiex:bush-brass", 2)],
      [4] = [("iiex:rollingmill-pinionstand", 1), ("iiex:bearing-plain", 1)],
      [5] = [("iiex:mpenergy-shaft-main-ns", 2), ("iiex:pinion", 2)],
      [6] = [("iiex:mpenergy-shaft-main-ns", 1)],
      [7] =
      [
        ("iiex:rollingmill-safetycap", 2),
        ("iiex:bush-brass", 2),
        ("iiex:bolt", 1),
      ],
      [8] =
      [
        ("iiex:rollingmill-screw", 2),
        ("iiex:rollingmill-nutplate", 2),
        ("iiex:rollingmill-screwkey", 2),
      ],
      [9] = [("iiex:cast-rollingmill-apron", 1)],
      [10] = [("iiex:cast-rollingmill-apron", 1)],
    };

  // Fails when a stage's bill is one count off, takes a casting where the worked item belongs (a standard, a chock,
  // the pinion stand), or takes another item for the apron pair.
  [Theory]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  [InlineData(4)]
  [InlineData(5)]
  [InlineData(6)]
  [InlineData(7)]
  [InlineData(8)]
  [InlineData(9)]
  [InlineData(10)]
  public void Stage_pays_its_bill(int stage) {
    Assert.Equal(Bills[stage], Bill(stage));
  }

  // Fails when a stage's bolts are dropped or changed (foot 4 and cap 2 at each standard, the four hanger studs) or
  // the frame's foundation bolts change, so the mill no longer takes the drawing's twenty bolts as four bundles.
  [Fact]
  public void The_mill_takes_the_drawn_bolts_as_bundles() {
    int onBlock = Enumerable
      .Range(1, Stages - 1)
      .SelectMany(Bill)
      .Where(b => b.Code == "iiex:bolt")
      .Sum(b => b.Quantity);

    Assert.Equal(3, onBlock);
    Assert.Equal(4, onBlock + FormingRecipeDefinitions.RollingMillBolts);
  }

  // Fails when a port picks a lip half with no main shaft blocktype to read its face from, instead of keeping both.
  [Fact]
  public void With_no_main_shaft_registered_a_port_keeps_both_halves() {
    using TestWorld world = PortLips.World(
      BlockRollingMill.Definitions("iiex"),
      shafts: false
    );
    string[] staged = PortLips.Staged(RollingMillLayout.ShaftDownElements);

    Assert.Equal(
      staged,
      UndrawnLips.Shown(
        PortLips.Block(world, "iiex:forming-rollingmill-n"),
        world.World,
        staged
      )
    );
  }

  // Fails when a port stops showing the lip half its world face picks: running west to east the east port draws
  // LipN and the west LipS, and turned to run north to south each draws the other.
  [Theory]
  [InlineData("n", "LipN", "LipS")]
  [InlineData("w", "LipS", "LipN")]
  public void A_port_shows_the_lip_half_its_world_face_picks(
    string orientation,
    string east,
    string west
  ) {
    using TestWorld world = PortLips.World(
      BlockRollingMill.Definitions("iiex")
    );
    string[] shown = UndrawnLips.Shown(
      PortLips.Block(world, "iiex:forming-rollingmill-" + orientation),
      world.World,
      PortLips.Staged(RollingMillLayout.ShaftDownElements)
    )!;

    Assert.Contains($"{RollingMillLayout.EastStub}/CouplingE{east}/*", shown);
    Assert.Contains($"{RollingMillLayout.WestStub}/CouplingW{west}/*", shown);
    Assert.Contains($"{RollingMillLayout.EastStub}/CouplingEJoint/*", shown);
    Assert.Contains($"{RollingMillLayout.WestStub}/CouplingWJoint/*", shown);
    Assert.Equal(RollingMillLayout.ShaftDownElements.Length - 2, shown.Length);
  }

  // Fails when a piece of the bottom roll shaft is drawn in the shape but named by no stand element, so the run
  // shows a gap where it lies.
  [Fact]
  public void Every_piece_of_the_bottom_roll_shaft_is_named_by_the_layout() {
    string shaft = "MainShafts/ShaftDown/";
    string[] pieces =
    [
      .. Paths(Shape("rollingmill")["elements"]!)
        .Where(p =>
          p.StartsWith(shaft)
          && p[shaft.Length..].IndexOf('/') < 0
          && !p.EndsWith("Stub")
        ),
    ];

    Assert.All(
      pieces,
      p => Assert.Contains(p, RollingMillLayout.ShaftDownElements)
    );
  }

  // Fails when stage 1 reveals more than the bed (a standard with it, say).
  [Fact]
  public void Stage_1_shows_only_the_beds_paths() {
    Assert.Equal(["Supports/Bed"], Added(0));
  }

  // Fails when a stand element is in no stage or in two, or a stage names a path the shape does not have.
  [Fact]
  public void The_stages_cover_every_stand_element_once() {
    string[] drawn = Paths(Shape("rollingmill")["elements"]!);
    string[] stand =
    [
      .. drawn.Where(p =>
        RollingMillLayout.StandElements.Any(s => p.StartsWith(s[..^1]))
        && !drawn.Any(q => q.StartsWith(p + "/"))
      ),
    ];
    string[] named = [.. Enumerable.Range(0, Stages).SelectMany(Added)];

    Assert.All(named, n => Assert.Contains(n, drawn));
    Assert.All(
      stand,
      p => Assert.Single(named, n => p == n || p.StartsWith(n + "/"))
    );
  }

  // Fails when the inventory shape is the placed machine (a constructed block held as its first stage) or holds more
  // than the bed.
  [Fact]
  public void The_inventory_shape_is_the_held_bed() {
    JToken def = BlockRollingMill.Definitions("iiex").Single().ToJson();

    Assert.Equal(
      "iiex:forming/rollingmill-held",
      (string)def["shapeInventory"]!["base"]!
    );
    string[] held = Paths(Shape("rollingmill-held")["elements"]!);
    Assert.All(held, p => Assert.StartsWith("Supports", p));
    Assert.Contains("Supports/Bed", held);
    Assert.DoesNotContain(held, p => p.StartsWith("Supports/Standard"));
  }

  private static (
    TestWorld World,
    BlockEntityRollingMill Mill,
    BlockRollingMill Block,
    BlockPos Pos
  ) Mill() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));

    var block = TestBlocks.Configure(
      new BlockRollingMill(),
      "iiex:forming-rollingmill-n",
      1,
      ("type", "rollingmill"),
      ("orientation", "n")
    );
    block.SetNetworkTypeForTest("rollingmill");
    block.ApplyOrientationForTest("n");

    var pos = new BlockPos(0, 0, 0);
    var mill = new BlockEntityRollingMill();
    world.Place(pos, block, mill);
    world.Attach(mill);
    world.AddNode(pos, "mpshaft");
    ReflectionHelpers.SetProperty(mill, "NetworkSystem", world.Networks);
    return (world, mill, block, pos);
  }

  /// <summary>Gives the mill a construction with <paramref name="completed"/> stages paid.</summary>
  private static void Plant(BlockEntityRollingMill mill, int completed) {
    var rcc = new ExRightClickConstructable(mill);
    ReflectionHelpers.SetField(
      rcc,
      "rcc",
      new ExRightClickConstruction {
        Stages =
        [
          .. Enumerable.Range(0, Stages).Select(_ => new ExConstructionStage()),
        ],
        CurrentCompletedStage = completed,
      }
    );
    mill.Behaviors.RemoveAll(b => b is ExRightClickConstructable);
    mill.Behaviors.Add(rcc);
    ReflectionHelpers.SetField(mill, "_construction", rcc);
  }

  private static ItemStack RollSet(TestWorld world, string type) {
    ExItemDef def = RollSetItemDefinitions.Definitions("iiex").Single();
    JToken spec = def.ToJson()["attributesByType"]![$"*-{type}"]!;
    Item item = world.RegisterItem($"iiex:rollset-{type}");
    item.Attributes = new Vintagestory.API.Datastructures.JsonObject(spec);
    return new ItemStack(item);
  }

  private static ItemStack Bloom(TestWorld world) {
    var stack = new ItemStack(world.RegisterItem("iiex:stock-bloom"));
    WorkPiece.Fresh(Stock.Bloom).ToStack(stack);
    stack.Collectible.SetTemperature(world.World, stack, 1100f);
    return stack;
  }

  // Fails when the roll set is fitted to an unbuilt mill (the gate dropped from TryFitRollSet).
  [Fact]
  public void Unbuilt_mill_takes_no_roll_set() {
    var (world, mill, _, _) = Mill();
    Plant(mill, Stages - 2);

    Assert.False(mill.TryFitRollSet(RollSet(world, "flat"), out _));
    Assert.False(mill.HasRollSet);

    Plant(mill, Stages - 1);
    Assert.True(mill.TryFitRollSet(RollSet(world, "flat"), out _));
    Assert.True(mill.HasRollSet);
  }

  // Fails when stock is taken under the rolls of an unbuilt mill (the gate dropped from TryFeed).
  [Fact]
  public void Unbuilt_mill_takes_no_piece() {
    var (world, mill, _, _) = Mill();
    Plant(mill, Stages - 1);
    mill.TryFitRollSet(RollSet(world, "flat"), out _);

    Plant(mill, Stages - 2);
    Assert.False(mill.TryFeed(Bloom(world), 0).Accepted);
    Assert.False(mill.IsRolling);

    Plant(mill, Stages - 1);
    Assert.True(mill.TryFeed(Bloom(world), 0).Accepted);
  }

  // Fails when the wide set's roller moves on an unbuilt mill (the gate dropped from TryMoveRollGap).
  [Fact]
  public void Unbuilt_mill_takes_no_gap_change() {
    var (world, mill, _, _) = Mill();
    Plant(mill, Stages - 1);
    mill.TryFitRollSet(RollSet(world, "flatwide"), out _);

    Plant(mill, Stages - 2);
    Assert.False(mill.TryMoveRollGap(-1));
    Assert.Equal(RollingMillLayout.MaxGap, mill.RollGap);

    Plant(mill, Stages - 1);
    Assert.True(mill.TryMoveRollGap(-1));
  }

  // Fails when an unbuilt mill loads the run with its standing torque.
  [Fact]
  public void Unbuilt_mill_draws_no_standing_load() {
    var (_, mill, _, _) = Mill();
    Plant(mill, Stages - 2);
    Assert.Equal(0f, mill.StandingNm);

    Plant(mill, Stages - 1);
    Assert.True(mill.StandingNm > 0f);
  }

  // Fails when the block's click handler answers a held roll set on an unbuilt mill (the built test dropped from
  // Mill): the set is taken from the hand.
  [Fact]
  public void A_click_with_a_roll_set_is_not_taken_by_an_unbuilt_mill() {
    var (world, mill, block, pos) = Mill();
    Plant(mill, Stages - 2);
    TestPlayer player = TestPlayer.Create(world);
    player.Hold(RollSet(world, "flat"));

    bool taken = ((IFillerInteractionTarget)block).OnFillerInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = pos },
      pos
    );

    Assert.False(taken);
    Assert.False(mill.HasRollSet);

    Plant(mill, Stages - 1);
    Assert.True(
      ((IFillerInteractionTarget)block).OnFillerInteractStart(
        world.World,
        player.Player,
        new BlockSelection {
          Position = pos,
          SelectionBoxId = BlockRollingMill.RollsControl,
        },
        pos
      )
    );
    Assert.True(mill.HasRollSet);
  }

  /// <summary>The mill's stage costs under the cheap recipe level.</summary>
  [Collection(SharedIiex.Name)]
  public class CheapCosts(SharedIiex shared) {
    private static JArray Rcc(TestWorld world, int stage) =>
      (JArray)
        world
          .World.GetBlock(new AssetLocation("iiex:forming-rollingmill-n"))
          .BlockEntityBehaviors.First(b =>
            b.Name == "ExRightClickConstructable"
          )
          .properties.Token["stages"]![stage]["requireStacks"]!;

    private static int Taken(JArray stage, string code) =>
      (int)stage.Single(r => (string)r["code"]! == code)["quantity"]!;

    // Fails when the mill has no row in the cost catalogue, so the cheap level leaves its bolts whole, or the cheap level scales
    // a part: the chocks, bushes, shaft and safety caps stay at their drawn counts.
    [Fact]
    public void Cheap_level_halves_wrought() {
      TestWorld world = shared.World;
      using var cheap = new CheapLevel(world);

      Assert.Equal(1, Taken(Rcc(world, 1), "iiex:bolt"));
      Assert.Equal(1, Taken(Rcc(world, 2), "iiex:bolt"));
      Assert.Equal(2, Taken(Rcc(world, 3), "iiex:rollingmill-chock"));
      Assert.Equal(2, Taken(Rcc(world, 3), "iiex:bush-brass"));
      Assert.Equal(2, Taken(Rcc(world, 5), "iiex:mpenergy-shaft-main-ns"));
      Assert.Equal(1, Taken(Rcc(world, 7), "iiex:bolt"));
      Assert.Equal(2, Taken(Rcc(world, 7), "iiex:rollingmill-safetycap"));
    }
  }
}
