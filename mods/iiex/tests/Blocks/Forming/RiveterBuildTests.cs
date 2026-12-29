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

/// <summary>The riveter's ten castings, their patterns, the frame recipe and bench steps that take them, and the
/// stages above the frame.</summary>
public class RiveterBuildTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  private const string Frame = "iiex:forming-riveter-w";

  // Part to the units one piece holds.
  private static readonly Dictionary<string, int> Parts = new() {
    ["bed"] = 3380,
    ["framen"] = 2270,
    ["frames"] = 3520,
    ["rivetblock"] = 1210,
    ["headgear"] = 430,
  };

  // The three frames and the bed are too long for the floor flask.
  private static readonly HashSet<string> LongFlaskParts =
  [
    "bed",
    "framen",
    "frames",
  ];

  // The castings of several parts poured in one mould, to the parts of their drawing.
  private static readonly Dictionary<string, string[]> Kits = new() {
    ["bed"] = ["Bed", "TopStay", "SlideGuide", "StayEnd"],
    ["headgear"] = ["HeadGuide", "LeverWeight", "Ram"],
  };

  public static TheoryData<string> KitNames() {
    var data = new TheoryData<string>();
    foreach (string part in Kits.Keys)
      data.Add(part);
    return data;
  }

  // Fails when a kit's drawing loses or gains a part, or its pattern pours more than the one kit or leaves a part without
  // a fill box.
  [Theory]
  [MemberData(nameof(KitNames))]
  public void A_kit_is_one_pour_of_all_its_parts(string part) {
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "item",
          $"cast-rivetmachine-{part}.json"
        )
      )
    );
    MoldSpec spec = Mold(
      part,
      LongFlaskParts.Contains(part) ? "longflask" : "floorflask"
    );

    Assert.Equal(
      Kits[part].Order(),
      shape["elements"]!.Select(e => (string)e["name"]!).Order()
    );
    Assert.Equal(1, spec.Pieces);
    Assert.True(
      (spec.PieceBoxes?[0].Length ?? 1) >= Kits[part].Length,
      $"{part}: fewer boxes than parts"
    );
  }

  public static TheoryData<string> PartNames() {
    var data = new TheoryData<string>();
    foreach (string part in Parts.Keys)
      data.Add(part);
    return data;
  }

  private static MoldSpec Mold(string part, string flask) {
    Assert.True(
      CastingJobSeeds.TryFor(
        $"castrivetmachine{part}",
        flask,
        out MoldSpec? spec,
        out string? error
      ),
      $"castrivetmachine{part}: {error}"
    );
    return spec!;
  }

  // Fails when a casting's pattern pours another item, another weight of iron or another number of pieces than the
  // drawing's, is moulded in the other flask than its size needs, or sets a fill box outside that flask's sand.
  [Theory]
  [MemberData(nameof(PartNames))]
  public void Each_casting_pours_its_units_in_its_flask(string part) {
    bool isLong = LongFlaskParts.Contains(part);
    MoldSpec spec = Mold(part, isLong ? "longflask" : "floorflask");

    Assert.Equal($"iiex:cast-rivetmachine-{part}", spec.Output.Code.ToString());
    Assert.Equal(1, spec.Output.Quantity);
    Assert.Equal(Parts[part], spec.Capacity);
    Assert.Single(spec.Cavity);
    Assert.All(
      spec.Cavity,
      c => {
        Assert.InRange(c.X1, 2f, 30f);
        Assert.InRange(c.X2, 2f, 30f);
        Assert.InRange(c.Z1, isLong ? -64f : -14f, isLong ? 16f : 14f);
        Assert.InRange(c.Z2, isLong ? -64f : -14f, isLong ? 16f : 14f);
        Assert.InRange(c.Y1, isLong ? -11.6f : 2f, isLong ? 0.4f : 14f);
        Assert.InRange(c.Y2, isLong ? -11.6f : 2f, isLong ? 0.4f : 14f);
      }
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
      .Single(d => d.Code == $"cast-rivetmachine-{part}")
      .ToJson();

    Assert.Equal(Parts[part], (int)item["attributes"]!["materialUnits"]!);
  }

  // Fails when a riveter pattern is not carved from the riveter's diagram.
  [Fact]
  public void The_five_patterns_are_carved_from_the_riveter_diagram() {
    foreach (string part in Parts.Keys)
      Assert.Equal(
        ["riveter"],
        DiagramItemDefinitions.PatternDiagrams($"castrivetmachine{part}")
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

  // Fails when the frame recipe drops a casting or changes a count of the drawing's bill (two bundles of bolts for
  // its eleven), or stops giving the riveter standing at stage 1.
  [Fact]
  public void Riveter_frame_takes_its_diagram_and_castings() {
    JToken recipe = Assert.Single(FrameRecipes());

    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:cast-rivetmachine-bed"] = 1,
        ["iiex:cast-rivetmachine-framen"] = 1,
        ["iiex:cast-rivetmachine-frames"] = 1,
        ["iiex:bolt"] = 2,
      },
      Bill(recipe)
    );
    Assert.Equal(
      "iiex:diagram-riveter",
      (string)recipe["attributes"]!["diagram"]!
    );
    Assert.Equal("Riveter (from diagram)", (string)recipe["name"]!);
  }

  // Fails when the old grid recipe of heavy plates, rods and a gear comes back beside the diagram's frame.
  [Fact]
  public void Riveter_has_no_grid_recipe() {
    JToken[] recipes = FrameRecipes();

    Assert.All(recipes, r => Assert.NotNull(r["attributes"]?["diagram"]));
    Assert.DoesNotContain(recipes, r => ((string)r["name"]!) == "Riveter");
  }

  // Fails when a bench step of the frame is dropped or reordered, or changes its tool or hits: the joint faces are
  // filed and the frames wrenched down to the bed.
  [Fact]
  public void The_frame_takes_the_pages_two_bench_steps() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "config",
      "craftsequences",
      "workbench.json"
    );
    var steps = JsonNode.Parse(File.ReadAllText(path))!["sequences"]!
      .AsArray()
      .Single(s => (string?)s!["recipe"] == "iiex:riveter (from diagram)")![
      "steps"
    ]!.AsArray();

    Assert.Equal(
      ["iiex:file-*", "game:wrench-*"],
      steps.Select(s => (string?)s!["tool"]).ToArray()
    );
    Assert.Equal([2, 2], steps.Select(s => (int)s!["hits"]!).ToArray());
  }

  private static ExBlockDef RiveterDef() =>
    BlockFastenerBench
      .Definitions("iiex")
      .Single(d =>
        d.VariantGroups.Single(g => g.Name == "type").States[0]
        == BlockFastenerBench.Riveter
      );

  private static JArray StageTable() => DefinitionStages.Of(RiveterDef());

  private static string[] ShaftElements =>
    DefinitionStages.Elements(RiveterDef(), "shaft");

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
  public void Three_stages_the_frame_paid_by_the_workbench_recipe() {
    Assert.Equal(3, StageTable().Count);
    Assert.Empty(StageBill(0));
    Assert.Equal(
      [
        "Base",
        "Tray/Back",
        "Tray/Front",
        "Tray/SideW",
        "Tray/SideE",
        "Tray/Floor",
      ],
      Added(0)
    );
    Assert.Contains("FrameBearings", Added(1));
    Assert.Equal(2, Added(1).Count(e => e.EndsWith("Joint")));
    Assert.Equal(
      4,
      Added(1).Count(e => e.EndsWith("LipN") || e.EndsWith("LipS"))
    );
    Assert.Equal(["RiviterBottom", "RiviterTop", "Levers"], Added(2));
  }

  // Fails when the shaft stage drops the pinion, pays another count of shafts, bearings or gears, or pays rods for the
  // cam and the eccentric the turned shaft carries.
  [Fact]
  public void Riveter_stage_2_pays_its_shafts_bearings_and_gears() {
    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:mpenergy-shaft-main-ns"] = 1,
        ["iiex:turnedrod-iron"] = 1,
        ["iiex:bush-brass"] = 4,
        ["iiex:spurgear"] = 1,
        ["iiex:pinion"] = 1,
      },
      StageBill(1)
    );
  }

  // Fails when the shaft stage pays a plain bearing for a bore in the frame's castings.
  [Fact]
  public void Riveter_bores_are_brass_bushes_never_plain_bearings() {
    for (int stage = 0; stage < 3; stage++)
      Assert.DoesNotContain("iiex:bearing-plain", StageBill(stage).Keys);
  }

  // Fails when the lever stage drops the block or the head gear casting, the bracket's
  // bolts, or pays another count of forged levers, forged links or rods for the eccentric's rod and the slide.
  [Fact]
  public void Riveter_stage_3_pays_its_castings_bolts_forged_levers_links_and_rods() {
    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:cast-rivetmachine-rivetblock"] = 1,
        ["iiex:cast-rivetmachine-headgear"] = 1,
        ["iiex:bolt"] = 1,
        ["iiex:lever"] = 2,
        ["iiex:link"] = 3,
        ["game:rod-iron"] = 2,
      },
      StageBill(2)
    );
  }

  // Fails when a port picks a lip half with no main shaft blocktype to read its face from, instead of keeping both.
  [Fact]
  public void With_no_main_shaft_registered_a_port_keeps_both_halves() {
    using TestWorld world = PortLips.World(
      BlockFastenerBench.Definitions("iiex"),
      shafts: false
    );
    string[] staged = PortLips.Staged(ShaftElements);

    Assert.Equal(
      staged,
      UndrawnLips.Shown(
        PortLips.Block(world, "iiex:forming-riveter-w"),
        world.World,
        staged
      )
    );
  }

  // Fails when a port stops showing the lip half its world face picks: placed either way the drawing's north port
  // draws LipS and its south port LipN, and turned 180 each draws the other.
  [Theory]
  [InlineData("w", false, "LipS", "LipN")]
  [InlineData("s", false, "LipS", "LipN")]
  [InlineData("w", true, "LipN", "LipS")]
  [InlineData("s", true, "LipN", "LipS")]
  public void A_port_shows_the_lip_half_its_world_face_picks(
    string orientation,
    bool turned,
    string north,
    string south
  ) {
    using TestWorld world = PortLips.World(
      BlockFastenerBench.Definitions("iiex")
    );
    Block block = PortLips.Block(world, "iiex:forming-riveter-" + orientation);
    string[] shown = UndrawnLips.Shown(
      turned ? PortLips.Turned(block) : block,
      world.World,
      PortLips.Staged(ShaftElements)
    )!;

    Assert.Contains(
      $"ShaftGroup/Shaft1/CouplingNStub/CouplingN{north}/*",
      shown
    );
    Assert.Contains(
      $"ShaftGroup/Shaft1/CouplingSStub/CouplingS{south}/*",
      shown
    );
    Assert.Contains("ShaftGroup/Shaft1/CouplingNStub/CouplingNJoint/*", shown);
    Assert.Contains("ShaftGroup/Shaft1/CouplingSStub/CouplingSJoint/*", shown);
    Assert.Equal(ShaftElements.Length - 2, shown.Length);
  }
}
