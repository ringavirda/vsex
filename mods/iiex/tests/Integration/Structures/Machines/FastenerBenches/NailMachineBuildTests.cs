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

/// <summary>The nail machine's six castings, their patterns, the frame recipe and bench steps that take them, and the
/// stages above the frame.</summary>
public class NailMachineBuildTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  private const string Frame = "iiex:forming-nailcutter-s";

  // Part to the units one piece holds.
  private static readonly Dictionary<string, int> Parts = new() {
    ["basewalls"] = 2660,
    ["basedeck"] = 1925,
    ["wheel"] = 355,
  };

  // The two base kits are too long for the floor flask.
  private static readonly HashSet<string> LongFlaskParts =
  [
    "basewalls",
    "basedeck",
  ];

  // The castings of several parts poured in one mould, to the parts of their drawing.
  private static readonly Dictionary<string, string[]> Kits = new() {
    ["basedeck"] = ["BaseDeck", "BaseSouth"],
    ["basewalls"] = ["BaseWest", "BaseEast", "BaseNorth"],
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
          $"cast-nailmachine-{part}.json"
        )
      )
    );
    MoldSpec spec = FlaskOf(part, "longflask");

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

  private static MoldSpec FlaskOf(string part, string flask) {
    Assert.True(
      CastingJobSeeds.TryFor(
        $"castnailmachine{part}",
        flask,
        out MoldSpec? spec,
        out string? error
      ),
      $"castnailmachine{part}: {error}"
    );
    return spec!;
  }

  // Fails when a casting's pattern pours another item, another weight of iron or another number of pieces than the
  // drawing's, is moulded in the other flask than its size needs, or sets a fill box outside that flask's sand.
  [Theory]
  [MemberData(nameof(PartNames))]
  public void Each_casting_pours_its_units_in_its_flask(string part) {
    bool isLong = LongFlaskParts.Contains(part);
    MoldSpec spec = FlaskOf(part, isLong ? "longflask" : "floorflask");

    Assert.Equal($"iiex:cast-nailmachine-{part}", spec.Output.Code.ToString());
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
      .Single(d => d.Code == $"cast-nailmachine-{part}")
      .ToJson();

    Assert.Equal(Parts[part], (int)item["attributes"]!["materialUnits"]!);
  }

  // Fails when a nail machine pattern is not carved from the nail machine's diagram.
  [Fact]
  public void The_six_patterns_are_carved_from_the_nail_machine_diagram() {
    foreach (string part in Parts.Keys)
      Assert.Equal(
        ["nailcutter"],
        DiagramItemDefinitions.PatternDiagrams($"castnailmachine{part}")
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

  // Fails when the frame recipe drops a casting or changes a count of the page's bill (two bundles of bolts), or
  // stops giving the nail machine standing at stage 1.
  [Fact]
  public void Nail_machine_frame_takes_its_diagram_and_castings() {
    JToken recipe = Assert.Single(FrameRecipes());

    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:cast-nailmachine-basewalls"] = 1,
        ["iiex:cast-nailmachine-basedeck"] = 1,
        ["iiex:bolt"] = 1,
      },
      Bill(recipe)
    );
    Assert.Equal(
      "iiex:diagram-nailcutter",
      (string)recipe["attributes"]!["diagram"]!
    );
  }

  // Fails when the whole-machine recipe of the old bench comes back: a plain grid recipe on a casing plate, a spur gear
  // and a hammer beside the diagram's.
  [Fact]
  public void Nail_machine_has_no_grid_recipe() {
    JToken recipe = Assert.Single(FrameRecipes());

    Assert.DoesNotContain("iiex:castplate-casing", Bill(recipe).Keys);
    Assert.DoesNotContain("iiex:spurgear", Bill(recipe).Keys);
    Assert.Equal("Nail Machine (from diagram)", (string)recipe["name"]!);
  }

  // Fails when a bench step of the frame is dropped or reordered, or changes its tool or hits: the joint faces are
  // filed before the casing is wrenched to the deck.
  [Fact]
  public void The_frame_is_filed_then_wrenched_down() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "config",
      "craftsequences",
      "workbench.json"
    );
    var steps = JsonNode.Parse(File.ReadAllText(path))!["sequences"]!
      .AsArray()
      .Single(s =>
        (string?)s!["recipe"] == "iiex:nail machine (from diagram)"
      )!["steps"]!.AsArray();

    Assert.Equal(
      ["iiex:file-*", "game:wrench-*"],
      steps.Select(s => (string)s!["tool"]!).ToArray()
    );
    Assert.All(steps, s => Assert.Equal(2, (int)s!["hits"]!));
  }

  private static ExBlockDef NailCutterDef() =>
    BlockFastenerBench
      .Definitions("iiex")
      .Single(d =>
        d.VariantGroups.Single(g => g.Name == "type").States[0]
        == BlockFastenerBench.NailCutter
      );

  private static JArray StageTable() => DefinitionStages.Of(NailCutterDef());

  private static string[] ShaftElements =>
    DefinitionStages.Elements(NailCutterDef(), "shaft");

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
        .. BlockFastenerBench.NailCasing,
        "NailTray/Box/SideW",
        "NailTray/Box/SideE",
        "NailTray/Box/EndN",
        "NailTray/Box/EndS",
        "NailTray/Box/Handle",
      ],
      Added(0)
    );
    Assert.All(Added(1), e => Assert.StartsWith("ShaftGroup/", e));
    Assert.Contains("ShaftGroup/ShaftBushW", Added(1));
    Assert.Contains("ShaftGroup/ShaftBushE", Added(1));
    Assert.All(Added(2), e => Assert.StartsWith("CutterGroup/", e));
  }

  // Fails when the shaft stage drops the bushes the drawing's grip way bores or pays another count of them.
  [Fact]
  public void Nail_machine_stage_2_pays_its_shaft_and_bushes() {
    Dictionary<string, int> bill = StageBill(1);

    Assert.Equal(2, bill["iiex:bush-brass"]);
    Assert.Equal(1, bill["iiex:mpenergy-shaft-main-ns"]);
    Assert.Equal(1, bill["iiex:cast-nailmachine-wheel"]);
    Assert.Equal(3, bill.Count);
  }

  // Fails when the spur gear the page listed comes back into the shaft stage: the drawing draws no gear.
  [Fact]
  public void Nail_machine_stage_2_pays_no_gear() {
    Assert.DoesNotContain("iiex:spurgear", StageBill(1).Keys);
    Assert.DoesNotContain("iiex:pinion", StageBill(1).Keys);
  }

  // Fails when the cutter stage pays rods for the drawing's four links and two levers, or another count of its two
  // round bars, the TransmissionRod and the CutterRod.
  [Fact]
  public void Nail_machine_stage_3_pays_its_castings_forged_links_levers_and_rods() {
    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:cast-nailmachine-cutter"] = 1,
        ["iiex:cast-nailmachine-ramlever"] = 1,
        ["iiex:cast-nailmachine-headingram"] = 1,
        ["iiex:lever"] = 2,
        ["iiex:link"] = 4,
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
        PortLips.Block(world, "iiex:forming-nailcutter-s"),
        world.World,
        staged
      )
    );
  }

  // Fails when the port stops showing the lip half its world face picks: the drawing's west port draws LipS placed
  // facing south and LipN placed facing east, and turned 180 the other.
  [Theory]
  [InlineData("s", false, "LipS")]
  [InlineData("e", false, "LipN")]
  [InlineData("s", true, "LipN")]
  [InlineData("e", true, "LipS")]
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
      "iiex:forming-nailcutter-" + orientation
    );
    string[] shown = UndrawnLips.Shown(
      turned ? PortLips.Turned(block) : block,
      world.World,
      PortLips.Staged(ShaftElements)
    )!;

    Assert.Contains($"ShaftGroup/Shaft/CouplingW{lip}/*", shown);
    Assert.Contains("ShaftGroup/Shaft/CouplingWJoint/*", shown);
    Assert.Equal(ShaftElements.Length - 1, shown.Length);
  }
}
