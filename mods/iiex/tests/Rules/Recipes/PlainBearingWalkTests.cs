using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The plain bearing and its bush as the craft walk reaches them.</summary>
[Collection(ItemViewsCollection.Name)]
public class PlainBearingWalkTests {
  // Fails when the bearing's grid recipe has a second form, or none the walk can craft.
  [Fact]
  public void The_walk_crafts_the_plain_bearing_through_its_one_recipe() {
    CraftWalk.Result walked = CraftWalkGuards.WalkedResult;

    Assert.Empty(walked.Findings.Where(f => f.Contains("bearing-plain")));
    Assert.Single(
      walked.Crafted,
      c =>
        c.Output == "iiex:bearing-plain"
        && c.Recipe == "iiex:plain bearing"
        && c.Station.StartsWith("iiex:crafting-workbench")
    );
  }

  // Fails when the bush's vice route is dropped: the walk then names the bush unreached.
  [Fact]
  public void A_bush_is_reached_before_the_lathe() {
    CraftWalk.Result walked = CraftWalkGuards.WalkedResult;

    Assert.Empty(
      walked.Findings.Where(f =>
        f.Contains("bush") || f.Contains("lathespindle")
      )
    );
    Assert.Contains(
      walked.Crafted,
      c =>
        c.Output == "iiex:pattern-bushblankbrass"
        && c.Station.StartsWith("iiex:crafting-workbench")
    );
  }
}
