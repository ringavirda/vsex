using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Pipes;
using IronIndustryExpanded.BlockNetworkPipe;
using IronIndustryExpanded.BlockNetworkPipe.Blocks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The valve widens from cast-only to both tiers, art aside. The mechanism is
/// unchanged; only the def's <c>tier</c> group and its per-tier shape rows are new.
/// </summary>
public class RivetedTierTests {
  private static readonly string[] Orientations =
  [
    "ns",
    "we",
    "ud",
    "sn",
    "ew",
    "du",
  ];

  [Fact]
  public void The_valve_declares_both_tiers() {
    ExBlockDef def = BlockValve.Definitions("iiex").Single();
    var tier = def.VariantGroups.Single(g => g.Name == "tier");

    Assert.Equal(
      new[] { BlockPipe.CastTier, BlockPipe.RivetedTier },
      tier.States
    );
  }

  /// <summary>Every riveted row points at the riveted shape and turns exactly as far as the cast row
  /// for the same orientation and turn.</summary>
  [Fact]
  public void The_valves_riveted_rows_match_the_cast_rotations() =>
    AssertRivetedMatchesCast(BlockValve.Definitions, "valve");

  private static void AssertRivetedMatchesCast(
    System.Func<
      string,
      System.Collections.Generic.IEnumerable<ExBlockDef>
    > definitions,
    string name
  ) {
    JObject shapes = (JObject)
      definitions("iiex").Single().ToJson()["shapebytype"]!;

    foreach (string orientation in Orientations)
      foreach (string turn in PipeTurns.Across(orientation)) {
        JToken cast = shapes[
          $"*-{BlockPipe.CastTier}-{name}-{orientation}-{turn}"
        ]!;
        JToken riveted = shapes[
          $"*-{BlockPipe.RivetedTier}-{name}-{orientation}-{turn}"
        ]!;

        Assert.Equal($"iiex:pipe/riveted/{name}", (string)riveted["base"]!);
        Assert.Equal((int?)cast["rotateX"], (int?)riveted["rotateX"]);
        Assert.Equal((int?)cast["rotateY"], (int?)riveted["rotateY"]);
        Assert.Equal((int?)cast["rotateZ"], (int?)riveted["rotateZ"]);
      }
  }
}
