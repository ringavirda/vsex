using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using IronIndustryExpanded.BlockStructures.Products.Blocks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The flasks built in place from their diagram and sand: no creative tab.</summary>
[Collection("RccSettings")]
public class FlaskCreativeTests {
  private static JObject Def(ExBlockDef def) => (JObject)def.ToJson();

  // Fails when a built-in-place flask, the sand bed or the hearth pool is given a creative tab again, and when the small flask made at the bench loses its two.
  [Fact]
  public void The_flasks_bed_and_pool_are_in_no_creative_tab_and_the_small_flask_is_in_both() {
    ExBlockDef floor = BlockSandCastingFloorFlask.Definitions("iiex").Single();
    ExBlockDef longFlask = BlockSandCastingLongFlask
      .Definitions("iiex")
      .Single();
    ExBlockDef small = BlockSandCastingSmallFlask.Definitions("iiex").Single();

    Assert.Null(Def(floor)["creativeinventory"]);
    Assert.Null(Def(longFlask)["creativeinventory"]);
    Assert.Null(
      Def(BlockSandCastingBed.Definitions("iiex").Single())["creativeinventory"]
    );
    Assert.Null(
      Def(BlockHearthMetal.Definitions("iiex").Single())["creativeinventory"]
    );
    Assert.Equal(
      ["general", "iiex"],
      ((JObject)Def(small)["creativeinventory"]!)
        .Properties()
        .Select(p => p.Name)
    );
  }
}
