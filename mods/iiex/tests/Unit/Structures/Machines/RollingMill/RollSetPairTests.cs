using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.MachineParts;
using IronIndustryExpanded.Recipes.Grid.Machines;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The roll sets as the bench pairs them from the lathe's rolls: which two rolls make which set, and
/// what a set is worth.</summary>
public class RollSetPairTests {
  private static JObject Pairing(string name) =>
    RollSetRecipeDefinitions
      .Definitions("iiex")
      .Single()
      .ToJson()
      .Children<JObject>()
      .Single(r => (string?)r["name"] == name);

  private static string Ingredient(JObject recipe, string key) =>
    (string)recipe["ingredients"]![key]!["code"]!;

  private static int Units(string code) {
    ExItemDef def = LatheTurnedItemDefinitions
      .Definitions("iiex")
      .Single(d => d.Code == code);
    return (int)def.ToJson()["attributes"]!["materialUnits"]!;
  }

  // Fails when two bottoms, or a top and a bottom of another set, make the flat set.
  [Fact]
  public void A_top_and_a_bottom_pair_into_a_set() {
    foreach (string type in new[] { "flat", "grooved" }) {
      string name = type == "flat" ? "Roll Set, Flat" : "Roll Set, Grooved";
      JObject recipe = Pairing(name);

      Assert.Equal($"iiex:roll-{type}-top", Ingredient(recipe, "T"));
      Assert.Equal($"iiex:roll-{type}-bottom", Ingredient(recipe, "B"));
      Assert.Equal($"iiex:rollset-{type}", (string)recipe["output"]!["code"]!);
    }
  }

  // Fails when the wide set is paired from anything but two wide rolls.
  [Fact]
  public void Two_flatwide_rolls_make_the_wide_set() {
    JObject recipe = Pairing("Roll Set, Wide Flat");

    Assert.Equal("iiex:roll-flatwide", Ingredient(recipe, "T"));
    Assert.Equal("iiex:roll-flatwide", Ingredient(recipe, "B"));
    Assert.Equal("iiex:rollset-flatwide", (string)recipe["output"]!["code"]!);
  }

  // Fails when a roll set recipe gets a bench sequence again.
  [Fact]
  public void The_bench_joins_a_set_with_no_steps() {
    JsonArray sequences = JsonNode.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "config",
          "craftsequences",
          "workbench.json"
        )
      )
    )!["sequences"]!.AsArray();

    Assert.DoesNotContain(
      sequences,
      s => ((string)s!["recipe"]!).StartsWith("iiex:roll set")
    );
  }

  // Fails when a set is worth other units than its two rolls together.
  [Fact]
  public void A_set_holds_its_rolls_units() {
    JObject byType = (JObject)
      RollSetItemDefinitions.Definitions("iiex").Single().ToJson()[
        "attributesByType"
      ]!;
    var rolls = new Dictionary<string, string[]> {
      ["flat"] = ["roll-flat-top", "roll-flat-bottom"],
      ["grooved"] = ["roll-grooved-top", "roll-grooved-bottom"],
      ["flatwide"] = ["roll-flatwide", "roll-flatwide"],
    };

    foreach ((string type, string[] pair) in rolls)
      Assert.Equal(
        pair.Sum(Units),
        (int)byType[$"*-{type}"]!["materialUnits"]!
      );
  }
}
