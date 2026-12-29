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
    ["iiex:boilercornish-e writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F9 steam",
    ["iiex:castanvil-bare writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F4 castings and patterns",
    [
      "iiex:casting-floorflask-floor-e writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F4 castings and patterns",
    [
      "iiex:casting-longflask-black-e writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F4 castings and patterns",
    ["iiex:casting-mold-ingot writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F4 castings and patterns",
    ["iiex:casting-sandbed-e writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F4 castings and patterns",
    ["iiex:casting-smallflask-e writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F4 castings and patterns",
    [
      "iiex:castiron-wallboxmain-andesite-ns writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F5 power line",
    [
      "iiex:chargingbox-placed-empty-e writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F3 casting plant furnaces",
    [
      "iiex:crafting-designtable-e writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F1 stations",
    ["iiex:crafting-workbench-e writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F1 stations",
    ["iiex:enginewatt-e writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F9 steam",
    ["iiex:forming-bellyhelve-e writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F6 puddling",
    [
      "iiex:forming-drillingpress-e writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F7 machine tools",
    ["iiex:furnace-chargepile writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F3 casting plant furnaces",
    [
      "iiex:furnace-kilncore-black-e writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F2 coke oven and calcining kiln",
    [
      "iiex:furnace-kilneye-left-e writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F2 coke oven and calcining kiln",
    [
      "iiex:furnace-twintubblower-e writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F3 casting plant furnaces",
    ["iiex:furnace-chargedoor-e writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F3 casting plant furnaces",
    [
      "iiex:furnace-cruciblecore-tier1-e writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F3 casting plant furnaces",
    ["iiex:hearthmetal-castiron writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F3 casting plant furnaces",
    ["iiex:hopper-top-black writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F2 coke oven and calcining kiln",
    ["iiex:manualfluidpump-e writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F9 steam",
    [
      "iiex:molten-canal-bend-black-en writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F3 casting plant furnaces",
    [
      "iiex:molten-canal-slope-black-e writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F3 casting plant furnaces",
    ["iiex:molten-ladle-e writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F3 casting plant furnaces",
    [
      "iiex:molten-shankladle-cast-dried-e writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F3 casting plant furnaces",
    ["iiex:moltenpuddle writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F3 casting plant furnaces",
    [
      "iiex:mpenergy-shaft-linegear11-ns writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F5 power line",
    ["iiex:mpenergy-bevel-ns writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F5 power line",
    [
      "iiex:mpenergy-flywheel-large-ns writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F5 power line",
    ["iiex:mpenergy-takeoff-e writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F5 power line",
    [
      "iiex:mpenergy-disengagingcoupling-e-drawn writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F5 power line",
    [
      "iiex:mpenergy-breastwheel-large-black-e writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F5 power line",
    [
      "iiex:ore-beddingfloor-black-e writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F3 casting plant furnaces",
    [
      "iiex:ore-beddingfloor-acacia-e writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F3 casting plant furnaces",
    [
      "iiex:pipe-cast-passthrough-black-ns writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F9 steam",
    [
      "iiex:pipe-cast-passthroughbanded-black-ns-n writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F9 steam",
    ["iiex:pipe-cast-bend-de writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F9 steam",
    [
      "iiex:pipe-cast-indicator-ns-d writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F9 steam",
    ["iiex:pipe-fluidintake-e writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F9 steam",
    ["iiex:slagheap writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F3 casting plant furnaces",
    ["iiex:steamcondenser-e writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F9 steam",
    ["iiex:storage-rack-e writes block info and declares no infoLines"] =
      "declares no infoLines; emptied by F1 stations",
    [
      "iiex:woodenaxlewall-black-ns writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F5 power line",
    [
      "iiex:woodenaxlewall-andesite-ns writes block info and declares no infoLines"
    ] = "declares no infoLines; emptied by F5 power line",
    [
      "iiex:woodenaxlewall-acacia-ns writes block info and declares no infoLines"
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
