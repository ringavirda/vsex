using IronIndustryExpanded.BlockStructures.Forming;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The refusal key of a machine for a piece it has no job for, by whether the workbench works the piece.</summary>
[Collection(ItemViewsCollection.Name)]
public class BenchWorkTests(WorkbenchSequenceTests.BenchWorld shared)
  : IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  private ItemStack Stack(string code) =>
    new(shared.World.World.GetItem(new AssetLocation(code))!);

  // Fails when the bench key is not chosen for the 21 line blank the workbench drills, on any of the three machines
  // (mutant: BenchWork.Refusal returns the plain key).
  [Fact]
  public void A_blank_drilled_at_the_bench_gets_the_bench_key_on_every_machine() {
    ItemStack blank = Stack("iiex:castlinegearblank-21");

    foreach (string machine in new[] { "drillpress", "shaper", "lathe" })
      Assert.Equal(
        $"iiex-{machine}-nojob-bench",
        BenchWork.Refusal(shared.World.World, blank, $"iiex-{machine}-nojob")
      );
  }

  // Fails when the bench key is chosen for a piece no bench recipe takes (mutant: Takes returns true for any stack).
  [Fact]
  public void A_piece_no_bench_recipe_takes_keeps_the_plain_key() {
    Assert.Equal(
      "iiex-lathe-nojob",
      BenchWork.Refusal(
        shared.World.World,
        Stack("game:stick"),
        "iiex-lathe-nojob"
      )
    );
  }
}
