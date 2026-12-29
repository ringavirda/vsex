using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Beds;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using Vintagestory.API.Config;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>What the player reads of iiex's items and blocks, in the real en, ru and uk files, shows no lang
/// key, no code with a domain, no wildcard and no unfilled argument.</summary>
[Collection(IiexWorldCollection.Name)]
[GuardOf(typeof(RawTextLaw), nameof(RawTextLaw.Handbook))]
[GuardOf(typeof(RawTextLaw), nameof(RawTextLaw.Placed))]
public class RawTextGuards(IiexWorld shared, ITestOutputHelper output)
  : IClassFixture<IiexWorld> {
  // Fails when a name, a held tooltip or a handbook page of an iiex item or block shows a raw code.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Items_and_blocks_read_clean_in_the_handbook(string locale) {
    using var _ = RealLang.Use(locale);
    BlockLaws.Law law = RawTextLaw.Handbook(shared.World, "iiex");
    Premise.NotEmpty(Enumerable.Range(0, law.Cases), "iiex collectibles read");
    output.WriteLine(law.ToString());
    Assert.True(
      law.Findings.Count == 0,
      string.Join("\n", law.Findings.Distinct())
    );
  }

  // Fails when the placed name, info, help or construction line of an iiex block shows a raw code.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Placed_blocks_read_clean(string locale) {
    using var _ = RealLang.Use(locale);
    BlockLaws.Law law = RawTextLaw.Placed(
      shared.World,
      "iiex",
      2,
      BlockInfoCostGuards.NotPlaceable,
      BlockInfoCostGuards.NotCompletable
    );
    Premise.NotEmpty(Enumerable.Range(0, law.Cases), "iiex blocks placed");
    output.WriteLine(law.ToString());
    Assert.True(
      law.Findings.Count == 0,
      string.Join("\n", law.Findings.Distinct())
    );
  }

  // Fails when a lang key the rolling mill, the flask pit and the diagram list compose from a closed set of
  // codes has no exact entry in a language: Lang.Get does not read a wildcard entry.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Composed_keys_have_an_exact_entry(string locale) {
    using var _ = RealLang.Use(locale);
    var routes = new ProcessRouteRegistry();
    foreach (ProcessRoute route in ProcessRouteSeeds.Shipped())
      routes.Contribute(route);
    var keys = new SortedSet<string>();
    foreach ((string type, RollSetSpec spec) in ShippedRollSets.Specs) {
      keys.Add("iiex:rollingmill-set-" + type);
      foreach (string form in spec.Accepts)
        if (MillSchedule.For(spec, form, routes) != null)
          keys.Add(
            "iiex:rollingmill-form-" + (form.StartsWith("pile") ? "pile" : form)
          );
    }
    foreach (PitForm form in FlaskPits.Of(shared.World.World))
      keys.Add(form.Name);
    foreach (string trade in DiagramTypes.TradeCodes)
      keys.Add("iiex:diagramtrade-" + trade);
    foreach (string side in new[] { "north", "east", "south", "west" })
      keys.Add("iiex:rollingmill-side-" + side);
    foreach (
      string side in new[]
      {
        "north",
        "east",
        "south",
        "west",
        "up",
        "down",
        "and",
      }
    )
      keys.Add("iiex:linegear-side-" + side);
    Premise.NotEmpty(keys, "composed keys");
    string[] missing = [.. keys.Where(k => !Lang.HasTranslation(k, false))];
    Assert.True(missing.Length == 0, string.Join("\n", missing));
  }
}
