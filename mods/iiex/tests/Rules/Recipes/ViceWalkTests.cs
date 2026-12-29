using System.IO;
using System.Linq;
using System.Text.Json;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The vice set as the craft walk reaches it: each part from its smithing recipe and the vice from
/// the hand grid, with no row in <c>craft-walk.json</c> to excuse any.</summary>
[Collection(ItemViewsCollection.Name)]
public class ViceWalkTests {
  // A kind whose blocker is unreached gets no finding of its own, so the leg vice is checked through every
  // code its recipe chain needs.
  private static readonly string[] LegviceChain =
  [
    "iiex:legvice",
    "iiex:viceleg-fixed",
    "iiex:viceleg-hinged",
    "iiex:vicejaw",
    "iiex:vicescrew",
    "iiex:vicescrewblank",
    "iiex:vicespring",
    "iiex:bolt",
    "game:rod",
    "game:metalnailsandstrips",
  ];

  // Fails when a vice smithing or assembly recipe is dropped (the walk then reports the kind, or for the leg vice
  // any code of its chain, unreached) or when craft-walk.json holds a row for the kind.
  [Theory]
  [InlineData("iiex:viceleg-fixed")]
  [InlineData("iiex:viceleg-hinged")]
  [InlineData("iiex:vicejaw")]
  [InlineData("iiex:vicescrew")]
  [InlineData("iiex:vicescrewblank")]
  [InlineData("iiex:vicespring")]
  [InlineData("iiex:legvice")]
  public void The_walk_reaches_the_kind_from_its_recipe(string kind) {
    string[] named = kind == "iiex:legvice" ? LegviceChain : [kind];
    string[] findings =
    [
      .. CraftWalkGuards.WalkedResult.Findings.Where(f =>
        named.Any(f.Contains)
      ),
    ];

    Assert.Empty(findings);
    string[] rows =
    [
      .. JsonDocument
        .Parse(
          File.ReadAllText(
            Path.Combine(
              RepoPaths.Mod("iiex"),
              "tests",
              "Rules",
              "Lists",
              "craft-walk.json"
            )
          )
        )
        .RootElement.EnumerateObject()
        .Select(p => p.Name)
        .Where(k => k == kind || k.StartsWith(kind + "|")),
    ];
    Assert.Empty(rows);
  }

  // Fails when a vice order leaves the vice out of the slots its product comes out of: the part that feeds the next
  // route stays seated, and the walk gets its scrap alone and can lay no later bill.
  [Theory]
  [InlineData("iiex:gearblankbevel-turned")]
  [InlineData("iiex:gearblankbevel-bored")]
  [InlineData("iiex:gearblanksmall-drilled")]
  [InlineData("iiex:turnedrod-iron")]
  public void The_walk_takes_a_part_that_feeds_the_next_route(string part) {
    Assert.DoesNotContain(
      CraftWalkGuards.WalkedResult.Findings,
      f => f.Contains(part)
    );
    Assert.Contains(
      CraftWalkGuards.WalkedResult.Crafted,
      c => c.Output == part && c.Station.StartsWith("iiex:crafting-workbench")
    );
  }

  // Fails when an order's blank carries no pick of its route: the walk lays it bare, the first route that takes it is
  // worked, and the casting comes back.
  [Theory]
  [InlineData("iiex:workbench-vice/shaper-saddle")]
  [InlineData("iiex:workbench-vice/lathe-cross-slide")]
  [InlineData("iiex:workbench-vice/large-flywheel-boss")]
  [InlineData("iiex:workbench-vice/large-flywheel-boss-eye")]
  public void The_walk_works_each_route_of_a_shared_blank(string recipe) {
    Assert.DoesNotContain(
      CraftWalkGuards.WalkedResult.Findings,
      f => f.Contains(recipe)
    );
    Assert.Contains(
      CraftWalkGuards.WalkedResult.Crafted,
      c => c.Recipe == recipe && c.Station.StartsWith("iiex:crafting-workbench")
    );
  }
}
