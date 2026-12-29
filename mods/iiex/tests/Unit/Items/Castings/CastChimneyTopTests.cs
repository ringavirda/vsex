using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using Vintagestory.API.Client;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The chimney top casting draws as its carried stack in the hand and as cast everywhere else.</summary>
public class CastChimneyTopTests {
  // Fails when the predicate drops HandTpOff (mutant) - the off hand then draws the kit as cast.
  [Theory]
  [InlineData(EnumItemRenderTarget.HandTp)]
  [InlineData(EnumItemRenderTarget.HandTpOff)]
  public void The_third_person_hands_draw_the_stack(
    EnumItemRenderTarget target
  ) => Assert.True(ItemCastChimneyTop.DrawsStacked(target));

  // Fails when the predicate answers true for any other target (mutant: returns true).
  [Theory]
  [InlineData(EnumItemRenderTarget.Gui)]
  [InlineData(EnumItemRenderTarget.Ground)]
  public void Every_other_target_draws_the_kit_as_cast(
    EnumItemRenderTarget target
  ) => Assert.False(ItemCastChimneyTop.DrawsStacked(target));
}
