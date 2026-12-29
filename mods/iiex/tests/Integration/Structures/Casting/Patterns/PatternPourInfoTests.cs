using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A mold pattern's tooltip names the temperature below which its pour misruns.</summary>
[Collection(SharedIiex.Name)]
public class PatternPourInfoTests(SharedIiex shared) {
  // Fails when a pattern's tooltip leaves out its minimum (mutant: GetHeldItemInfo appends nothing), or Attach passes
  // the patterns by (mutant: MinPourOf reads 0).
  [Fact]
  public void A_pattern_tooltip_names_its_minimum_pour() {
    TestWorld world = shared.World;
    CollectibleBehaviorPatternPourInfo.Attach(world.Api);
    Item pattern = Premise.NotEmpty(
      world.World.Items.Where(i =>
        i?.Code is { Domain: "iiex" } code && code.Path.StartsWith("pattern-")
      ),
      "iiex patterns in the loaded game"
    )[0];
    var info = new StringBuilder();

    CollectibleBehaviorPatternPourInfo? behavior =
      pattern.GetCollectibleBehavior<CollectibleBehaviorPatternPourInfo>(false);
    Assert.NotNull(behavior);

    behavior.GetHeldItemInfo(
      new DummySlot(new ItemStack(pattern)),
      info,
      world.World,
      false
    );

    float minimum = CollectibleBehaviorPatternPourInfo.MinPourOf(pattern);
    Assert.True(minimum > 0f);
    Assert.Contains(
      Lang.Get(
        CollectibleBehaviorPatternPourInfo.LineKey,
        ExMeasure.Temperature(minimum)
      ),
      info.ToString()
    );
  }
}
