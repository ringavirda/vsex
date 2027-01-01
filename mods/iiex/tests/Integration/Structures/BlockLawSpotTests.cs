using System;
using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>One law over one block, read against the lists <see cref="BlockLawGuards"/> keeps for the whole corpus.</summary>
[Collection(HarmonyCollection.Name)]
public class BlockLawSpotTests {
  // Fails on a principal-only press payment, a bench stack a save loses, a stand without the ledger's book, "Open or
  // shut", a bare hearth, a wrong control look, or a lathe or shaper drawn off its facing past the listed lip halves.
  [Theory]
  [InlineData("interaction", "forming/drillingpress")]
  [InlineData("drive", "forming/drillingpress", "mpenergy/shaft")]
  [InlineData("facing", "forming/lathe")]
  [InlineData("facing", "forming/shaper")]
  [InlineData("break", "forming/drillingpress")]
  [InlineData("break", "crafting/officetable")]
  [InlineData("break", "crafting/ledger")]
  [InlineData("break", "crafting/designtable")]
  [InlineData(
    "break",
    "furnace/puddlingtop",
    "furnace/puddlingpull",
    "furnace/puddlingfirebox"
  )]
  [InlineData(
    "help",
    "crafting/officetable",
    "crafting/ledger",
    "crafting/designtable"
  )]
  [InlineData(
    "draw",
    "furnace/coldblasthearth",
    "furnace/coldblasttop",
    "furnace/bandedbrick",
    "furnace/bandedbrickplain",
    "pipe/cast/passthrough",
    "pipe/cast/passthroughbanded"
  )]
  [InlineData(
    "draw",
    "furnace/cupolahearth",
    "furnace/cupolatop",
    "furnace/bandedbrick",
    "furnace/bandedbricklined",
    "furnace/bandedbrickplain",
    "furnace/hoopedbrick",
    "furnace/hoopedbricklined",
    "pipe/cast/passthrough",
    "pipe/cast/passthroughbanded"
  )]
  [InlineData(
    "draw",
    "furnace/puddlinghearth",
    "furnace/puddlingfirebox",
    "furnace/puddlingroof",
    "furnace/puddlingpull",
    "furnace/puddlingtop",
    "furnace/casing",
    "furnace/bandedbrick",
    "furnace/bandedbrickplain",
    "furnace/hoopedbrick",
    "flue/straight"
  )]
  [InlineData("draw", "furnace/hollowfire")]
  [InlineData("draw", "forming/shear", "forming/shearmirror")]
  [InlineData("box purpose", "forming/shear", "forming/shearmirror")]
  [InlineData("help", "forming/shaper")]
  [InlineData("help", "forming/drillingpress")]
  [InlineData("control", "forming/nailcutter")]
  [InlineData("control", "forming/riveter")]
  [InlineData("help", "forming/rollingmill")]
  [InlineData("occupied", "molten/canal/brick/sloperunner")]
  [InlineData("draw", "structural/railing")]
  [InlineData(
    "container",
    "forming/nailcutter",
    "forming/boltcutter",
    "forming/riveter"
  )]
  [InlineData(
    "multiblock",
    "furnace/coldblasthearth",
    "furnace/coldblasttop",
    "furnace/bandedbrick",
    "furnace/bandedbrickplain",
    "pipe/cast/passthrough",
    "pipe/cast/passthroughbanded"
  )]
  [InlineData(
    "multiblock",
    "furnace/cupolahearth",
    "furnace/cupolatop",
    "furnace/bandedbrick",
    "furnace/bandedbricklined",
    "furnace/bandedbrickplain",
    "furnace/hoopedbrick",
    "furnace/hoopedbricklined",
    "pipe/cast/passthrough",
    "pipe/cast/passthroughbanded"
  )]
  [InlineData(
    "multiblock",
    "furnace/puddlinghearth",
    "furnace/puddlingfirebox",
    "furnace/puddlingroof",
    "furnace/puddlingpull",
    "furnace/puddlingtop",
    "furnace/casing",
    "furnace/bandedbrick",
    "furnace/bandedbrickplain",
    "furnace/hoopedbrick",
    "flue/straight"
  )]
  [InlineData(
    "formed interaction",
    "furnace/coldblasthearth",
    "furnace/coldblasttop",
    "furnace/bandedbrick",
    "furnace/bandedbrickplain",
    "pipe/cast/passthrough",
    "pipe/cast/passthroughbanded"
  )]
  [InlineData(
    "formed interaction",
    "furnace/cupolahearth",
    "furnace/cupolatop",
    "furnace/bandedbrick",
    "furnace/bandedbricklined",
    "furnace/bandedbrickplain",
    "furnace/hoopedbrick",
    "furnace/hoopedbricklined",
    "pipe/cast/passthrough",
    "pipe/cast/passthroughbanded"
  )]
  [InlineData(
    "formed interaction",
    "furnace/puddlinghearth",
    "furnace/puddlingfirebox",
    "furnace/puddlingroof",
    "furnace/puddlingpull",
    "furnace/puddlingtop",
    "furnace/casing",
    "furnace/bandedbrick",
    "furnace/bandedbrickplain",
    "furnace/hoopedbrick",
    "flue/straight"
  )]
  [InlineData(
    "formed container",
    "furnace/coldblasthearth",
    "furnace/coldblasttop",
    "furnace/bandedbrick",
    "furnace/bandedbrickplain",
    "pipe/cast/passthrough",
    "pipe/cast/passthroughbanded"
  )]
  [InlineData(
    "formed container",
    "furnace/cupolahearth",
    "furnace/cupolatop",
    "furnace/bandedbrick",
    "furnace/bandedbricklined",
    "furnace/bandedbrickplain",
    "furnace/hoopedbrick",
    "furnace/hoopedbricklined",
    "pipe/cast/passthrough",
    "pipe/cast/passthroughbanded"
  )]
  [InlineData(
    "formed container",
    "furnace/puddlinghearth",
    "furnace/puddlingfirebox",
    "furnace/puddlingroof",
    "furnace/puddlingpull",
    "furnace/puddlingtop",
    "furnace/casing",
    "furnace/bandedbrick",
    "furnace/bandedbrickplain",
    "furnace/hoopedbrick",
    "flue/straight"
  )]
  [InlineData("box purpose", "furnace/coldblasttop")]
  [InlineData("box purpose", "furnace/cupolatop")]
  [InlineData("box purpose", "furnace/puddlingpull")]
  [InlineData(
    "flame",
    "crafting/designtable",
    "crafting/ledger",
    "crafting/officetable"
  )]
  [InlineData(
    "multiblock layout",
    "furnace/coldblasttop",
    "furnace/cupolatop",
    "furnace/coldblasthearth"
  )]
  [InlineData("control", "furnace/coldblasttop")]
  [InlineData("control", "furnace/puddlingtop")]
  [InlineData("control", "furnace/kilneye")]
  [InlineData("control", "furnace/cupolatop")]
  [InlineData("control", "furnace/puddlinghearth")]
  [InlineData("control", "furnace/twintubblower")]
  [InlineData("control", "crafting/workbench")]
  [InlineData(
    "help",
    "forming/drillingpress",
    "forming/shaper",
    "casting/longflask",
    "molten/ladle"
  )]
  [InlineData("control", "casting/castanvil")]
  [InlineData("help", "casting/castanvil")]
  [InlineData("readings", "casting/castanvil")]
  [InlineData("empty cell", "casting/castanvil")]
  [InlineData("box purpose", "casting/castanvil")]
  [InlineData("box purpose", "casting/sandbed")]
  [InlineData("box purpose", "molten/ladle")]
  [InlineData("box purpose", "forming/drillingpress")]
  [InlineData("box purpose", "forming/shaper")]
  [InlineData("empty cell", "forming/shaper")]
  [InlineData(
    "control",
    "structural/railing",
    "structural/rakingrailing",
    "structural/stairs",
    "structural/gratestairs"
  )]
  [InlineData(
    "box purpose",
    "structural/railing",
    "structural/rakingrailing",
    "structural/stairs",
    "structural/gratestairs"
  )]
  [InlineData(
    "empty cell",
    "structural/railing",
    "structural/rakingrailing",
    "structural/stairs",
    "structural/gratestairs"
  )]
  [InlineData("help", "structural/railing")]
  [InlineData("help", "boiler/cornish")]
  [InlineData("help", "engine/watt")]
  [InlineData("break", "furnace/puddlingfireboxmirror")]
  [InlineData("control", "furnace/puddlinghearthmirror")]
  [InlineData(
    "draw",
    "furnace/puddlinghearthmirror",
    "furnace/puddlingfireboxmirror",
    "furnace/puddlingroofmirror",
    "furnace/puddlingpull",
    "furnace/puddlingtop",
    "furnace/casing",
    "furnace/bandedbrick",
    "furnace/bandedbrickplain",
    "furnace/hoopedbrick",
    "flue/straight"
  )]
  [InlineData(
    "multiblock",
    "furnace/puddlinghearthmirror",
    "furnace/puddlingfireboxmirror",
    "furnace/puddlingroofmirror",
    "furnace/puddlingpull",
    "furnace/puddlingtop",
    "furnace/casing",
    "furnace/bandedbrick",
    "furnace/bandedbrickplain",
    "furnace/hoopedbrick",
    "flue/straight"
  )]
  [InlineData(
    "formed interaction",
    "furnace/puddlinghearthmirror",
    "furnace/puddlingfireboxmirror",
    "furnace/puddlingroofmirror",
    "furnace/puddlingpull",
    "furnace/puddlingtop",
    "furnace/casing",
    "furnace/bandedbrick",
    "furnace/bandedbrickplain",
    "furnace/hoopedbrick",
    "flue/straight"
  )]
  [InlineData(
    "formed container",
    "furnace/puddlinghearthmirror",
    "furnace/puddlingfireboxmirror",
    "furnace/puddlingroofmirror",
    "furnace/puddlingpull",
    "furnace/puddlingtop",
    "furnace/casing",
    "furnace/bandedbrick",
    "furnace/bandedbrickplain",
    "furnace/hoopedbrick",
    "flue/straight"
  )]
  [InlineData("control", "furnace/twintubblowermirror")]
  [InlineData("break", "furnace/twintubblowermirror")]
  [InlineData("box purpose", "furnace/twintubblowermirror")]
  [InlineData("control", "forming/lathemirror")]
  [InlineData("break", "forming/lathemirror")]
  [InlineData("box purpose", "forming/lathemirror")]
  [InlineData("control", "forming/nailcuttermirror")]
  [InlineData("break", "forming/nailcuttermirror")]
  [InlineData("box purpose", "forming/nailcuttermirror")]
  [InlineData("draw", "forming/nailcuttermirror")]
  [InlineData("facing", "forming/nailcuttermirror", "mpenergy/shaft")]
  [InlineData("draw", "mpenergy/breastwheelmirror")]
  [InlineData("draw", "mpenergy/breastwheellargemirror")]
  [InlineData("control", "mpenergy/breastwheelmirror")]
  [InlineData("control", "mpenergy/breastwheellargemirror")]
  [InlineData("break", "mpenergy/breastwheelmirror")]
  [InlineData("break", "mpenergy/breastwheellargemirror")]
  [InlineData("draw", "forming/bellyhelve", "mpenergy/shaft")]
  [InlineData("facing", "forming/bellyhelve", "mpenergy/shaft")]
  [InlineData("control", "furnace/hollowfire")]
  [InlineData("neighbour", "flue/straight", "flue/junction")]
  [InlineData("interaction", "casting/castanvil")]
  [InlineData("box purpose", "forming/shear")]
  [InlineData("box purpose", "forming/shearmirror")]
  [InlineData("empty cell", "forming/shear")]
  [InlineData("empty cell", "forming/shearmirror")]
  [InlineData("break", "furnace/coldblasttop")]
  [InlineData("break", "furnace/cupolatop")]
  [InlineData("break", "furnace/cupolahearth")]
  public void A_law_finds_nothing_off_its_lists(
    string law,
    params string[] blocks
  ) {
    string[] found = BlockLawGuards.Unlisted(law, blocks);

    Assert.True(found.Length == 0, string.Join("\n", found));
  }

