using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex and exlib block, in each variant and each built structure's cells, whose selection boxes
/// reach past its cell is indexed by the placement alone, in every cell the box covers.</summary>
[Collection(HarmonyCollection.Name)]
public class CellSplitCorpusGuards(ITestOutputHelper output) {
  private static readonly string[] Domains = ["iiex", "exlib"];

  /// <summary>Whether a covered cell leaves a box past its cell unreachable.</summary>
  /// <param name="principal">Whether the box belongs to the placed block itself rather than to a cell of its built
  /// structure.</param>
  /// <param name="owners">The positions the placement indexes at the covered cell.</param>
  /// <param name="pos">The position of the block that gives the box.</param>
  /// <returns>True when the placed block is not among the owners (a principal), or when a structure cell has none.</returns>
  public static bool Unreachable(
    bool principal,
    IReadOnlyList<BlockPos> owners,
    BlockPos pos
  ) => principal ? !owners.Any(o => o.Equals(pos)) : owners.Count == 0;

  // Fails when a block of the corpus gives a selection box past its cell that its placement leaves unindexed
  // over a cell it covers, for want of a call from the block or of the placement hook seeing its class.
  [Fact]
  public void Every_selection_box_past_its_cell_is_reachable_from_each_cell_it_covers() {
    using var fixture = new HarmonyFixture(
      "iiex.cellsplitcorpus",
      typeof(FreeCellReach).Assembly
    );
    using TestWorld world = BlockLaws.Stand(
      BlockLawGuards.Defs.Value.OfType<ExBlockDef>(),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare
    );
    var tasks = new Queue<Action>();
    world
      .Api.Event.When(e =>
        e.EnqueueMainThreadTask(Arg.Any<Action>(), Arg.Any<string>())
      )
      .Do(c => tasks.Enqueue(c.Arg<Action>()));
    void RunTasks() {
      while (tasks.TryDequeue(out Action? task))
        task();
    }
    var sites = new BlockLaws.Sites();
    var findings = new List<string>();
    var reaching = new SortedSet<string>(StringComparer.Ordinal);
    int cases = 0;
    Block solid = BlockLaws.Solid(world);
    foreach (string domain in Domains)
      foreach (
        Block block in Premise.NotEmpty(
          BlockLaws.Blocktypes(world, domain).SelectMany(t => t),
          $"{domain} blocks"
        )
      ) {
        var plain = new BlockLaws.EntityCase(world, block, sites.Next(), null);
        if (!plain.Place(judged: false))
          continue;
        cases++;
        RunTasks();
        Judge(world, block, plain.At, true, reaching, findings);
        BlockLaws.EntityCase? built =
          InteractionLaw.Unplaceable(block) || block is not IFillerHost
            ? null
            : BuiltStructure.Stand(world, block, sites.Next(), solid);
        if (built == null)
          continue;
        RunTasks();
        foreach (BlockPos cell in InteractionLaw.Cells(world, built)) {
          cases++;
          Judge(
            world,
            world.GetBlock(cell),
            cell,
            cell.Equals(built.At),
            reaching,
            findings
          );
        }
      }

    output.WriteLine(
      $"{cases} cases; {reaching.Count} block(s) give boxes past their cell:"
    );
    foreach (string code in reaching)
      output.WriteLine("  " + code);
    foreach (string finding in findings)
      output.WriteLine("  " + finding);
    Assert.NotEmpty(reaching);
    Assert.Empty(findings);
  }

  // Fails when a principal block the placement does not index, or a structure cell with no owner, passes as reachable
  // (mutant: Unreachable returns false).
  [Fact]
  [PlantedDefect(typeof(CellSplitCorpusGuards), nameof(Unreachable))]
  public void A_covered_cell_that_does_not_lead_back_is_unreachable() {
    var at = new BlockPos(1, 2, 3);
    var other = new BlockPos(4, 5, 6);

    Assert.False(Unreachable(true, [at], at));
    Assert.True(Unreachable(true, [other], at));
    Assert.True(Unreachable(true, [], at));
    Assert.False(Unreachable(false, [other], at));
    Assert.True(Unreachable(false, [], at));
  }

  private static void Judge(
    TestWorld world,
    Block block,
    BlockPos pos,
    bool principal,
    SortedSet<string> reaching,
    List<string> findings
  ) {
    foreach (Cuboidf box in block.GetSelectionBoxes(world.Accessor, pos) ?? []) {
      if (box is ReachBox)
        continue;
      foreach (Vec3i cell in CellSplitBlocks.Covered(box)) {
        if (cell.X == 0 && cell.Y == 0 && cell.Z == 0)
          continue;
        reaching.Add(block.Code.ToString());
        BlockPos covered = pos.AddCopy(cell.X, cell.Y, cell.Z);
        IReadOnlyList<BlockPos> owners = FreeCellReach.OwnersOf(covered);
        if (Unreachable(principal, owners, pos))
          findings.Add(
            $"{block.Code} box {box} at {pos} is not reachable from {covered}"
          );
      }
    }
  }
}
