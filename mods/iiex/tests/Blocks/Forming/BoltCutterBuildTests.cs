using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Grid.Machines;
using IronIndustryExpanded.Structures.Casting.Patterns;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bolt cutter's castings, their patterns, the frame recipe and bench steps that take them, and the
/// stages above the frame.</summary>
public class BoltCutterBuildTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  private const string Frame = "iiex:forming-boltcutter-s";

  // Part to the flask it is poured in, the units one pour holds and the parts it holds: the bed, the head and the tap
  // carriage are kits of several parts poured together.
  private static readonly Dictionary<
    string,
    (string Flask, int Units, string[] Boxes)
  > Parts = new() {
    ["bed"] = ("longflask", 1765, ["Bed", "RearStandard", "Flange"]),
    ["head"] = (
      "longflask",
      6060,
      ["CabinetBase", "CabinetTop", "HeadFront", "HeadRear"]
    ),
    ["legs"] = ("floorflask", 200, ["Legs"]),
    ["tapcarriage"] = (
      "floorflask",
      260,
      ["TapCarriage", "Jaw1", "Jaw2", "Jaw3", "Jaw4"]
    ),
  };

  public static TheoryData<string> PartNames() {
    var data = new TheoryData<string>();
    foreach (string part in Parts.Keys)
      data.Add(part);
    return data;
  }

  private static MoldSpec SpecOf(string part) {
    Assert.True(
      CastingJobSeeds.TryFor(
        $"castboltcutter{part}",
        Parts[part].Flask,
        out MoldSpec? spec,
        out string? error
      ),
      $"castboltcutter{part}: {error}"
    );
    return spec!;
  }

  // Fails when a casting's pattern pours another item, another weight of iron or another number of pieces than the
  // drawing's, sets a fill box outside a floor flask's sand, or leaves a part of a kit without a box.
  [Theory]
  [MemberData(nameof(PartNames))]
  public void Each_casting_pours_its_units_in_its_flask(string part) {
    MoldSpec spec = SpecOf(part);

    Assert.Equal($"iiex:cast-boltcutter-{part}", spec.Output.Code.ToString());
    Assert.Equal(1, spec.Output.Quantity);
    Assert.Equal(1, spec.Pieces);
    Assert.Equal(Parts[part].Units, spec.Capacity);
    Assert.Single(spec.Cavity);
    Assert.True(
      (spec.PieceBoxes?[0].Length ?? 1) >= Parts[part].Boxes.Length,
      $"{part}: fewer boxes than parts"
    );
    if (Parts[part].Flask == "floorflask")
      Assert.All(
        spec.Cavity,
        c => {
          Assert.InRange(c.X1, 2f, 30f);
          Assert.InRange(c.X2, 2f, 30f);
          Assert.InRange(c.Z1, -14f, 14f);
          Assert.InRange(c.Z2, -14f, 14f);
          Assert.InRange(c.Y1, 2f, 14f);
          Assert.InRange(c.Y2, 2f, 14f);
        }
      );
  }

  // Fails when a kit's drawing loses or gains a part, or names it other than the parts the page lists.
  [Theory]
  [MemberData(nameof(PartNames))]
  public void A_kits_drawing_holds_all_its_parts(string part) {
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "item",
          $"cast-boltcutter-{part}.json"
        )
      )
    );

    Assert.Equal(
      Parts[part].Boxes.Order(),
      shape["elements"]!.Select(e => (string)e["name"]!).Order()
    );
  }

  // Fails when a casting's itemtype carries other materialUnits than its pattern pours, so a remelt would not return
  // what the pour took.
  [Theory]
  [MemberData(nameof(PartNames))]
  public void Each_casting_item_holds_the_units_its_pattern_pours(string part) {
    JToken item = DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExItemDef>()
      .Single(d => d.Code == $"cast-boltcutter-{part}")
      .ToJson();

    Assert.Equal(Parts[part].Units, (int)item["attributes"]!["materialUnits"]!);
  }

  // Fails when a bolt cutter pattern is not carved from the bolt cutter's diagram.
  [Fact]
  public void The_four_patterns_are_carved_from_the_bolt_cutter_diagram() {
    foreach (string part in Parts.Keys)
      Assert.Equal(
        ["boltcutter"],
        DiagramItemDefinitions.PatternDiagrams($"castboltcutter{part}")
      );
  }

  private static JToken[] FrameRecipes() =>
    [
      .. FormingRecipeDefinitions
        .Definitions("iiex")
        .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
        .Where(r => (string?)r["output"]?["code"] == Frame),
    ];

  // Each ingredient's code to the items the pattern's cells hold of it, tools left out.
  private static Dictionary<string, int> Bill(JToken recipe) {
    var ingredients = (JObject)recipe["ingredients"]!;
    var bill = new Dictionary<string, int>();
    foreach (
      char key in ((string)recipe["ingredientPattern"]!).Where(char.IsLetter)
    ) {
      JToken ingredient = ingredients[key.ToString()]!;
      if ((bool?)ingredient["isTool"] == true)
        continue;
      string code = (string)ingredient["code"]!;
      bill[code] =
        bill.GetValueOrDefault(code) + ((int?)ingredient["quantity"] ?? 1);
    }
    return bill;
  }

  // Fails when the frame recipe drops a casting or changes a count of the page's bill (two bundles of bolts for its twelve), or
  // stops giving the bolt cutter standing at stage 1.
  [Fact]
  public void Bolt_cutter_frame_takes_its_diagram_and_castings() {
    JToken recipe = Assert.Single(FrameRecipes());

    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:cast-boltcutter-bed"] = 1,
        ["iiex:cast-boltcutter-head"] = 1,
        ["iiex:cast-boltcutter-legs"] = 1,
        ["iiex:bolt"] = 2,
      },
      Bill(recipe)
    );
    Assert.Equal(
      "iiex:diagram-boltcutter",
      (string)recipe["attributes"]!["diagram"]!
    );
    Assert.Equal("Bolt Cutter (from diagram)", (string)recipe["name"]!);
  }

  // Fails when a bench step of the frame is dropped or reordered, or changes its tool or hits: the joint faces are
  // dressed, the head wrenched down, the wheels set bare-handed, the mesh checked and the rods fitted.
  [Fact]
  public void The_frame_takes_the_pages_five_bench_steps() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "config",
      "craftsequences",
      "workbench.json"
    );
    var steps = JsonNode.Parse(File.ReadAllText(path))!["sequences"]!
      .AsArray()
      .Single(s => (string?)s!["recipe"] == "iiex:bolt cutter (from diagram)")![
      "steps"
    ]!.AsArray();

    Assert.Equal(
      [
        "iiex:file-*",
        "game:wrench-*",
        null,
        "iiex:calipers-*",
        "game:hammer-*",
      ],
      steps.Select(s => (string?)s!["tool"]).ToArray()
    );
    Assert.Equal(
      [2, 2, 2, 1, 2],
      steps.Select(s => (int)s!["hits"]!).ToArray()
    );
  }

  private static ExBlockDef BoltCutterDef() =>
    BlockFastenerBench
      .Definitions("iiex")
      .Single(d =>
        d.VariantGroups.Single(g => g.Name == "type").States[0]
        == BlockFastenerBench.BoltCutter
      );

  private static JArray StageTable() => DefinitionStages.Of(BoltCutterDef());

  private static string[] PortShaft =>
    [
      .. DefinitionStages
        .Elements(BoltCutterDef(), "spindles")
        .Where(e => e.StartsWith("PortShaft/")),
    ];

  private static Dictionary<string, int> StageBill(int stage) =>
    ((JArray?)StageTable()[stage]["requireStacks"] ?? []).ToDictionary(
      r => (string)r["code"]!,
      r => (int)r["quantity"]!
    );

  private static string[] Added(int stage) =>
    [.. StageTable()[stage]["addElements"]!.Select(e => (string)e!)];

  // Fails when a stage is added or dropped, a group is drawn at another stage, or the frame's stage is paid at the
  // block instead of the workbench recipe.
  [Fact]
  public void Four_stages_the_frame_paid_by_the_workbench_recipe() {
    Assert.Equal(4, StageTable().Count);
    Assert.Empty(StageBill(0));
    Assert.Equal(
      [
        "Cabinet",
        "Head",
        "RearStandard",
        "Bed",
        "Oil",
        "Legs",
        "Tray/Back",
        "Tray/Front",
        "Tray/SideW",
        "Tray/SideE",
        "Tray/Floor",
      ],
      Added(0)
    );
    Assert.Equal(
      [
        "PortShaft/PortShaftX",
        "PortShaft/PortShaftChamfer1",
        "PortShaft/PortShaftChamfer2",
        "PortShaft/PortShaftChamfer3",
        "PortShaft/PortShaftChamfer4",
        "PortShaft/PinionHub1",
        "PortShaft/CouplingSLipN",
        "PortShaft/CouplingSLipS",
        "PortShaft/CouplingSJoint",
        "FrameBushes",
        "DieSpindle",
        "TapSpindle",
      ],
      Added(1)
    );
    Assert.Equal(
      [
        "DieCarriage",
        "DieJawW",
        "DieJawE",
        "TapCarriage",
        "TapJawW",
        "TapJawE",
        "Racks",
      ],
      Added(2)
    );
    Assert.Equal(["Trip", "CrossShaft"], Added(3));
  }

  // Fails when the spindle stage drops the port pinion, the port shaft or the bushes of the frame's seven bearings,
  // pays another count of wheels, pinions or bushes, or pays a coupling box at the port its shaft's lip draws.
  [Fact]
  public void Bolt_cutter_stage_2_pays_wheels_pinion_shaft_and_bushes() {
    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:spurgear"] = 2,
        ["iiex:pinion"] = 1,
        ["iiex:mpenergy-shaft-main-ns"] = 1,
        ["iiex:bush-brass"] = 7,
      },
      StageBill(1)
    );
  }

  // Fails when the carriage stage drops a rack's pinion, a carriage casting (the tap carriage's kit holds the jaws), a carriage bearing's bush, the bracket
  // bolts, a forged rack bar or one of the five rods (quill shafts, screws, bracket rod).
  [Fact]
  public void Bolt_cutter_stage_3_pays_its_castings_bearings_bolts_rack_bars_and_rods() {
    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:pinion"] = 2,
        ["iiex:cast-boltcutter-diecarriage"] = 1,
        ["iiex:cast-boltcutter-tapcarriage"] = 1,
        ["iiex:bush-brass"] = 8,
        ["iiex:bolt"] = 1,
        ["iiex:rackbar"] = 2,
        ["game:rod-iron"] = 5,
      },
      StageBill(2)
    );
  }

  // Fails when any stage of the frame pays a plain bearing for a bore in a casting the bill already pays.
  [Fact]
  public void Bolt_cutter_bores_are_brass_bushes_never_plain_bearings() {
    for (int stage = 0; stage < 4; stage++)
      Assert.DoesNotContain("iiex:bearing-plain", StageBill(stage).Keys);
  }

  // Fails when the trip stage drops the cross shaft's rod, the six forged levers of its arms, its two bushes or the
  // trip's bolts.
  [Fact]
  public void Bolt_cutter_stage_4_pays_the_cross_shaft_levers_bearings_and_trip_bolts() {
    Assert.Equal(
      new Dictionary<string, int> {
        ["game:rod-iron"] = 1,
        ["iiex:lever"] = 6,
        ["iiex:bush-brass"] = 2,
        ["iiex:bolt"] = 1,
      },
      StageBill(3)
    );
  }

  // Fails when a port picks a lip half with no main shaft blocktype to read its face from, instead of keeping both.
  [Fact]
  public void With_no_main_shaft_registered_a_port_keeps_both_halves() {
    using TestWorld world = PortLips.World(
      BlockFastenerBench.Definitions("iiex"),
      shafts: false
    );
    string[] staged = PortLips.Staged(PortShaft);

    Assert.Equal(
      staged,
      UndrawnLips.Shown(
        PortLips.Block(world, "iiex:forming-boltcutter-s"),
        world.World,
        staged
      )
    );
  }

  // Fails when the port stops showing the lip half its world face picks: the drawing's south port draws LipN placed
  // s or e and LipS placed n or w, and turned 180 the other.
  [Theory]
  [InlineData("s", false, "LipN")]
  [InlineData("e", false, "LipN")]
  [InlineData("n", false, "LipS")]
  [InlineData("w", false, "LipS")]
  [InlineData("s", true, "LipS")]
  [InlineData("e", true, "LipS")]
  [InlineData("n", true, "LipN")]
  [InlineData("w", true, "LipN")]
  public void The_port_shows_the_lip_half_its_world_face_picks(
    string orientation,
    bool turned,
    string lip
  ) {
    using TestWorld world = PortLips.World(
      BlockFastenerBench.Definitions("iiex")
    );
    Block block = PortLips.Block(
      world,
      "iiex:forming-boltcutter-" + orientation
    );
    string[] shown = UndrawnLips.Shown(
      turned ? PortLips.Turned(block) : block,
      world.World,
      PortLips.Staged(PortShaft)
    )!;

    Assert.Contains($"PortShaft/CouplingS{lip}/*", shown);
    Assert.Contains("PortShaft/CouplingSJoint/*", shown);
    Assert.Equal(PortShaft.Length - 1, shown.Length);
  }

  // Fails when a cell of the bed's two flanks (x -1 and 1 at z -1 and 0, on both decks) leaves the footprint or is
  // hosted by a port instead of being claimed.
  [Fact]
  public void The_footprint_claims_the_eight_flank_cells_without_hosting_them() {
    JArray offsets = (JArray)
      DefinitionLayouts.Resolved(BoltCutterDef())["attributes"]![
        "fillerOffsets"
      ]!;

    var flanks = new[] { -1, 1 }
      .SelectMany(x =>
        new[] { 0, 1 }.SelectMany(y => new[] { -1, 0 }.Select(z => (x, y, z)))
      )
      .ToList();

    Assert.Equal(8, flanks.Count);
    foreach ((int x, int y, int z) in flanks) {
      JToken cell = offsets.Single(o =>
        (int)o["x"]! == x && (int)o["y"]! == y && (int)o["z"]! == z
      );
      Assert.Null(cell["behaviors"]);
    }
  }
}
