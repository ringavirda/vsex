using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

public class ExDropsTests {
  private static readonly Vec3d At = new(3.5, 2.6, -4.5);

  // A player whose first ten slots are full but for the room each entry gives in a stack of 64.
  private static (TestWorld World, TestPlayer Player, Item Nail) Room(
    params int[] room
  ) {
    var world = new TestWorld();
    Item nail = world.RegisterItem("game:nail");
    nail.MaxStackSize = 64;
    Item stick = world.RegisterItem("game:stick");
    TestPlayer player = world.Player();
    for (int i = 0; i < TestPlayer.HotbarSlots; i++)
      player.Hotbar[i].Itemstack =
        i < room.Length
          ? new ItemStack(nail, 64 - room[i])
          : new ItemStack(stick);
    return (world, player, nail);
  }

  // Fails when the rest is dropped only on the game's false, or the answer is the game's own (mutant: GiveOrDrop
  // returning what TryGiveItemstack returned).
  [Theory]
  [InlineData(new[] { 20 }, true, 0)]
  [InlineData(new[] { 5 }, false, 7)]
  [InlineData(new int[0], false, 12)]
  [InlineData(new[] { 5, 4 }, false, 3)]
  [InlineData(new[] { 5, 4, 3 }, true, 0)]
  public void What_found_no_room_is_dropped(int[] room, bool all, int dropped) {
    var (world, player, nail) = Room(room);

    bool given = world.World.GiveOrDrop(
      player.Player,
      new ItemStack(nail, 12),
      At
    );

    Assert.Equal(all, given);
    if (dropped == 0)
      Assert.Empty(world.Drops);
    else {
      (ItemStack rest, Vec3d at) = Assert.Single(world.Spawns);
      Assert.Equal(dropped, rest.StackSize);
      Assert.Equal((At.X, At.Y, At.Z), (at.X, at.Y, at.Z));
    }
    for (int i = 0; i < room.Length; i++)
      if (dropped > 0)
        Assert.Equal(64, player.Hotbar[i].StackSize);
  }

  // Fails when a player who is not there loses the stack or throws.
  [Fact]
  public void With_no_player_the_whole_stack_is_dropped() {
    var (world, _, nail) = Room();

    Assert.False(world.World.GiveOrDrop(null, new ItemStack(nail, 12), At));

    Assert.Equal(12, Assert.Single(world.Drops).StackSize);
  }

  // Fails when a null or empty stack is spawned or reported as given.
  [Fact]
  public void A_stack_of_nothing_gives_and_drops_nothing() {
    var (world, player, nail) = Room(20);

    Assert.False(world.World.GiveOrDrop(player.Player, null, At));
    Assert.False(
      world.World.GiveOrDrop(player.Player, new ItemStack(nail, 0), At)
    );

    Assert.Empty(world.Drops);
  }

  // Fails when Give drops the rest or takes it off the stack.
  [Fact]
  public void Give_leaves_on_the_stack_what_did_not_fit() {
    var (world, player, nail) = Room(5);
    var stack = new ItemStack(nail, 12);

    Assert.False(player.Player.InventoryManager.Give(stack));

    Assert.Equal(7, stack.StackSize);
    Assert.Empty(world.Drops);
  }

  [Theory]
  [InlineData(0.5, 0.6, 0.5, 0.71)]
  [InlineData(0.5, 0.8, 0.5, 0.8)]
  [InlineData(0.9, 0.6, 0.5, 0.6)]
  [InlineData(0.5, 0.6, 0.9, 0.6)]
  [InlineData(0.2, 0.6, 0.5, 0.91)]
  public void A_point_inside_a_box_is_raised_onto_it(
    double x,
    double y,
    double z,
    double expected
  ) {
    var world = new TestWorld();
    var block = TestBlocks.Configure(new Block(), "exlib:deck", 1);
    block.CollisionBoxes =
    [
      new Cuboidf(0.1f, 0f, 0.25f, 0.75f, 0.7f, 0.75f),
      new Cuboidf(0.1f, 0.7f, 0.25f, 0.3f, 0.9f, 0.75f),
    ];
    var pos = new BlockPos(-3, 2, -5);
    world.Place(pos, block);

    Vec3d at = world.World.BlockAccessor.OnTop(
      new Vec3d(pos.X + x, pos.Y + y, pos.Z + z)
    );

    Assert.Equal(pos.X + x, at.X, 3);
    Assert.Equal(pos.Y + expected, at.Y, 3);
    Assert.Equal(pos.Z + z, at.Z, 3);
  }
}