  // Fails when a wheel's own block is passed over past stage 0, in another count or as another stack
  // (mutants: the stage left out of the pattern; the count left out).
  [Theory]
  [InlineData("0", "iiex:mpenergy-breastwheel-large-black-e x1", true)]
  [InlineData("1", "iiex:mpenergy-breastwheel-large-black-e x1", false)]
  [InlineData("0", "iiex:mpenergy-breastwheel-large-black-e x2", false)]
  [InlineData("0", "game:stick x1", false)]
  public void Only_a_bare_wheels_own_block_is_passed_over(
    string stage,
    string drop,
    bool passed
  ) =>
    Assert.Equal(
      passed,
      BlockLawGuards.IsWheelItselfAlone(
        $"iiex:mpenergy-breastwheel-large-black-e at stage {stage} broken from filler cell 3 dropped {drop} (expected: 0..0)"
      )
    );

  // Fails when a law's help still names the tools of an earlier world (mutants: each of Prepare's two resets
  // dropped).
  [Fact]
  public void A_laws_help_names_the_tools_of_its_own_world() {
    var earlier = new TestWorld();
    CrowbarTool.In(earlier);
    earlier.RegisterItem("game:chisel-copper").Tool = EnumTool.Chisel;
    CrowbarHold.ResetForWorld();
    MoltenChisel.ResetForWorld();
    CrowbarHold.Help(earlier.World, "help");
    MoltenChisel.ChiselHelp(earlier.World, "help");

    var world = new TestWorld();
    BlockLawGuards.Prepare(world);

    // The laws' crowbar item carries no tool, so no crowbar line names it.
    Assert.Empty(CrowbarHold.Help(world.World, "help").Itemstacks);
    ItemStack chisel = Assert.Single(
      MoltenChisel.ChiselHelp(world.World, "help").Itemstacks
    );
    Assert.Same(
      world.World.GetItem(new AssetLocation("game:chisel-iron")),
      chisel.Collectible
    );
  }

  // Fails when the break law runs at a registered share under 1, or leaves another registration than it found.
  [Theory]
  [InlineData(0.5f)]
  [InlineData(null)]
  public void The_break_law_runs_at_a_whole_share_and_puts_back_the_registered_one(
    float? share
  ) {
    Dictionary<string, Func<float>> ratios = BlockLawGuards.BrokenDropsRatios();
    bool registered = ratios.TryGetValue("iiex", out Func<float>? before);
    ratios.Remove("iiex");
    if (share is { } value)
      ratios["iiex"] = () => value;
    try {
      Assert.Empty(
        BlockLawGuards.Unlisted(
          "break",
          "crafting/ledger",
          "crafting/officetable"
        )
      );
      Assert.Equal(share, ExRccSettings.BrokenDropsRatio("iiex"));
    } finally {
      if (registered)
        ratios["iiex"] = before!;
      else
        ratios.Remove("iiex");
    }
  }
}
