using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling roof's construction: the arch laid in three paid courses on a timber centring that the
/// last stage strikes, returning its planks.</summary>
public class PuddlingRoofStagesTests {
  private static JArray Stages() =>
    DefinitionStages.Of(BlockPuddlingRoof.Definitions("iiex").Single());

  private static string[] Names(JToken stage, string key) =>
    [.. ((JArray?)stage[key] ?? []).Select(e => (string)e!)];

  [Fact]
  // Fails when the strike stage loses its planks (Returns removed from the stage), changes their count or code,
  // leaves the centring standing, or is struck with the hammer and its anvil sound.
  public void The_strike_returns_the_centring_planks_and_removes_the_centring() {
    JToken strike = Stages().Last();

    JToken returned = Assert.Single((JArray)strike["returnStacks"]!);
    Assert.Equal("game:plank-oak", (string)returned["code"]!);
    Assert.Equal(3, (int)returned["quantity"]!);
    Assert.Equal(["Centring"], Names(strike, "removeElements"));
    Assert.Equal("game:crowbar-*", (string)strike["tool"]!);
    Assert.Equal("game:sounds/block/planks", (string)strike["sound"]!);
    Assert.Null(strike["requireStacks"]);
  }

  [Fact]
  // Fails when a course group is dropped, doubled or moved, or the centring is not drawn with the first stage.
  public void The_stages_reveal_every_drawn_group_once_and_the_centring_first() {
    JArray stages = Stages();
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "furnace",
      "puddlingroof.json"
    );
    string[] drawn =
    [
      .. ((JArray)JObject.Parse(File.ReadAllText(path))["elements"]!).Select(
        e => (string)e["name"]!
      ),
    ];

    Assert.Equal(["Stage0", "Centring"], Names(stages[0], "addElements"));
    Assert.Equal(["Stage1"], Names(stages[1], "addElements"));
    Assert.Equal(["Stage2"], Names(stages[2], "addElements"));
    Assert.Equal(["Stage3"], Names(stages[3], "addElements"));
    Assert.Equal(5, stages.Count);
    string[] expected = ["Stage0", "Stage1", "Stage2", "Stage3", "Centring"];
    Assert.Equal(expected.Order(), drawn.Order());
  }

  [Fact]
  // Fails when a course's brick count follows the page's 4/6/6 instead of the drawing's 5/6/4, or a course drops its mortar.
  public void The_courses_pay_the_drawing_s_bricks_and_a_mortar_each() {
    JArray stages = Stages();
    var paid = new[] { 5, 6, 4 };
    for (int i = 0; i < 3; i++) {
      Dictionary<string, int> bill = (
        (JArray)stages[i + 1]["requireStacks"]!
      ).ToDictionary(t => (string)t["code"]!, t => (int)t["quantity"]!);
      Assert.Equal(
        new Dictionary<string, int> {
          ["game:refractorybrick-fired-*"] = paid[i],
          ["game:mortar"] = 1,
        },
        bill
      );
    }
  }
}
