using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Grid.Casting;
using IronIndustryExpanded.Structures.Casting;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The sand cores: each kind's core box, green core and dry core, and the grid recipes that make them.</summary>
public class CoreItemTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(CoreItemDefinitions).Assembly;

  public static IEnumerable<object[]> Kinds() =>
    CoreItemDefinitions.Kinds.Select(k => new object[] { k });

  private static ExItemDef? Find(string code) =>
    DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExItemDef>()
      .SingleOrDefault(d => d.Code == code);

  private static JToken[] Recipes(string name) =>
    [
      .. DefinitionGoldens
        .Collect("iiex", Iiex)
        .Single(d => d.Location.Path == $"recipes/grid/{name}.json")
        .ToJson(),
    ];

  private static JToken RecipeOf(string name, string output) =>
    Recipes(name).Single(r => (string)r["output"]!["code"]! == output);

  // Fails when a kind lacks its core box, green core or dry core, the bend's box dropped for one.
  [Fact]
  public void Every_core_kind_has_box_green_and_dry() {
    Assert.Equal(17, CoreItemDefinitions.Kinds.Length);
    foreach (string core in CoreItemDefinitions.Kinds) {
      Assert.NotNull(Find($"corebox-{core}"));
      Assert.NotNull(Find($"greensandcore-{core}"));
      Assert.NotNull(Find($"drysandcore-{core}"));
    }
  }

  // Fails when a green core dries to another kind's dry core, two kinds' dry codes swapped.
  [Theory]
  [MemberData(nameof(Kinds))]
  public void Green_core_dries_to_its_own_kind(string core) {
    JToken dry = Find($"greensandcore-{core}")!.ToJson()[
      "transitionableProps"
    ]![0]!;

    Assert.Equal("Dry", (string)dry["type"]!);
    Assert.Equal(
      $"iiex:drysandcore-{core}",
      (string)dry["transitionedStack"]!["code"]!
    );
  }

  // Fails when a green core takes other than a day to dry, its transition at 12 hours.
  [Theory]
  [MemberData(nameof(Kinds))]
  public void Green_core_dries_in_a_day(string core) {
    JToken dry = Find($"greensandcore-{core}")!.ToJson()[
      "transitionableProps"
    ]![0]!;

    Assert.Equal(24, (int)dry["transitionHours"]!["avg"]!);
  }

  // Fails when a green core takes other than one green sand and its core box, two green sand asked for.
  [Theory]
  [MemberData(nameof(Kinds))]
  public void One_green_sand_rams_a_core(string core) {
    JToken recipe = RecipeOf("greensandcore", $"iiex:greensandcore-{core}");
    JToken sand = recipe["ingredients"]!
      .Children<JProperty>()
      .Single(p => (string)p.Value["code"]! == "iiex:greensand")
      .Value;

    Assert.True((bool)recipe["shapeless"]!);
    Assert.Equal(1, (int)sand["quantity"]!);
    Assert.Equal(2, recipe["ingredients"]!.Count());
  }

  // Fails when a core box costs other than one point of durability a core, its cost at 0.
  [Theory]
  [MemberData(nameof(Kinds))]
  public void Core_box_wears_one_a_core(string core) {
    JToken recipe = RecipeOf("greensandcore", $"iiex:greensandcore-{core}");
    JToken box = recipe["ingredients"]!
      .Children<JProperty>()
      .Single(p => (string)p.Value["code"]! == $"iiex:corebox-{core}")
      .Value;

    Assert.True((bool)box["isTool"]!);
    Assert.Equal(1, (int?)box["toolDurabilityCost"] ?? 1);
    Assert.Equal(
      PatternItemDefinitions.WoodenPatternDurability,
      (int)Find($"corebox-{core}")!.ToJson()["durability"]!
    );
  }

  // Fails when two kinds lay one core box layout, or one leaves a row or column of the 3 x 3 grid unspanned.
  [Fact]
  public void Core_box_layouts_are_distinct_under_the_diagram() {
    string[] laid =
    [
      .. PatternRecipeDefinitions.CoreBoxLayouts.Values.Select(
        PatternRecipeDefinitions.LayoutPattern
      ),
    ];
    string[] planks =
    [
      .. PatternRecipeDefinitions.CoreBoxLayouts.Values.Select(
        PatternRecipeDefinitions.BenchPattern
      ),
    ];

    Assert.Equal(CoreItemDefinitions.Kinds.Length, laid.Distinct().Count());
    Assert.Equal(planks.Length, planks.Distinct().Count());
    foreach (string pattern in laid) {
      string[] rows = pattern.Split(',');
      Assert.Equal('D', rows[1][1]);
      Assert.Equal(1, pattern.Count(c => c == 'K'));
      Assert.Equal(3, pattern.Count(c => c == 'P'));
      Assert.Contains(rows, r => r[0] != '_');
      Assert.Contains(rows, r => r[2] != '_');
      Assert.NotEqual("___", rows[0]);
      Assert.NotEqual("___", rows[2]);
    }
  }

  // Fails when a column core box is carved under the pipe diagram, a pipe core box under the column one, the ram's under any but the shaper's, a drilling press core's under any but the drilling press's, or the valve body's under any but the fittings one.
  [Theory]
  [MemberData(nameof(Kinds))]
  public void Core_box_is_carved_under_its_family_diagram(string core) {
    string diagram = (string)
      RecipeOf("corebox", $"iiex:corebox-{core}")["attributes"]!["diagram"]!;

    Assert.Equal(
      core.StartsWith("castcolumn") ? "iiex:diagram-item-column"
        : core == "castshaperram" ? "iiex:diagram-shaper"
        : core.StartsWith("castdrillpress") ? "iiex:diagram-drillingpress"
        : core == "castvalvebodymain" ? "iiex:diagram-pipe-fittings"
        : "iiex:diagram-pipe-cast",
      diagram
    );
  }
}
