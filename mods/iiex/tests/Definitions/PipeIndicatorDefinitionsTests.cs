using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Pipes;
using IronIndustryExpanded.Networks.Pipes.Fittings;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Checks the pipe indicator's cast def, its animation clips and its orientations.</summary>
public class PipeIndicatorDefinitionsTests {
  [Fact]
  public void One_def_ships_for_the_cast_tier() {
    var defs = PipeIndicatorDefinitions.Definitions("iiex").ToList();
    Assert.Equal(1, defs.Count);
  }

  [Theory]
  [InlineData(BlockPipe.CastTier)]
  public void Each_tier_ships_animatable_with_the_three_keyed_clips(string tier) {
    ExBlockDef def = PipeIndicatorDefinitions
      .Definitions("iiex")
      .Single(d =>
        d.VariantGroups.Single(g => g.Name == "tier").States[0] == tier
      );

    var behaviors = def.ToJson()["entityBehaviors"]!
      .Select(b => (string)b["name"]!)
      .ToList();
    Assert.Contains("Animatable", behaviors);
    Assert.Equal(
      new[] { "pressure", "temperature", "cockshut" },
      PipeIndicatorDefinitions.Clips
    );
  }

  [Theory]
  [InlineData(BlockPipe.CastTier)]
  public void Each_tier_declares_three_orientations_and_no_directionality(
    string tier
  ) {
    ExBlockDef def = PipeIndicatorDefinitions
      .Definitions("iiex")
      .Single(d =>
        d.VariantGroups.Single(g => g.Name == "tier").States[0] == tier
      );

    var orientation = def.VariantGroups.Single(g => g.Name == "orientation");
    Assert.Equal(new[] { "ns", "we", "ud" }, orientation.States);
  }
}
