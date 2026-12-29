using System.Linq;
using ExpandedLib.Checks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Tests.Setups;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling fettle's grid recipes and the bedding floor's burden declaration as iiex loads
/// beside the ore mods.</summary>
[Collection(SetupsCollection.Name)]
public class OtherModFettleTests {
  private const string Vanilla = "6 game:crushed-iron 4";

  private const string Em =
    "6 em:crushed-ore-hematite 4,6 em:crushed-ore-limonite 4,6 em:crushed-ore-magnetite 4";

  private const string Story =
    "6 industrialstory:crushed-hematite 4,6 industrialstory:crushed-magnetite 4,"
    + "6 industrialstory:roasted-crushed-iron 4";

  // Fails when a compat patch loses a recipe or changes a count, or when the mod system declares the burden
  // from an ore the mod set does not take.
  [Theory]
  [InlineData("", Vanilla, "game:crushed-iron")]
  [InlineData("em", Vanilla + "," + Em, "em:crushed-ore-hematite")]
  [InlineData(
    "industrialstory",
    Vanilla + "," + Story,
    "industrialstory:crushed-hematite"
  )]
  [InlineData(
    "em,industrialstory",
    Vanilla + "," + Em + "," + Story,
    "industrialstory:crushed-hematite"
  )]
  public void Each_mod_set_makes_fettle_from_its_own_crushed_ore(
    string mods,
    string recipes,
    string burdenOre
  ) {
    var world = new TestWorld();
    foreach (
      string mod in mods.Split(
        ',',
        System.StringSplitOptions.RemoveEmptyEntries
      )
    )
      world.Mods.Add(mod, "1.0.0");
    try {
      world.LoadAssets(RepoPaths.Mod("iiex"));
      string declared = ExlibChecks
        .Produced()
        .Single(d =>
          d.Code == "iiex:burden" && d.At == "iiex:ore-beddingfloor-*"
        )
        .From[0];
      JArray loaded = JArray.Parse(
        world
          .Api.Assets.Get(
            new AssetLocation("iiex", "recipes/grid/puddlingfettle.json")
          )
          .ToText()
      );

      Assert.Equal(
        recipes.Split(',').Order(),
        loaded
          .Select(r =>
            $"{r["ingredients"]!["F"]!["quantity"]} {r["ingredients"]!["F"]!["code"]} {r["output"]!["quantity"]}"
          )
          .Order()
      );
      Assert.Equal(burdenOre, declared);
    } finally {
      world.Dispose();
      ItemViewsCollection.Reseed();
    }
  }
}
