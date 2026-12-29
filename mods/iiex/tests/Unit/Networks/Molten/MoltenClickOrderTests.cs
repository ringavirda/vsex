using System;
using ExpandedLib.Blocks;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Networks.Molten.Puddles;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using Xunit;

namespace IronIndustryExpanded.Tests.Blocks.Molten;

public class MoltenClickOrderTests {
  // Fails when a block registers its chisel ahead of its crowbar, or drops or renames a rule.
  [Theory]
  [InlineData(typeof(BlockMoltenCanal), "crowbar,paddle", "tongs,chisel")]
  [InlineData(typeof(BlockMoltenCanalStart), "crowbar,paddle", "tongs,chisel")]
  [InlineData(
    typeof(BlockMoltenCanalTap),
    "crowbar,paddle",
    "tongs,chisel,seat"
  )]
  [InlineData(typeof(BlockMoltenCanalSlopeRunner), "crowbar", "chisel")]
  [InlineData(typeof(BlockMoltenPuddle), "crowbar", "chisel")]
  [InlineData(typeof(BlockHearthMetal), "crowbar", "chisel")]
  [InlineData(typeof(BlockShankLadle), "crowbar", "chisel,cover,pickup")]
  [InlineData(typeof(BlockLadle), "crowbar", "stopper,chisel,cover")]
  [InlineData(typeof(BlockLadleSupport), "crowbar", "chisel")]
  public void The_crowbar_comes_before_the_chisel(
    Type block,
    string before,
    string rules
  ) {
    ClickPipeline clicks = (
      (IClickPipelineHost)Activator.CreateInstance(block)!
    ).Clicks;

    Assert.Equal(before.Split(','), clicks.BeforeNames);
    Assert.Equal(rules.Split(','), clicks.RuleNames);
  }
}
