using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A multiblock's structure check on the client: the missing-blocks report, the build
/// outline and the in-game errors, and the outline cleared when the structure goes away.</summary>
public class MultiblockClientCheckTests {
  /// <summary>A formed structure at <paramref name="anchor"/> with its wall taken out, now on the
  /// client world.</summary>
  private static (
    TestWorld World,
    TestMegablock Machine,
    BlockPos Wall,
    int WallId
  ) Broken(BlockPos anchor) {
    var (world, machine) = NoSnowCellsTests.Formed(anchor);
    BlockPos wall = anchor.AddCopy(1, 0, 0);
    int wallId = world.Accessor.GetBlock(wall).Id;
    world.Accessor.SetBlock(0, wall);
    machine.Api = world.ClientApi;
    return (world, machine, wall, wallId);
  }

  // HighlightBlocks has a different overload per game version; this matches it by name.
  private static List<List<BlockPos>> Outlines(TestWorld world) =>
    Drawn(world, MultiblockStructure.HighlightSlotId);

  private static List<List<BlockPos>> Refused(TestWorld world) =>
    Drawn(world, BEBehaviorMultiblockLayout.RefusedSlotId);

  private static List<List<BlockPos>> Drawn(TestWorld world, int slot) =>
    world
      .ClientApi.World.ReceivedCalls()
      .Where(c =>
        c.GetMethodInfo().Name == nameof(IWorldAccessor.HighlightBlocks)
        && (int)c.GetArguments()[1]! == slot
      )
      .Select(c => (List<BlockPos>)c.GetArguments()[2]!)
      .ToList();

  private static (
    TestWorld World,
    TestMegablock Machine,
    BlockPos Wall,
    int WallId
  ) Wrong(BlockPos anchor) {
    var (world, machine, wall, wallId) = Broken(anchor);
    Block stone = TestBlocks.Configure(new Block(), "exlib:teststone", 3);
    world.Register(stone);
    world.Accessor.SetBlock(stone.Id, wall);
    return (world, machine, wall, wallId);
  }

  // Fails when the wrong cells are drawn in the slot of the cells still to build.
  [Fact]
  public void A_wrong_cell_is_outlined_in_a_slot_of_its_own() {
    var (world, machine, wall, _) = Wrong(new BlockPos(9600, 10, 0));
    IPlayer player = world.Player().Player;

    machine.Interact(player);

    Assert.Equal([wall], Assert.Single(Refused(world)));
    Assert.Empty(Assert.Single(Outlines(world)));
  }

  // Fails when an empty outline leaves the slot of the wrong cells as it was.
  [Fact]
  public void An_empty_outline_clears_both_slots() {
    var (world, machine, _, _) = Wrong(new BlockPos(9700, 10, 0));
    IPlayer player = world.Player().Player;
    machine.Interact(player);

    BlockEntityMultiblockStructure.HighlightOutline(
      world.ClientApi.World,
      player,
      []
    );

    Assert.Empty(Refused(world)[^1]);
    Assert.Empty(Outlines(world)[^1]);
  }

  // Fails when Interact's client guard never holds on the client.
  [Fact]
  public void An_incomplete_structure_reports_and_outlines_its_missing_block() {
    var (world, machine, wall, _) = Broken(new BlockPos(9000, 10, 0));
    IPlayer player = world.Player().Player;

    machine.Interact(player);

    world
      .ClientApi.Received(1)
      .TriggerIngameError(machine, "incomplete", "missing 1");
    world.ClientApi.Received(1).ShowChatMessage(Arg.Any<string>());
    Assert.Equal([wall], Assert.Single(Outlines(world)));
  }

  // Fails when SetStructureAngle's client guard never holds on the client.
  [Fact]
  public void Turning_it_clears_the_outline_of_the_old_facing() {
    var (world, machine, _, _) = Wrong(new BlockPos(9500, 10, 0));
    IPlayer player = world.Player().Player;
    machine.Interact(player);
    machine.Angle = 90;

    machine.Interact(player);

    Assert.Empty(Outlines(world)[1]);
    Assert.Empty(Refused(world)[1]);
    Assert.Equal(Outlines(world).Count, Refused(world).Count);
  }

  // Fails when Interact's client guard never holds on the client.
  [Fact]
  public void Completing_it_says_so_and_clears_the_outline() {
    var (world, machine, wall, wallId) = Wrong(new BlockPos(9100, 10, 0));
    var notices = new ExNoticeModSystem();
    world.Mods.Register(notices);
    world.ClientApi.ModLoader.Returns(world.Mods);
    ((ICoreAPI)world.ClientApi).ModLoader.Returns(world.Mods);
    IPlayer player = world.Player().Player;
    machine.Interact(player);
    world.Accessor.SetBlock(wallId, wall);

    machine.Interact(player);

    Assert.Equal("complete", notices.Line.TextAt(0));
    Assert.Equal("complete", notices.Line.Code);
    Assert.Empty(Outlines(world)[^1]);
    Assert.Empty(Refused(world)[^1]);
  }

  // Fails when OnBlockRemoved's or OnBlockUnloaded's client guard never holds on the client.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Removing_or_unloading_it_clears_the_outline(bool removed) {
    var (world, machine, _, _) = Wrong(
      new BlockPos(removed ? 9200 : 9300, 10, 0)
    );
    machine.Interact(world.Player().Player);

    if (removed)
      machine.OnBlockRemoved();
    else
      machine.OnBlockUnloaded();

    Assert.Equal(2, Outlines(world).Count);
    Assert.Empty(Outlines(world)[^1]);
    Assert.Empty(Refused(world)[^1]);
  }

  // Fails when FromTreeAttributes' client guard never holds on the client.
  [Fact]
  public void A_sync_that_completes_it_clears_the_outline() {
    var (world, machine, _, _) = Wrong(new BlockPos(9400, 10, 0));
    machine.Interact(world.Player().Player);
    var tree = new TreeAttribute();
    machine.ToTreeAttributes(tree);
    tree.SetBool("structureComplete", true);

    machine.FromTreeAttributes(tree, world.ClientApi.World);

    Assert.Equal(2, Outlines(world).Count);
    Assert.Empty(Outlines(world)[^1]);
    Assert.Empty(Refused(world)[^1]);
  }
}
