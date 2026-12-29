using System;
using ExpandedLib.Testing;
using IronIndustryExpanded.Tests.Setups;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Vanilla's iron crushing after iiex's patches: a nugget and an ore chunk give one crushed iron per
/// nugget, each entry keeps vanilla's crushed stack, and crushed iron smelts in the bloomery.</summary>
[Collection(SetupsCollection.Name)]
public class CrushingPatchTests(CrushingPatchTests.PatchedAssets shared)
  : IClassFixture<CrushingPatchTests.PatchedAssets> {
  /// <summary>The game's assets with iiex's patches applied, shared by every case of the class.</summary>
  public sealed class PatchedAssets : IDisposable {
    public TestWorld World { get; } = new();

    public PatchedAssets() => World.LoadAssets(RepoPaths.Mod("iiex"));

    // The load empties every per-world registry; the other tests read the ones ModuleInit seeded.
    public void Dispose() {
      World.Dispose();
      MaterialRoleSeeds.SeedIiexDefaults();
      FuelBedSeeds.SeedIiexFuels();
      FuelRoleProbe.Register();
      StockFormSeeds.SeedIiexStockForms();
      ProcessRouteSeeds.SeedIiexRoutes();
      CastingJobSeeds.SeedShared();
      MoldFitSeeds.SeedIiexMoldFits();
      PipeTestWorld.SeedTiers();
    }
  }

  private JObject Patched(string file) =>
    JObject.Parse(
      shared.World.Api.Assets.Get(new AssetLocation("game", file)).ToText()
    );

  private JObject Entries(string file) =>
    (JObject)Patched(file)["crushingPropsByType"]!;

  // Fails when an iron nugget's avg is back at vanilla's .33.
  [Theory]
  [InlineData("nugget-limonite")]
  [InlineData("nugget-magnetite")]
  [InlineData("nugget-hematite")]
  public void An_iron_nugget_crushes_to_one_crushed_iron(string key) {
    JToken entry = Entries("itemtypes/resource/nugget.json")[key]!;

    Assert.Equal(1.0, (double)entry["quantity"]!["avg"]!, 3);
  }

  // Fails when a chunk's avg is back at vanilla's, three nuggets' worth of .33.
  [Theory]
  [InlineData("ore-poor-limonite-*", 3)]
  [InlineData("ore-bountiful-limonite-*", 7)]
  [InlineData("ore-medium-magnetite-*", 4)]
  [InlineData("ore-rich-magnetite-*", 5)]
  [InlineData("ore-poor-hematite-*", 4)]
  [InlineData("ore-bountiful-hematite-*", 8)]
  public void An_iron_ore_chunk_crushes_to_the_crushed_iron_of_its_nuggets(
    string key,
    int nuggets
  ) {
    JToken entry = Entries("itemtypes/resource/ore-graded.json")[key]!;

    Assert.Equal(nuggets, (double)entry["quantity"]!["avg"]!, 3);
  }

  // Fails when a patch replaces a whole entry and drops its crushedStack, which crashes a client on world load.
  [Theory]
  [InlineData("itemtypes/resource/nugget.json", "nugget-limonite")]
  [InlineData("itemtypes/resource/nugget.json", "nugget-magnetite")]
  [InlineData("itemtypes/resource/nugget.json", "nugget-hematite")]
  [InlineData("itemtypes/resource/ore-graded.json", "ore-poor-limonite-*")]
  [InlineData("itemtypes/resource/ore-graded.json", "ore-rich-magnetite-*")]
  [InlineData("itemtypes/resource/ore-graded.json", "ore-medium-hematite-*")]
  public void A_patched_entry_keeps_vanillas_crushed_stack(
    string file,
    string key
  ) {
    JToken entry = Entries(file)[key]!;

    Assert.Equal("crushed-iron", (string?)entry["crushedStack"]?["code"]);
    Assert.NotNull(entry["quantity"]?["avg"]);
  }

  // Fails when the bloomery patch is dropped, so crushed iron has no smelted stack and keeps the 64 stack.
  [Fact]
  public void Crushed_iron_smelts_in_the_bloomery_and_stacks_to_128() {
    JObject crushed = Patched("itemtypes/resource/crushed/crushed.json");

    Assert.Equal(
      "game:ironbloom",
      (string?)
        crushed["combustiblePropsByType"]!["*-iron"]!["smeltedStack"]!["code"]
    );
    Assert.Equal(128, (int)crushed["maxstacksize"]!);
  }
}
