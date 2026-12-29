using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>How the castings and patterns poured as long kits are shown: held clear of the floor, and whole in the slot.</summary>
[Collection(SharedIiex.Name)]
public class KitHoldTests(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  private ViewGroup Group(string code) =>
    ViewGates.GroupOf(_world, _world.World.GetItem(new AssetLocation(code)))!;

  // Fails when a casting is of the bulk or plate kind, or the pattern of the kind its box gives.
  [Theory]
  [InlineData("iiex:cast-breastwheellarge-shuttle")]
  [InlineData("iiex:pattern-casthollowfirefront")]
  public void A_long_kit_is_held_clear_of_the_floor(string code) {
    GateReading[] floor =
    [
      .. ViewGates.Rules(_world, Group(code)).Where(r => r.Gate == "G9"),
    ];
    Assert.Equal(2, floor.Length);
    Assert.All(floor, r => Assert.True(r.Pass, r.Detail));
  }

  // Fails when a board pattern is shown as the long tool its box gives, whose slot view is the spear's close-up.
  [Theory]
  [InlineData("iiex:pattern-castlongflaskcopewest")]
  [InlineData("iiex:pattern-castbreastwheellargemiddlering")]
  [InlineData("iiex:pattern-casthollowfireupright")]
  public void A_board_pattern_lies_whole_in_its_slot(string code) {
    ViewGroup group = Group(code);
    double span = ViewGates.Slot(group).Span;
    Assert.True(span <= 1, $"{code} spans {span:0.00} of the slot");
    Assert.Equal("exlib-longcarry", group.Held[..^1]);
  }
}
