using System;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The protection law against a block that keeps out of the way of a held item, one that takes every click and
/// one that throws.</summary>
public class ProtectionLawTests {
  private static BlockLaws.Law Run(string code, Type block) =>
    ProtectionLaw.Run(
      BlockLaws.Stand(
        [ExBlockDef.Create("test", code).Class("test-" + code)],
        [typeof(BlockStructureFiller).Assembly],
        world => world.RegisterClass("test-" + code, block),
        [ExItemDef.Create("test", "token")]
      ),
      "test"
    );

  // Fails when the law names a block that answers an empty hand alone, or judges none.
  [Fact]
  public void A_block_that_answers_an_empty_hand_is_accepted() {
    BlockLaws.Law law = Run("emptyhanded", typeof(EmptyHanded));

    Assert.Equal((1, 6), (law.Blocks, law.Cases));
    Assert.Empty(law.Findings);
  }

  // Fails when a swallowed click is not named; with shift the game asks the item first.
  [Fact]
  [PlantedDefect(typeof(ProtectionLaw), nameof(ProtectionLaw.Run))]
  public void A_block_that_takes_every_click_is_found() {
    BlockLaws.Law law = Run("greedy", typeof(Greedy));

    Assert.Equal(4, law.Findings.Count);
    Assert.All(law.Findings, f => Assert.EndsWith("was taken by the block", f));
    Assert.Equal(2, law.Findings.Count(f => f.Contains("with padlock")));
    Assert.DoesNotContain(law.Findings, f => f.Contains("shift"));
  }

  // Fails when a click that throws ends the law or goes unnamed.
  [Fact]
  [PlantedDefect(typeof(ProtectionLaw), nameof(ProtectionLaw.Run))]
  public void A_click_that_throws_is_found() {
    BlockLaws.Law law = Run("throwing", typeof(Throwing));

    Assert.Equal(4, law.Findings.Count);
    Assert.All(
      law.Findings,
      f => Assert.EndsWith("threw InvalidOperationException: broken", f)
    );
  }

  private sealed class EmptyHanded : Block {
    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => byPlayer.InventoryManager.ActiveHotbarSlot.Empty;
  }

  private sealed class Greedy : Block {
    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => true;
  }

  private sealed class Throwing : Block {
    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => throw new InvalidOperationException("broken");
  }
}
