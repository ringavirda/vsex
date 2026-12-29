using System;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Compat;
using IronIndustryExpanded.Tests.Setups;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What Geology Additions' bog iron stone crushes into beside each ore mod, and that the shipped
/// roles take it as iron ore.</summary>
[Collection(SetupsCollection.Name)]
public sealed class BogIronTests : IDisposable {
  public void Dispose() {
    MaterialRoleSeeds.SeedIiexDefaults();
    FuelBedSeeds.SeedIiexFuels();
    FuelRoleProbe.Register();
    StockFormSeeds.SeedIiexStockForms();
    ProcessRouteSeeds.SeedIiexRoutes();
    CastingJobSeeds.SeedShared();
    MoldFitSeeds.SeedIiexMoldFits();
    PipeTestWorld.SeedTiers();
  }

  // vanilla's stone item after the game's patch loader has run iiex's patches beside `mods`.
  private static JObject Stone(string[] mods) {
    using var world = new TestWorld();
    foreach (string mod in mods)
      world.Mods.Add(mod, "1.0.0");
    world.LoadAssets(RepoPaths.Mod("iiex"));
    return JObject.Parse(
      world
        .Api.Assets.Get(
          new AssetLocation("game", "itemtypes/resource/stone.json")
        )
        .ToText()
    );
  }

  private static string[] Split(string list) =>
    list.Split(',', StringSplitOptions.RemoveEmptyEntries);

  // `ore` is what reaches the bedding floor: Industrial Story roasts the nugget and crushes it one for one.
  [Theory]
  [InlineData("", "game:crushed-iron", "game:crushed-iron")]
  [InlineData("em", "em:crushed-ore-limonite", "em:crushed-ore-limonite")]
  [InlineData(
    "industrialstory",
    "game:nugget-limonite",
    "industrialstory:roasted-crushed-iron"
  )]
  [InlineData(
    "em,industrialstory",
    "game:nugget-limonite",
    "industrialstory:roasted-crushed-iron"
  )]
  public void Bog_iron_crushes_to_two_and_a_half_pieces_of_limonite_ore(
    string others,
    string crushed,
    string ore
  ) {
    string[] mods = ["geoaddons", .. Split(others)];
    JObject stone = Stone(mods);
    OtherModIronTests.LoadShippedRoles(string.Join(',', mods));

    JToken props = stone["crushingPropsByType"]!["stone-bogiron"]!;

    Assert.Equal(crushed, (string?)props["crushedStack"]!["code"]);
    Assert.Equal(2.5, (double)props["quantity"]!["avg"]!, 3);
    Assert.Equal(3, (int)props["hardnessTier"]!);
    Assert.NotNull(stone["crushingPropsByType"]!["*-bauxite"]);
    Assert.True(IronOreCompat.IsCrushedIronOre(ore), ore);
  }

  // Fails when a geoaddons entry of bog-iron-crushing.json gives more than 2.5 pieces.
  [Theory]
  [InlineData("", "game:crushed-iron")]
  [InlineData("em", "em:crushed-ore-limonite")]
  [InlineData("industrialstory", "industrialstory:roasted-crushed-iron")]
  [InlineData("em,industrialstory", "industrialstory:roasted-crushed-iron")]
  public void A_bog_iron_stone_gives_no_more_iron_than_vanilla_crushed_ore(
    string others,
    string ore
  ) {
    string[] mods = ["geoaddons", .. Split(others)];
    JObject stone = Stone(mods);
    OtherModIronTests.LoadShippedRoles(string.Join(',', mods));
    double pieces = (double)
      stone["crushingPropsByType"]!["stone-bogiron"]!["quantity"]!["avg"]!;
    float each = IronOreCompat.IsCrushedIronOre(ore)
      ? new IiexConfig().BfIronPerOreUnit
      : 0f;
    double vanilla = 2.5 * new IiexConfig().BfIronPerOreUnit;

    Assert.True(pieces * each <= vanilla, $"a stone gives {pieces * each}");
  }

  [Theory]
  [InlineData("")]
  [InlineData("em")]
  [InlineData("industrialstory")]
  [InlineData("em,industrialstory")]
  public void Bog_iron_is_left_alone_without_geology_additions(string mods) =>
    Assert.Null(Stone(Split(mods))["crushingPropsByType"]!["stone-bogiron"]);
}
