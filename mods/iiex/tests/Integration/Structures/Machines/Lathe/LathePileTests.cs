using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The chip heap the lathe draws on the bed: its step by the chips' count against their stack
/// size, and the shape elements it leaves out at each step.</summary>
[Collection(IiexWorldCollection.Name)]
public class LathePileTests : IClassFixture<IiexWorld> {
  private const int Stack = 30;

  private readonly LatheStationTests _stations;
  private readonly TestWorld _world;

  public LathePileTests(IiexWorld shared) {
    _stations = new LatheStationTests(shared);
    _world = shared.World;
  }

  // Fails when the second threshold admits a count past two thirds (mutant: `<` for `<=` at two thirds).
  [Theory]
  [InlineData(0, 0)]
  [InlineData(1, 1)]
  [InlineData(10, 1)]
  [InlineData(11, 2)]
  [InlineData(20, 2)]
  [InlineData(21, 3)]
  [InlineData(30, 3)]
  public void The_pile_step_follows_the_count_against_the_stack(
    int count,
    int step
  ) {
    Assert.Equal(step, BlockEntityLathe.PileStepOf(count, Stack));
  }

  private BlockEntityLathe WithChips(int count) {
    LatheStationTests.Stand s = _stations.Stood();
    Item chips = _world.World.GetItem(new AssetLocation("test:chips"))!;
    chips.MaxStackSize = Stack;
    s.Lathe.Inventory[BlockEntityMachineTool.ChipsSlot].Itemstack =
      count > 0 ? new ItemStack(chips, count) : null;
    return s.Lathe;
  }

  // Fails when the hidden list ignores the heap (mutant: the pile rule dropped from HiddenElements).
  [Theory]
  [InlineData(0, new[] { "ChipPile1", "ChipPile2", "ChipPile3" })]
  [InlineData(10, new[] { "ChipPile2", "ChipPile3" })]
  [InlineData(20, new[] { "ChipPile3" })]
  [InlineData(30, new string[0])]
  public void The_drawing_hides_the_heaps_above_the_step(
    int count,
    string[] hidden
  ) {
    BlockEntityLathe lathe = WithChips(count);

    Assert.Equal(
      hidden,
      (lathe.HiddenElements() ?? []).Where(e => e.StartsWith("ChipPile"))
    );
  }

  // Fails when only the stages' groups are tesselated (mutants: Compose = Drawn dropped from Initialize; Drawn
  // returning built unchanged).
  [Fact]
  public void The_motion_layer_draws_the_heaps_the_stages_leave_out() {
    BlockEntityLathe lathe = WithChips(30);
    System.Func<string[]?, string[]?> compose = (
      (MotionSetup)
        ReflectionHelpers.GetField(
          lathe.GetBehavior<BEBehaviorMotion>()!,
          "_setup"
        )!
    ).Compose!;
    string[] built =
    [
      "Base/*",
      "SpindleGroup/*",
      "GearGroup/*",
      "TurretGroup/*",
    ];

    string[] drawn = compose(built)!;

    Assert.All(
      ["ChipPile1", "ChipPile2", "ChipPile3"],
      p => Assert.True(ExShapeElements.Matches(p, drawn), p)
    );
    Assert.All(built, b => Assert.Contains(b, drawn));
  }

  // Fails when the cutter's rule is lost beside the heap's (mutants: HiddenElements returns only the heaps).
  [Fact]
  public void A_lathe_without_a_cutter_still_hides_the_tools() {
    BlockEntityLathe lathe = WithChips(30);
    lathe.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack = null;

    Assert.Equal(
      [
        "CutterRod",
        "BarPacking",
        "BoringBar",
        "BoringBarLong",
        "BladePacking",
        "BladeShim",
        "PartingBlade",
      ],
      lathe.HiddenElements()
    );
  }
}
