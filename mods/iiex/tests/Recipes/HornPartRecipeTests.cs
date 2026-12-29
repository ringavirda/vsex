using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Grid.Furnaces;
using IronIndustryExpanded.Recipes.Grid.Networks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The two parts the cast anvil's horn makes are taken by a recipe each: the cupola hat from its cone, the
/// riveted shank ladle from its bowl.</summary>
public class HornPartRecipeTests {
  private static JToken Recipe(ExRecipeDef[] defs, string name) =>
    defs.SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
      .First(r => (string)r["name"]! == name);

  private static JToken Sequence(string recipe) =>
    (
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
    ).First(s => (string)s["recipe"]! == recipe);

  // Fails when the hat's cone recipe takes plates or rods in place of the cone, takes other than four strips, or
  // stops making the hat.
  [Fact]
  public void The_hat_is_made_from_the_cone_and_four_strips() {
    JToken r = Recipe(
      [.. HoopedBrickRecipeDefinitions.Definitions("iiex")],
      "Cupola Hat (from the Cone)"
    );

    Assert.Equal("iiex:cupolahat", (string)r["output"]!["code"]!);
    Assert.Equal(
      "iiex:cupolahat-cone",
      (string)r["ingredients"]!["C"]!["code"]!
    );
    Assert.Equal(
      "game:metalnailsandstrips-*",
      (string)r["ingredients"]!["S"]!["code"]!
    );
    Assert.Equal(4, (int)r["ingredients"]!["S"]!["quantity"]!);
  }

  // Fails when the cone's recipe has no bench sequence by its name, or the legs take other than two hammer hits.
  [Fact]
  public void The_hat_from_the_cone_rivets_its_legs_in_two_hits() {
    JToken steps = Sequence("iiex:cupola hat (from the cone)")["steps"]!;

    JToken step = Assert.Single(steps);
    Assert.Equal(2, (int)step["hits"]!);
    Assert.Equal("game:hammer-*", (string)step["tool"]!);
  }

  // Fails when the hat's bench raise is cut back to 3 hits, or the raise stops being the hammer's first step.
  [Fact]
  public void The_hat_is_raised_at_the_bench_in_ten_hits_then_riveted() {
    JToken steps = Sequence("iiex:cupola hat")["steps"]!;

    Assert.Equal(2, steps.Count());
    Assert.Equal("game:hammer-*", (string)steps[0]!["tool"]!);
    Assert.Equal(10, (int)steps[0]!["hits"]!);
    Assert.Equal(2, (int)steps[1]!["hits"]!);
  }

  // Fails when the riveted ladle takes a plate in place of the bowl.
  [Fact]
  public void The_riveted_ladle_takes_the_bowl_and_no_plate() {
    JToken r = Recipe(
      [.. MoltenRecipeDefinitions.Definitions("iiex")],
      "Shank Ladle (Riveted)"
    );

    Assert.Equal(
      "iiex:shankladle-bowl",
      (string)r["ingredients"]!["P"]!["code"]!
    );
  }

  // Fails when the riveted ladle's sequence still hammers a plate into a bowl before the shank.
  [Fact]
  public void The_riveted_ladle_has_no_step_that_shapes_the_bowl() {
    JToken steps = Sequence("iiex:shank ladle (riveted)")["steps"]!;

    Assert.Equal(2, steps.Count());
    Assert.Equal("iiex:craftstep-shankladle-1", (string)steps[0]!["help"]!);
  }
}
