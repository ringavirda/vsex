using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex block whose entity or behaviour writes block info declares the lines it may print as
/// <c>infoLines</c>; the rule is <see cref="DeclaredLineLaw"/>.</summary>
[GuardOf(typeof(DeclaredLineLaw), nameof(DeclaredLineLaw.Run))]
[Collection(HarmonyCollection.Name)]
public class DeclaredLineGuards {
  private static readonly Dictionary<string, string> Allowed = new();

  private static readonly Dictionary<string, string> KnownFindings = new() {
    ["iiex:boilercornish-n writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F9 steam",
    ["iiex:castanvil-bare writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F4 castings and patterns",
    [
      "iiex:casting-floorflask-floor-n writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F4 castings and patterns",
    [
      "iiex:casting-longflask-fire-n writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F4 castings and patterns",
    ["iiex:casting-mold-ingot writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F4 castings and patterns",
    ["iiex:casting-sandbed-n writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F4 castings and patterns",
    ["iiex:casting-smallflask-n writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F4 castings and patterns",
    [
      "iiex:castiron-wallboxmain-fire-ns writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F5 power line",
    [
      "iiex:chargingbox-placed-empty-n writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F3 casting plant furnaces",
    [
      "iiex:crafting-designtable-n writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F1 stations",
    ["iiex:crafting-workbench-n writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F1 stations",
    ["iiex:enginewatt-n writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F9 steam",
    ["iiex:forming-bellyhelve-n writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F6 puddling",
    [
      "iiex:forming-drillingpress-n writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F7 machine tools",
    ["iiex:furnace-chargepile writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F3 casting plant furnaces",
    [
      "iiex:furnace-kilncore-fire-n writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F2 coke oven and calcining kiln",
    [
      "iiex:furnace-kilneye-left-n writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F2 coke oven and calcining kiln",
    [
      "iiex:furnace-twintubblower-n writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F3 casting plant furnaces",
    ["iiex:furnace-chargedoor-n writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F3 casting plant furnaces",
    [
      "iiex:furnace-cruciblecore-tier1-n writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F3 casting plant furnaces",
    ["iiex:hearthmetal-pigiron writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F3 casting plant furnaces",
    ["iiex:hopper-top-fire writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F2 coke oven and calcining kiln",
    ["iiex:manualfluidpump-n writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F9 steam",
    [
      "iiex:molten-canal-straight-fire-ns writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F3 casting plant furnaces",
    [
      "iiex:molten-canal-slope-fire-n writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F3 casting plant furnaces",
    ["iiex:molten-ladle-n writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F3 casting plant furnaces",
    [
      "iiex:molten-shankladle-riveted-wet-n writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F3 casting plant furnaces",
    ["iiex:moltenpuddle writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F3 casting plant furnaces",
    [
      "iiex:mpenergy-shaft-pulley1-ns writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F5 power line",
    ["iiex:mpenergy-bevel-ns writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F5 power line",
    ["iiex:mpenergy-takeoff-n writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F5 power line",
    [
      "iiex:mpenergy-disengagingcoupling-n-drawn writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F5 power line",
    [
      "iiex:mpenergy-breastwheel-normal-black-n writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F5 power line",
    [
      "iiex:mpenergy-shaft-main-ns writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F5 power line",
    [
      "iiex:ore-beddingfloor-black-n writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F3 casting plant furnaces",
    [
      "iiex:ore-beddingfloor-birch-n writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F3 casting plant furnaces",
    [
      "iiex:pipe-cast-passthrough-fire-ns writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F9 steam",
    [
      "iiex:pipe-cast-passthroughbanded-fire-ns-n writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F9 steam",
    ["iiex:pipe-cast-straight-ns writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F9 steam",
    [
      "iiex:pipe-cast-indicator-ns-u writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F9 steam",
    ["iiex:pipe-fluidintake-n writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F9 steam",
    ["iiex:slagheap writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F3 casting plant furnaces",
    ["iiex:steamcondenser-n writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F9 steam",
    ["iiex:storage-rack-n writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F1 stations",
    [
      "iiex:woodenaxlewall-fire-ns writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F5 power line",
    [
      "iiex:woodenaxlewall-andesite-ns writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F5 power line",
    [
      "iiex:woodenaxlewall-birch-ns writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F5 power line",
  };

  // Fails when a block that writes info declares no infoLines and is not known, or a known block declares them.
  [Fact]
  public void Every_block_that_writes_info_declares_its_lines() {
    using TestWorld world = BlockLaws.Stand(
      Premise.NotEmpty(
        BlockLawGuards.Defs.Value.OfType<ExBlockDef>(),
        "iiex block definitions"
      ),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare
    );
    BlockLaws.Law law = DeclaredLineLaw.Run(world, "iiex");

    Assert.True(law.Blocks > 0, "no iiex blocktype with an entity was read");
    FindingLists.Assert(law.Findings, Allowed, KnownFindings);
  }
}
