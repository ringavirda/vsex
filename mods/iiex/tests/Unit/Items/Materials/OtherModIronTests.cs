using System;
using System.IO;
using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using IronIndustryExpanded.Compat;
using Newtonsoft.Json;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shipped iron ore roles beside the ore mods that crush metal into vanilla's crushed
/// iron.</summary>
[Collection(ItemViewsCollection.Name)]
public sealed class OtherModIronTests : IDisposable {
  // A metal bit, and a twentieth of an ingot.
  private const float BitUnits = 5f;

  public void Dispose() => RestoreRoles();

  /// <summary>Puts back the roles the other tests read.</summary>
  internal static void RestoreRoles() {
    MaterialRoleSeeds.SeedIiexDefaults();
    FuelRoleProbe.Register();
  }

  /// <summary>Replaces the material roles with the shipped catalogue as it loads beside
  /// <paramref name="mods"/>, a comma-separated list of mod ids.</summary>
  internal static void LoadShippedRoles(string mods) {
    var loader = new TestModLoader();
    foreach (string mod in Split(mods))
      loader.Add(mod, "1.0.0");
    MaterialRoleRegistry.Clear();
    MaterialRoleLoader.Overlay(
      [
        JsonConvert.DeserializeObject<MaterialRoleCatalogue>(
          File.ReadAllText(
            Path.Combine(
              RepoPaths.Assets("iiex"),
              "config",
              "materialroles.json"
            )
          )
        )!,
      ],
      modPresent: loader.IsModEnabled
    );
  }

  // The crushed iron a bit (game:metalbit-iron) and an ingot (game:ingot-iron) crush into under each mod
  // set's patches.
  [Theory]
  [InlineData("", 0, 0)]
  [InlineData("em", 1, 20)]
  [InlineData("industrialstory", 1, 0)]
  [InlineData("em,industrialstory", 1, 20)]
  public void Metal_crushed_back_never_yields_more_iron_than_went_in(
    string mods,
    int fromBit,
    int fromIngot
  ) {
    LoadShippedRoles(mods);
    float each = IronOreCompat.IsCrushedIronOre("game:crushed-iron")
      ? new IiexConfig().BfIronPerOreUnit
      : 0f;

    Assert.True(fromBit * each <= BitUnits, $"a bit gives {fromBit * each}");
    Assert.True(
      fromIngot * each <= 20 * BitUnits,
      $"an ingot gives {fromIngot * each}"
    );
  }

  [Theory]
  [InlineData("", "game:crushed-iron")]
  [InlineData(
    "em",
    "em:crushed-ore-hematite,em:crushed-ore-limonite,em:crushed-ore-magnetite"
  )]
  [InlineData(
    "industrialstory",
    "industrialstory:crushed-hematite,industrialstory:crushed-magnetite,industrialstory:roasted-crushed-iron"
  )]
  [InlineData(
    "em,industrialstory",
    "em:crushed-ore-hematite,em:crushed-ore-limonite,em:crushed-ore-magnetite,"
      + "industrialstory:crushed-hematite,industrialstory:crushed-magnetite,industrialstory:roasted-crushed-iron"
  )]
  public void Each_mod_set_keeps_its_own_ores(string mods, string own) {
    LoadShippedRoles(mods);

    Assert.All(
      (string[])
        [
          .. Split(own),
          "iiex:crushed-ironstone",
          "iiex:hematite-massive-crushed",
          "iiex:roasted-ironstone",
          "othermod:crushed-iron",
        ],
      code => Assert.True(IronOreCompat.IsCrushedIronOre(code), code)
    );
  }

  // Fails when NamedOre always names vanilla's crushed iron, or names an ore the loaded roles refuse.
  [Theory]
  [InlineData("", "game:crushed-iron")]
  [InlineData("em", "em:crushed-ore-hematite")]
  [InlineData("industrialstory", "industrialstory:crushed-hematite")]
  [InlineData("em,industrialstory", "industrialstory:crushed-hematite")]
  public void The_named_ore_is_one_the_mod_set_takes(string mods, string named) {
    LoadShippedRoles(mods);
    var loaded = new TestModLoader();
    foreach (string mod in Split(mods))
      loaded.Add(mod, "1.0.0");

    string ore = IronOreCompat.NamedOre(loaded.IsModEnabled);

    Assert.Equal(named, ore);
    Assert.True(IronOreCompat.IsCrushedIronOre(ore), ore);
  }

  private static string[] Split(string list) =>
    list.Split(',', StringSplitOptions.RemoveEmptyEntries);
}
