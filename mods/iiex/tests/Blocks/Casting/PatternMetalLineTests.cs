using System.Linq;
using System.Text;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Casting;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A mold pattern's tooltip names the metals it casts, read in Russian.</summary>
[Collection(ItemViewsCollection.Name)]
public class PatternMetalLineTests {
  private static string Tooltip(string type) {
    var world = new TestWorld();
    Item pattern = world.RegisterItem($"iiex:pattern-{type}");
    CollectibleBehaviorPatternPourInfo.Attach(world.Api);
    CollectibleBehaviorPatternPourInfo? behavior =
      pattern.GetCollectibleBehavior<CollectibleBehaviorPatternPourInfo>(false);
    Assert.NotNull(behavior);

    using var russian = RealLang.Use("ru");
    var info = new StringBuilder();
    behavior.GetHeldItemInfo(
      new DummySlot(new ItemStack(pattern)),
      info,
      world.World,
      false
    );
    return info.ToString();
  }

  // Fails when the tooltip leaves out the metals, or names brass by its code's convention.
  [Theory]
  [InlineData("castcanalplate", "Металл: Передельный чугун, Чугун")]
  [InlineData("castshaft", "Металл: Чугун")]
  [InlineData("bushblankbrass", "Металл: Латунь")]
  public void A_pattern_tooltip_names_its_metals(string type, string line) {
    Assert.Contains(line, Tooltip(type));
  }

  // Fails when Attach passes by a pattern that declares metals and no minimum, or a metal iiex has no key for
  // loses its name.
  [Fact]
  public void A_pattern_with_metals_and_no_minimum_names_them() {
    var mold = (JObject)
      CastingJobSpecs
        .Molds()
        .Single(p => p.Type == "castshaft")
        .Mold.DeepClone();
    mold["metals"] = new JArray("game:ingot-copper");
    mold.Remove("minPourTemp");
    CastingTestJobs.PressOnce("iiex:pattern-metalsonly", mold);
    string tooltip = Tooltip("metalsonly");

    Assert.Equal("Металл: Copper", tooltip.Trim());
  }
}
