using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The long flask's body rising in stages: the bed, then the bars, the west side, the east side and each end
/// paid in castings, each revealing only its own part of the drawing.</summary>
public class LongFlaskStagesTests {
  private static JArray Stages() =>
    DefinitionStages.Of(BlockSandCastingLongFlask.Definitions("iiex").Single());

  private static string[] Added(JToken stage) =>
    [.. ((JArray?)stage["addElements"] ?? []).Select(e => (string)e!)];

  private static JObject[] Drawing() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "casting",
      "sandcastinglongflask.json"
    );
    return
    [
      .. (
        (JArray)JObject.Parse(File.ReadAllText(path))["elements"]!
      ).Cast<JObject>(),
    ];
  }

  private static Dictionary<string, int> Paid(JToken stage) =>
    ((JArray?)stage["requireStacks"] ?? []).ToDictionary(
      t => (string)t["code"]!,
      t => (int)t["quantity"]!
    );

  [Fact]
  // Fails when the first stage reveals the bars, a side or an end with the bed (the later stages' groups in the first stage),
  // or its sand is not the one block the click pays.
  public void The_first_stage_reveals_only_the_bed_for_one_sand() {
    JArray stages = Stages();

    Assert.Equal(["Bed"], Added(stages[0]));
    Assert.Equal(
      BlockSandCastingLongFlask.BedSand,
      (int)stages[0]["requireStacks"]![0]!["quantity"]!
    );
  }

  [Fact]
  // Fails when a bars, side or end group is dropped, doubled or moved to another stage.
  public void The_drag_stages_reveal_the_bars_the_sides_and_the_ends() {
    JArray stages = Stages();

    Assert.Equal(["Bars"], Added(stages[1]));
    Assert.Equal(["SideW"], Added(stages[2]));
    Assert.Equal(["SideE"], Added(stages[3]));
    Assert.Equal(["EndN"], Added(stages[4]));
    Assert.Equal(["EndS"], Added(stages[5]));
  }

  [Fact]
  // Fails when the stages leave a drawn body group out or reveal one twice.
  public void The_stages_reveal_every_drawn_body_group_once() {
    string[] drawn =
    [
      .. Drawing()
        .Select(e => (string)e["name"]!)
        .Where(n => n != "CopeGear" && n != "Cope"),
    ];
    string[] added = [.. Stages().Take(6).SelectMany(Added)];

    Assert.Equal(drawn.Order(), added.Order());
  }

  [Fact]
  // Fails when a drag casting is left out of the bill of the stage that raises it (one piece short, a side without a corner).
  public void The_drag_stages_pay_the_six_pieces_in_the_counts_of_a_flask() {
    JArray stages = Stages();

    Assert.Equal(
      new Dictionary<string, int> { ["iiex:cast-longflask-dragbar"] = 4 },
      Paid(stages[1])
    );
    foreach (int side in new[] { 2, 3 })
      Assert.Equal(
        new Dictionary<string, int> {
          ["iiex:cast-longflask-dragside"] = 3,
          ["iiex:cast-longflask-dragcornerl"] = 1,
          ["iiex:cast-longflask-dragcornerr"] = 1,
          ["iiex:bolt"] = 1,
        },
        Paid(stages[side])
      );
    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:cast-longflask-dragendnorth"] = 1,
        ["iiex:bolt"] = 1,
      },
      Paid(stages[4])
    );
    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:cast-longflask-dragendsouth"] = 1,
        ["iiex:bolt"] = 1,
      },
      Paid(stages[5])
    );
    Assert.All(stages.Take(6), st => Assert.Null(st["tool"]));
  }

  [Fact]
  // Fails when the cope's stages shift: the castings after the drag, the gear stage last.
  public void The_cope_stages_follow_the_drag() {
    JArray stages = Stages();

    Assert.Equal(8, stages.Count);
    Assert.Equal(
      "iiex:cast-longflask-copesideeast",
      (string)((JArray)stages[6]["requireStacks"]!)[0]["code"]!
    );
    Assert.Equal(
      BlockSandCastingLongFlask.CopeStage,
      (string)stages[^1]["name"]!
    );
  }

  [Fact]
  // Fails when the cope's casting stage drops the two middle sides (count 0) or keeps the 2 x 4's three bars.
  public void The_cope_stage_pays_two_middle_sides_and_four_bars_among_fifteen_castings() {
    var paid = ((JArray)Stages()[6]["requireStacks"]!).ToDictionary(
      t => (string)t["code"]!,
      t => (int)t["quantity"]!
    );

    Assert.Equal(2, paid["iiex:cast-longflask-copesidemiddle"]);
    Assert.Equal(4, paid["iiex:cast-longflask-copebar"]);
    Assert.Equal(15, paid.Values.Sum());
  }

  [Fact]
  // Fails when the gear stage bills the cope's eight drawn bolts as eight bolt items, or as two bundles, instead of one bundle.
  public void The_gear_stage_pays_the_cope_bolts_as_one_bundle_and_four_rods() {
    Assert.Equal(
      new Dictionary<string, int> { ["iiex:bolt"] = 1, ["game:rod-iron"] = 4 },
      Paid(Stages()[^1])
    );
  }
}
