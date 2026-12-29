using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The sand casting bed is laid finished by the diagram click, and a placed bed takes no more
/// sand.</summary>
public class SandBedConstructionTests {
  // Fails when a placed bed is left unfinished or a finished bed takes a further block of sand.
  [Fact]
  public void A_placed_bed_is_finished_and_takes_no_sand() {
    TestWorld world = SandBedBoxesTests.StandPlaced();
    Block sandBlock = TestBlocks.Configure(
      new Block(),
      "game:sand-andesite",
      9091,
      ("rock", "andesite")
    );
    world.Register(sandBlock);
    BlockSandCastingBed block = SandBedBoxesTests.PlaceBed(world, 0, 3, 0);
    BlockPos pos = SandBedBoxesTests.Origin;
    TestPlayer player = world.Player();
    player.Entity.WatchedAttributes.SetString("playerUID", "test");
    world.World.PlayerByUid("test").Returns(player.Player);
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        world.GetBlockEntity(pos)!.GetBehavior<ExRightClickConstructable>()!,
        "rcc"
      )!;
    var sel = new BlockSelection { Position = pos.Copy() };
    player.Hold(null);

    Assert.True(
      world
        .GetBlockEntity(pos)!
        .GetBehavior<ExRightClickConstructable>()!
        .IsComplete
    );
    Assert.Equal(0, rcc.CurrentCompletedStage);
    player.Hotbar[0].Itemstack = new ItemStack(
      sandBlock,
      BlockSandCastingBed.SandPaid
    );
    block.OnBlockInteractStart(world.World, player.Player, sel);
    Assert.Equal(0, rcc.CurrentCompletedStage);
    Assert.Equal(BlockSandCastingBed.SandPaid, player.Hotbar[0].StackSize);
  }
}
