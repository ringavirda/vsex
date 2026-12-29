using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Boards laid for the timber bedding floor under its diagram are not cut into cogs.</summary>
[Collection(ItemViewsCollection.Name)]
public class WorkbenchDiagramHoldTests(WorkbenchSequenceTests.BenchWorld shared)
  : IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  private const string Bedding = "iiex:diagram-ore-beddingfloor";
  private const string Floor = "iiex:bedding floor (timber)";
  private const string Canal = "iiex:diagram-molten-canal";

  private readonly TestWorld _world = shared.World;

  private BlockEntityWorkbench Boards(string? diagram) {
    BlockPos pos = new(4, 1, 4);
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:crafting-workbench-n")
    );
    var bench = new BlockEntityWorkbench { Pos = pos, Block = block };
    _world.Place(pos, block, bench);
    _world.Initialize(bench);
    RccFake.Complete(bench);
    bench.GridSlotArray[0].Itemstack = new ItemStack(
      _world.World.GetItem(new AssetLocation("game:plank-oak")),
      6
    );
    if (diagram != null)
      bench.Inventory[BlockEntityWorkbench.DiagramSlot].Itemstack =
        new ItemStack(
          _world.World.GetItem(new AssetLocation(diagram))
        );
    return bench;
  }

  // Fails when LaidRecipe takes a recipe of no diagram while the grid is partway to one of the diagram's.
  [Fact]
  public void Boards_for_the_bedding_floor_cut_no_cogs() {
    BlockEntityWorkbench bench = Boards(Bedding);
    TestPlayer player = TestPlayer.Create(_world);

    Assert.Null(bench.LaidRecipe(player.Player));
    Assert.False(bench.TryCraft(player.Player));
    Assert.True(bench.Inventory[BlockEntityWorkbench.GridSlots].Empty);
    Assert.Equal(6, bench.GridSlotArray[0].StackSize);
  }

  // Fails when a diagram that wants no board holds the cogs back as well, or an empty slot does.
  [Theory]
  [InlineData(null)]
  [InlineData(Canal)]
  public void Boards_cut_cogs_under_no_diagram_that_wants_them(string? diagram) {
    BlockEntityWorkbench bench = Boards(diagram);
    TestPlayer player = TestPlayer.Create(_world);

    Assert.Equal(
      "iiex:cog-oak",
      bench.LaidRecipe(player.Player)?.Output.ResolvedItemStack
        .Collectible.Code.ToString()
    );
  }

  // Fails when the diagram holds back its own recipe.
  [Fact]
  public void The_finished_bedding_floor_grid_gives_the_floor() {
    BlockEntityWorkbench bench = Boards(Bedding);
    bench.GridSlotArray[1].Itemstack = new ItemStack(
      _world.World.GetItem(
        new AssetLocation("game:metalnailsandstrips-iron")
      ),
      2
    );
    TestPlayer player = TestPlayer.Create(_world);

    Assert.Equal(
      Floor,
      bench.LaidRecipe(player.Player)?.Name?.ToString(),
      ignoreCase: true
    );
  }
}
