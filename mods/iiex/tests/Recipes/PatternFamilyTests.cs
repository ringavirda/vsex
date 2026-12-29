using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Grid.Casting;
using IronIndustryExpanded.Structures.Casting.Patterns;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The pattern families: one diagram per casting family, the knife and planks laid in a shape of their own picking the member.</summary>
public class PatternFamilyTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternRecipeDefinitions).Assembly;

  private static JToken[] Patterns() =>
    [
      .. DefinitionGoldens
        .Collect("iiex", Iiex)
        .Single(d => d.Location.Path == "recipes/grid/pattern.json")
        .ToJson(),
    ];

  private static JToken[] RecipesOf(string type) =>
    [
      .. Patterns()
        .Where(r =>
          ((string)r["output"]!["code"]!).Equals($"iiex:pattern-{type}")
        ),
    ];

  private static string[] DiagramTypes() =>
    [
      .. (
        (JArray)
          DefinitionGoldens
            .Collect("iiex", Iiex)
            .OfType<ExpandedLib.Definitions.ExItemDef>()
            .Single(d => d.Code == "diagram")
            .ToJson()["variantgroups"]!.Single(g =>
            (string)g["code"]! == "type"
          )["states"]!
      ).Select(s => (string)s!),
    ];

  private static IEnumerable<string> BuiltMembers() =>
    PatternItemDefinitions.PatternTypes.Where(
      DiagramItemDefinitions.PatternFamilies.ContainsKey
    );

  // Fails when a built member is dropped from its family: it then crafts under its own item-{type} diagram, at the Equal.
  [Fact]
  public void Each_built_member_crafts_under_its_family_diagram() {
    string[] members = [.. BuiltMembers()];

    Assert.Equal(
      [
        "castcanalplate",
        "castbillets",
        "castblooms",
        "castslab",
        "castgearblankpinion",
        "castgearblankspur",
        "castgearblankbevel",
        "castrollerblanks",
        "castchequerplates",
        "castwallbox",
        "castbuckstay",
        "castgratebars",
        "castendplates",
        "castroundflanges",
        "castsquareflanges",
        "castcolumnbaseround",
        "castcolumnshaftround",
        "castcolumnheadround",
        "castcolumnbasesquare",
        "castcolumnshaftsquare",
        "castcolumnheadsquare",
        "castbracket",
        "castcasingplates",
        "castgrating",
        "caststanchions",
        "castnewels",
        "castlongflaskcopesideeast",
        "castlongflaskcopewest",
        "castlongflaskcopesidemiddle",
        "castlongflaskcopeendnorth",
        "castlongflaskcopeendsouth",
        "castlongflaskcopebar",
        "castlongflaskcopehinge",
        "castlongflaskcopeanchor",
        "castlongflaskdragside",
        "castlongflaskdragcornerl",
        "castlongflaskdragcornerr",
        "castlongflaskdragendnorth",
        "castlongflaskdragendsouth",
        "castlongflaskdragbar",
        "castbeam",
        "castpulley1",
        "castpulley2half",
        "castlinegearblank16",
        "castlinegearblank21",
        "castlinegearblank11",
      ],
      members.OrderBy(m =>
        PatternItemDefinitions.PatternTypes.ToList().IndexOf(m)
      )
    );
    foreach (string type in members) {
      JToken recipe = Assert.Single(RecipesOf(type));
      Assert.Equal(
        $"iiex:diagram-item-{DiagramItemDefinitions.PatternFamilies[type]}",
        (string)recipe["attributes"]!["diagram"]!
      );
    }
  }

  // Fails when a family member keeps a variant of its own: item-{type} then stays among the diagram types, at the DoesNotContain.
  [Fact]
  public void No_member_keeps_a_diagram_of_its_own() {
    string[] types = DiagramTypes();

    foreach (string type in BuiltMembers())
      Assert.DoesNotContain($"item-{type}", types);
    foreach (
      string family in new[]
      {
        "stock",
        "plate",
        "gearblank",
        "structural",
        "column",
        "longflaskcope",
      }
    )
      Assert.Contains($"item-{family}", types);
    Assert.DoesNotContain("item-cylinder", types);
    Assert.Equal(types.Length, types.Distinct().Count());
  }

  // Fails when a pipe pattern loses its ComponentDiagrams entry: it then crafts under an item-castpipe diagram of its own.
  [Theory]
  [InlineData("castpipestraight", 1, 2, 9)]
  [InlineData("castpipebend", 1, 3, 8)]
  [InlineData("castpipetjunction", 1, 4, 9)]
  [InlineData("castpipexjunction", 1, 6, 8)]
  [InlineData("castpipejunction", 1, 3, 7)]
  [InlineData("castpipecorner", 1, 3, 9)]
  [InlineData("castpipecap", 1, 8, 9)]
  public void Pipe_patterns_carve_under_the_pipe_cast_diagram(
    string type,
    int knife,
    int plank1,
    int plank2
  ) {
    JToken recipe = Assert.Single(RecipesOf(type));

    Assert.Equal(
      "iiex:diagram-pipe-cast",
      (string)recipe["attributes"]!["diagram"]!
    );
    Assert.DoesNotContain($"item-{type}", DiagramTypes());
    Assert.Equal(
      new PatternRecipeDefinitions.Layout(knife, plank1, plank2),
      PatternRecipeDefinitions.Layouts[type]
    );
  }

  // Fails when a lone casting is given a family or a layout: its diagram or its single plank cell then differs.
  [Theory]
  [InlineData("castshaft")]
  [InlineData("castingotmold")]
  public void A_lone_casting_keeps_its_own_diagram(string type) {
    JToken recipe = Assert.Single(RecipesOf(type));

    Assert.Equal(
      $"iiex:diagram-item-{type}",
      (string)recipe["attributes"]!["diagram"]!
    );
    Assert.Equal("P", (string)recipe["ingredientPattern"]!);
    Assert.Equal(2, (int)recipe["ingredients"]!["P"]!["quantity"]!);
    Assert.Contains($"item-{type}", DiagramTypes());
  }

  // Fails when the cast bowl's pattern is dropped from the shank ladle's component diagrams: it then falls back to item-castshankladle.
  [Fact]
  public void Shank_ladle_diagram_carves_its_bowl_pattern() {
    JToken recipe = Assert.Single(RecipesOf("castshankladle"));

    Assert.Equal(
      "iiex:diagram-shankladle",
      (string)recipe["attributes"]!["diagram"]!
    );
    Assert.Equal(
      ["shankladle"],
      DiagramItemDefinitions.PatternDiagrams("castshankladle")
    );
    Assert.DoesNotContain("item-castshankladle", DiagramTypes());
    Assert.Contains("shankladle", DiagramTypes());
  }

  // Fails when a flywheel casting, of the normal or the large wheel, is dropped from the flywheel diagram's patterns or planned by another diagram.
  [Fact]
  public void The_flywheel_castings_craft_under_the_flywheel_diagram_only() {
    Assert.Empty(RecipesOf("castflywheelsole"));
    foreach (string part in new[] { "standardsole", "boss", "spoke" }) {
      JToken recipe = Assert.Single(RecipesOf($"castflywheel{part}"));
      Assert.Equal(
        "iiex:diagram-mpenergy-flywheel",
        (string)recipe["attributes"]!["diagram"]!
      );
    }
    foreach (
      string part in new[]
      {
        "pedestal",
        "bearer",
        "endframe",
        "arm",
        "rim",
        "boss",
      }
    ) {
      JToken recipe = Assert.Single(RecipesOf($"castflywheellarge{part}"));
      Assert.Equal(
        "iiex:diagram-mpenergy-flywheel",
        (string)recipe["attributes"]!["diagram"]!
      );
    }
  }

  // Fails when two members of one diagram share a layout or one leaves a cell of the 3 x 3 grid unspanned: the diagram
  // would not sit in its centre. Members of other diagrams may share it; the diagram is an ingredient of the recipe.
  [Fact]
  public void Every_layout_is_distinct_within_its_diagram_and_spans_the_grid() {
    var layouts = PatternRecipeDefinitions.Layouts;
    foreach (
      var diagram in layouts
        .SelectMany(l =>
          DiagramItemDefinitions
            .PatternDiagrams(l.Key)
            .Select(d => (Diagram: d, Type: l.Key, Layout: l.Value))
        )
        .GroupBy(x => x.Diagram)
    ) {
      string[] laid =
      [
        .. diagram.Select(x =>
          PatternRecipeDefinitions.LayoutPattern(x.Layout)
        ),
      ];

      Assert.True(
        laid.Length == laid.Distinct().Count(),
        $"{diagram.Key} gives two of its patterns one layout"
      );
    }
    foreach (
      string pattern in layouts.Values.Select(
        PatternRecipeDefinitions.LayoutPattern
      )
    ) {
      string[] rows = pattern.Split(',');
      Assert.Equal('D', rows[1][1]);
      Assert.Equal(1, pattern.Count(c => c == 'K'));
      Assert.Equal(2, pattern.Count(c => c == 'P'));
      Assert.Contains(rows, r => r[0] != '_');
      Assert.Contains(rows, r => r[2] != '_');
      Assert.NotEqual("___", rows[0]);
      Assert.NotEqual("___", rows[2]);
    }
  }

  // Fails when two members of one family keep planks on the same cells: the bench, with the knife and the diagram
  // out of the bill, then lays one pattern for both.
  [Fact]
  public void Every_family_lays_a_pattern_of_its_own_per_member() {
    foreach (
      var family in DiagramItemDefinitions.PatternFamilies.GroupBy(p => p.Value)
    ) {
      string[] laid =
      [
        .. family.Select(p =>
          PatternRecipeDefinitions.BenchPattern(
            PatternRecipeDefinitions.Layouts[p.Key]
          )
        ),
      ];

      Assert.Equal(laid.Length, laid.Distinct().Count());
    }
  }

  // Fails when two patterns carved from one diagram lay their planks in the same shape, a translation of each other:
  // the 5 x 5 bench then crafts the first for both.
  [Fact]
  public void No_two_patterns_of_a_diagram_lay_planks_in_one_shape() {
    foreach (
      var diagram in Patterns()
        .Where(r => (int)r["width"]! == 3)
        .GroupBy(r => (string)r["attributes"]!["diagram"]!)
    ) {
      string[] shapes =
      [
        .. diagram.Select(r => PlankShape((string)r["ingredientPattern"]!)),
      ];

      Assert.True(
        shapes.Length == shapes.Distinct().Count(),
        $"{diagram.Key} carves two patterns from planks in one shape"
      );
    }
  }

  private static string PlankShape(string pattern) {
    var cells = pattern
      .Split(',')
      .SelectMany(
        (row, r) => row.Select((ch, c) => (r, c, ch)).Where(x => x.ch != '_')
      )
      .ToArray();
    int r0 = cells.Min(x => x.r);
    int c0 = cells.Min(x => x.c);

    return string.Join(
      ";",
      cells.Select(x => $"{x.r - r0},{x.c - c0}").Order()
    );
  }

  // Fails when the hand wheel's pattern is carved from any diagram but the breast wheel's, which serves the normal and
  // the large wheel alike, or from a second one that would give it two pattern recipes.
  [Fact]
  public void Hand_wheel_pattern_is_carved_from_the_breast_wheel_diagram() {
    string[] diagrams = DiagramItemDefinitions.ComponentDiagrams[
      "casthandwheel"
    ];

    Assert.Equal(["mpenergy-breastwheel"], diagrams);
  }

  // Fails when a family member has no layout, so a pattern type added to a family would craft in no shape.
  [Fact]
  public void Every_family_member_has_a_layout() {
    foreach (string type in DiagramItemDefinitions.PatternFamilies.Keys)
      Assert.True(
        PatternRecipeDefinitions.Layouts.ContainsKey(type),
        $"{type} has no layout"
      );
  }

  // Fails when a built member's recipe takes another pattern than its layout, or planks other than one per cell.
  [Fact]
  public void Each_built_member_recipe_is_its_layout() {
    foreach (string type in BuiltMembers()) {
      JToken recipe = Assert.Single(RecipesOf(type));

      Assert.Equal(
        PatternRecipeDefinitions.BenchPattern(
          PatternRecipeDefinitions.Layouts[type]
        ),
        (string)recipe["ingredientPattern"]!
      );
      Assert.Equal(3, (int)recipe["width"]!);
      Assert.Equal(3, (int)recipe["height"]!);
      Assert.Equal(1, (int)recipe["ingredients"]!["P"]!["quantity"]!);
    }
  }
}
