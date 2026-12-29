using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The six cast-iron column blocks: their parts, what is solid, their weight, and the bench work that bolts each up.</summary>
public class StructuralColumnTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  private static JObject Column() =>
    (JObject)
      DefinitionGoldens
        .Collect("iiex", Iiex)
        .OfType<ExBlockDef>()
        .Single(d => d.Code == "castiron-column")
        .ToJson();

  private static JObject Recipe(string name) =>
    (JObject)
      (
        (JArray)
          DefinitionGoldens
            .Collect("iiex", Iiex)
            .OfType<ExRecipeDef>()
            .Single(d => d.Code == "castironcolumn")
            .ToJson()
      ).Single(r => (string?)r["name"] == name);

  private static JObject Sequence(string recipe) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "config",
          "craftsequences",
          "workbench.json"
        )
      )
    )["sequences"]!
      .OfType<JObject>()
      .Single(q => (string?)q["recipe"] == recipe);

  [Fact]
  // Fails when the column loses a section or a part, or gains one (mutant: the shaft part dropped from the variant group).
  public void The_column_is_two_sections_of_three_parts() {
    JArray groups = (JArray)Column()["variantgroups"]!;
    string[] States(string code) =>
      [
        .. groups.Single(g => (string?)g["code"] == code)["states"]!.Select(t =>
          (string)t!
        ),
      ];

    Assert.Equal(["round", "square"], States("section"));
    Assert.Equal(["base", "shaft", "head"], States("part"));
  }

  [Theory]
  [InlineData("round", "base", "down")]
  [InlineData("square", "base", "down")]
  [InlineData("round", "head", "up")]
  [InlineData("square", "head", "up")]
  [InlineData("round", "shaft", null)]
  [InlineData("square", "shaft", null)]
  // Fails when a base is solid anywhere but its underside, a head anywhere but its top, or a shaft anywhere (mutant: the head declares down instead of up).
  public void Only_a_bases_underside_and_a_heads_top_are_solid(
    string section,
    string part,
    string? solid
  ) {
    JObject faces = (JObject)
      Column()["sidesolidByType"]![$"*-{section}-{part}"]!;

    Assert.False((bool)faces["all"]!);
    Assert.Equal(
      solid is null ? [] : new[] { solid },
      faces.Properties().Where(p => p.Name != "all").Select(p => p.Name)
    );
    if (solid is not null)
      Assert.True((bool)faces[solid]!);
  }

  [Theory]
  [InlineData("round", "base", 820)]
  [InlineData("round", "shaft", 527)]
  [InlineData("round", "head", 916)]
  [InlineData("square", "base", 909)]
  [InlineData("square", "shaft", 665)]
  [InlineData("square", "head", 1079)]
  // Fails when a column block weighs other than its casting and its flange rings (mutant: a shaft block counts one flange).
  public void A_column_block_weighs_its_casting_and_flanges(
    string section,
    string part,
    int units
  ) {
    Assert.Equal(
      units,
      (int)
        Column()["attributes"]!["materialUnitsByType"]![$"*-{section}-{part}"]!
    );
  }

  [Theory]
  [InlineData("round", "base", 1)]
  [InlineData("round", "shaft", 2)]
  [InlineData("round", "head", 1)]
  [InlineData("square", "base", 1)]
  [InlineData("square", "shaft", 2)]
  [InlineData("square", "head", 1)]
  // Fails when a column part is bolted from other than its casting and its section's flange rings, a shaft taking two and the others one (mutant: the shaft recipe takes one flange).
  public void A_column_part_takes_its_casting_and_its_flanges(
    string section,
    string part,
    int flanges
  ) {
    JObject grid = Recipe(
      $"Cast-Iron {char.ToUpper(section[0])}{section[1..]} Column {char.ToUpper(part[0])}{part[1..]}"
    );
    JObject ingredients = (JObject)grid["ingredients"]!;

    Assert.Equal(
      $"iiex:castiron-column-{section}-{part}",
      (string)grid["output"]!["code"]!
    );
    Assert.Equal(2, ingredients.Count);
    Assert.Equal(
      $"iiex:castcolumn-{section}-{part}",
      (string)ingredients["C"]!["code"]!
    );
    Assert.Equal(1, (int?)ingredients["C"]!["quantity"] ?? 1);
    Assert.Equal(
      $"iiex:castflange-{section}",
      (string)ingredients["F"]!["code"]!
    );
    Assert.Equal(flanges, (int)ingredients["F"]!["quantity"]!);
  }

  [Theory]
  [InlineData("round", "base", 1)]
  [InlineData("round", "shaft", 2)]
  [InlineData("round", "head", 1)]
  [InlineData("square", "base", 1)]
  [InlineData("square", "shaft", 2)]
  [InlineData("square", "head", 1)]
  // Fails when a column part takes other than one wrench step a flange ring (mutant: the shaft's second step is the hammer).
  public void A_column_part_takes_a_wrench_step_a_flange(
    string section,
    string part,
    int steps
  ) {
    JObject[] seq =
    [
      .. Sequence($"iiex:cast-iron {section} column {part}")[
        "steps"
      ]!.OfType<JObject>(),
    ];

    Assert.Equal(steps, seq.Length);
    Assert.All(seq, s => Assert.Equal("game:wrench-*", (string)s["tool"]!));
  }
}
