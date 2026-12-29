using System;
using System.Collections.Generic;
using System.Linq;
using BurdenMaker.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace BurdenMaker.Tests;

/// <summary>The burdenmaker blocks under <see cref="BlockLaws"/>: a
/// <see cref="BlockFilledMegastructure"/> with <c>ExOrientable</c>, a <c>side</c> group and
/// construction stages, so the placement, break, megablock, draw, info, reload, neighbour, interaction and
/// container laws judge exlib's own megastructure class. Each law's counts and findings are printed; only
/// the draw findings of <c>DrawAllowed</c> are allowed.</summary>
[GuardOf(typeof(BlockLaws), nameof(BlockLaws.Run))]
public class BlockLawGuards(ITestOutputHelper output) {
  private static readonly Lazy<BlockLaws.Result> Laws = new(() => {
    var defs = DefinitionGoldens.Collect(
      "burdenmaker",
      typeof(BlockBurdenmaker).Assembly
    );
    Premise.Covers(defs.Select(DefinitionGoldens.RelativePath), "burdenmaker");
    return BlockLaws.Run(
      "burdenmaker",
      defs,
      [
        typeof(BlockStructureFiller).Assembly,
        typeof(IndustryModule).Assembly,
        typeof(BlockBurdenmaker).Assembly,
      ]
    );
  });

  /// <summary>Law, then the blocktypes it judged at its last green run; fewer means the law stopped
  /// seeing blocks it saw.</summary>
  private static readonly Dictionary<string, int> Floors = new() {
    ["placement"] = 1,
    ["break"] = 1,
    ["megablock"] = 1,
    ["draw"] = 1,
    ["info"] = 1,
    ["reload"] = 1,
    ["neighbour"] = 1,
    ["interaction"] = 1,
    ["container"] = 1,
  };

  private const string HopperPlatesDrawn =
    "the hopper plates from stage 3 flare 0.1 of a block above the hopper cells";

  private const string LidBarDrawn =
    "from stage 4 the lids' bar over the basin also stands 0.125 of a block above the basin cells";

  private static Dictionary<string, string> DrawAllowed() =>
    new() {
      [
        "burdenmaker:burdenmaker-black-n stage 3 draws 72 of 1080 vertices outside its footprint, up to 0.1 blocks beyond, bounds -1..2 0..2.1 -1..1"
      ] = HopperPlatesDrawn,
      [
        "burdenmaker:burdenmaker-black-n stage 4 draws 114 of 1488 vertices outside its footprint, up to 0.13 blocks beyond, bounds -1..2 0..2.1 -1..1"
      ] = HopperPlatesDrawn + "; " + LidBarDrawn,
    };

  private void Judge(string law, Dictionary<string, string>? allowed = null) {
    BlockLaws.Law result = Laws.Value[law];
    output.WriteLine(result.ToString());
    foreach (string finding in result.Findings)
      output.WriteLine("  " + finding);
    Assert.True(
      result.Blocks >= Floors[law],
      $"the {law} law judged {result.Blocks} burdenmaker blocktype(s), below its floor of "
        + $"{Floors[law]}: a drop means the law stopped seeing blocks"
    );
    FindingLists.Assert(
      result.Findings,
      allowed ?? [],
      new Dictionary<string, string>(),
      allowed == null ? BlockLaws.CodeOf : null
    );
  }

  // Fails when ExOrientable reports a placement without placing the block.
  [Fact]
  public void Every_placement_lands_a_declared_side() => Judge("placement");

  // Fails when the burdenmaker drops its own code beside its stage refund.
  [Fact]
  public void The_burdenmaker_breaks_whole_and_refunds_its_stages() =>
    Judge("break");

  // Fails when the burdenmaker draws nothing or draws outside its footprint, placed, at a stage or formed.
  [Fact]
  public void The_burdenmaker_draws_inside_its_footprint_in_every_facing_and_stage() =>
    Judge("draw", DrawAllowed());

  // Fails when BlockFilledMegastructure.OnBlockRemoved skips RemoveFillers.
  [Fact]
  public void The_burdenmaker_holds_its_fillers_exactly_while_it_stands() =>
    Judge("megablock");

  // Fails when the burdenmaker's GetBlockInfo throws or logs.
  [Fact]
  public void The_burdenmaker_shows_its_info_fresh_ticked_and_reloaded() =>
    Judge("info");

  // Fails when the burdenmaker's FromTreeAttributes throws on the tree it saved.
  [Fact]
  public void The_burdenmaker_reloads_with_its_tree_and_info() =>
    Judge("reload");

  // Fails when the burdenmaker drops its entity on a neighbour change.
  [Fact]
  public void The_burdenmaker_stands_as_it_was_when_a_neighbour_comes_and_goes() =>
    Judge("neighbour");

  // Fails when a click with an item the burdenmaker's help names changes nothing.
  [Fact]
  public void The_burdenmaker_answers_every_click_its_help_names() =>
    Judge("interaction");

  // Fails when the burdenmaker's break leaves the stack it accepted undropped.
  [Fact]
  public void The_burdenmaker_keeps_what_it_accepts_and_drops_it_when_broken() =>
    Judge("container");
}
