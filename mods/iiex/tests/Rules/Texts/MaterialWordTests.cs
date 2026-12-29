using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>No iiex item or block shows a player a <c>material-</c> key: its name, its tooltip and the lines that name
/// the metal it melts into all read words.</summary>
[Collection(ItemViewsCollection.Name)]
public partial class MaterialWordTests {
  [GeneratedRegex(@"\b(game:)?material-[a-z0-9]+")]
  private static partial Regex Key();

  // Fails when a metal iiex melts has no material- entry (mutant: material-pigiron removed from
  // assets/game/lang/uk.json).
  [Theory]
  [InlineData("en", "Cast iron")]
  [InlineData("ru", "чугун")]
  [InlineData("uk", "чавун")]
  public void No_tooltip_shows_a_material_key(string language, string castIron) {
    using var world = CraftWalkGuards.LoadWithRecipes();
    using var _ = RealLang.Use(language);
    CollectibleObject[] ours =
    [
      .. world.World.Items.Where(i => i?.Code?.Domain == "iiex"),
      .. world.World.Blocks.Where(b => b?.Code?.Domain == "iiex"),
    ];
    var shown = new Dictionary<AssetLocation, string>();
    foreach (CollectibleObject collectible in ours) {
      var stack = new ItemStack(collectible);
      var text = new StringBuilder();
      text.AppendLine(collectible.GetHeldItemName(stack));
      collectible.GetHeldItemInfo(
        new DummySlot(stack),
        text,
        world.World,
        false
      );
      ItemStack? smelted = collectible
        .GetCombustibleProperties(world.World, stack, null)
        ?.SmeltedStack?.ResolvedItemstack;
      if (smelted != null)
        text.AppendLine(BlockSmeltingContainer.GetMetal(smelted));
      shown[collectible.Code] = text.ToString();
    }

    Assert.Contains(
      castIron,
      shown[new AssetLocation("iiex:metalbit-castiron")]
    );
    var raw = shown
      .SelectMany(s =>
        Key().Matches(s.Value).Select(m => $"{s.Key}: {m.Value}")
      )
      .Distinct()
      .ToList();
    Assert.True(raw.Count == 0, string.Join("\n", raw));
  }
}
