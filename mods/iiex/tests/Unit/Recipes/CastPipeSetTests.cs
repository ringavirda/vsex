using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Grid.Networks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cast main's pipe parts at the bench: the parts as poured laid as the cast set, with no drilling or gauging step.</summary>
public class CastPipeSetTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(CastPipeRecipeDefinitions).Assembly;

  private static IEnumerable<ExRecipeDef> Defs(string code) =>
    DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExRecipeDef>()
      .Where(d => d.Code == code);

  private static JObject[] Grids(string code) =>
    [.. ((JArray)Defs(code).Single().ToJson()).Cast<JObject>()];

  // Fails when a set member takes another part than its own cast one (mutant: the straight's ingredient set to the bend).
  [Theory]
  [InlineData("Straight", "straight")]
  [InlineData("Bend", "bend")]
  [InlineData("TJunction", "tjunction")]
  [InlineData("XJunction", "xjunction")]
  [InlineData("Junction", "junction")]
  [InlineData("Corner", "corner")]
  public void Cast_piping_takes_the_cast_pipe(string name, string shape) {
    JObject grid = Assert.Single(
      Grids("pipes-cast"),
      g => (string)g["name"]! == $"Cast Piping ({name})"
    );

    Assert.Equal(
      $"iiex:castpipe-{shape}",
      (string)grid["ingredients"]!["C"]!["code"]!
    );
  }

  // Fails when a craft takes other than a part a segment (mutant: the cross yields 2 and takes 4).
  [Theory]
  [InlineData("Straight", 2)]
  [InlineData("Bend", 2)]
  [InlineData("TJunction", 3)]
  [InlineData("XJunction", 4)]
  [InlineData("Junction", 6)]
  [InlineData("Corner", 3)]
  public void A_craft_takes_a_part_a_segment(string name, int segments) {
    JObject grid = Assert.Single(
      Grids("pipes-cast"),
      g => (string)g["name"]! == $"Cast Piping ({name})"
    );
    string pattern = (string)grid["ingredientPattern"]!;

    Assert.Equal(segments, (int)grid["output"]!["quantity"]!);
    Assert.Equal(segments, pattern.Count(c => c == 'C'));
    Assert.Equal(1, (int)grid["ingredients"]!["C"]!["quantity"]!);
  }

  // Fails when two members lay one layout (mutant: the tee's slot 17 dropped, which makes its cells the straight's).
  [Fact]
  public void The_cast_members_lay_distinct_layouts() {
    string[] patterns =
    [
      .. Grids("pipes-cast")
        .Where(g => ((string)g["name"]!).StartsWith("Cast Piping"))
        .Select(g => (string)g["ingredientPattern"]!),
    ];

    Assert.Equal(6, patterns.Length);
    Assert.Equal(6, patterns.Distinct().Count());
  }

  // Fails when the set spends its diagram (mutant: consumeDiagram true) or names another.
  [Fact]
  public void The_cast_set_keeps_its_diagram() {
    JObject[] members =
    [
      .. Grids("pipes-cast")
        .Where(g => ((string)g["name"]!).StartsWith("Cast Piping")),
    ];

    Assert.Equal(6, members.Length);
    Assert.All(
      members,
      g => {
        Assert.Equal(
          "iiex:diagram-pipe-cast",
          (string)g["attributes"]!["diagram"]!
        );
        Assert.False((bool)g["attributes"]!["consumeDiagram"]!);
      }
    );
  }

  // Fails when the tee's or cross's placed shape carries a joint element (mutant: the Joint groups restored in the runtime tee).
  [Theory]
  [InlineData("tjunction")]
  [InlineData("xjunction")]
  [InlineData("junction")]
  [InlineData("corner")]
  public void Tee_and_cross_show_no_joint(string shape) {
    JObject json = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "pipe",
          "cast",
          $"{shape}.json"
        )
      )
    );

    Assert.DoesNotContain(
      json["elements"]!.Select(e => (string)e["name"]!),
      n => n.StartsWith("Joint")
    );
  }

  // Fails when a drilled cast pipe item or its drilling recipe survives, or a cast pipe sequence drills or gauges a bore.
  [Fact]
  public void No_cast_pipe_has_a_drilling_route() {
    Assert.DoesNotContain(
      DefinitionGoldens.Collect("iiex", Iiex).OfType<ExItemDef>(),
      d => d.Code.StartsWith("castpipe-") && d.Code.EndsWith("-drilled")
    );
    Assert.Empty(Defs("castpipedrilled"));

    JObject[] cast =
    [
      .. (
        (JArray)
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
      )
        .Cast<JObject>()
        .Where(q => ((string)q["recipe"]!).Contains("cast pip")),
    ];

    Assert.Equal(7, cast.Length);
    Assert.DoesNotContain(
      cast.SelectMany(q => (JArray)q["steps"]!),
      s =>
        ((string?)s["tool"])?.StartsWith("iiex:handdrill") == true
        || ((string?)s["tool"])?.StartsWith("iiex:calipers") == true
    );
  }
}
