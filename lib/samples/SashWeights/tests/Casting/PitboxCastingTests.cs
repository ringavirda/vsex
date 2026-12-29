using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace SashWeights.Tests;

/// <summary>
/// The sample's pit flask as the game loads it: a sand station of 2 x 2 cells with a pit and a cored pattern,
/// all in JSON alone.
/// </summary>
public class PitboxCastingTests {
  private static readonly string Sample = Path.Combine(
    RepoPaths.Mod("sashweights")
  );

  private static readonly BlockPos At = new(40, 100, 40, 0);

  private static readonly Vec3i[] Offsets =
  [
    new(0, 0, 0),
    new(1, 0, 0),
    new(0, 0, -1),
    new(1, 0, -1),
  ];

  private static List<BlockPos> Cells =>
    [.. Offsets.Select(c => At.AddCopy(c.X, c.Y, c.Z))];

  private static ItemStack Stack(TestWorld world, string code, int size = 1) {
    var location = new AssetLocation(code);
    return world.Api.World.GetItem(location) is { } item
      ? new ItemStack(item, size)
      : new ItemStack(world.Api.World.GetBlock(location), size);
  }

  // Stone with a 2 x 2 hole one course deep where the pit flask stands.
  private static (TestWorld World, BlockSandStation Flask) Dug() {
    var world = new TestWorld();
    world.LoadAsGame([Sample]);
    world.World.Side.Returns(EnumAppSide.Server);
    Block stone = world.Api.World.GetBlock(
      new AssetLocation("game:rock-granite")
    );
    for (int x = -3; x <= 4; x++)
      for (int z = -4; z <= 3; z++)
        for (int y = -1; y <= 0; y++)
          world.Place(At.AddCopy(x, y, z), stone);
    foreach (BlockPos cell in Cells)
      world.Place(cell, world.Air);
    var flask = Assert.IsType<BlockSandStation>(
      world.Api.World.GetBlock(new AssetLocation("sashweights:pitbox"))
    );
    return (world, flask);
  }

  private static BlockSelection Aim(BlockPos at) =>
    new() {
      Position = at.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };

  private static string? Refusal(TestWorld world, BlockSandStation flask) {
    string code = "";
    return flask.CanPlaceBlock(
      world.World,
      world.Player().Player,
      Aim(At),
      ref code
    )
      ? null
      : code;
  }

  private static BlockEntitySandStation Stand(
    TestWorld world,
    BlockSandStation flask
  ) {
    Assert.Null(Refusal(world, flask));
    Assert.True(
      flask.DoPlaceBlock(
        world.World,
        world.Player().Player,
        Aim(At),
        new ItemStack(flask)
      )
    );
    return Assert.IsType<BlockEntitySandStation>(world.GetBlockEntity(At));
  }

  // Fails when pitbox.json drops its pit: the flask then stands with a side of the hole open.
  [Fact]
  public void The_pit_flask_is_refused_outside_its_pit() {
    (TestWorld world, BlockSandStation flask) = Dug();
    using TestWorld _ = world;

    world.Place(At.AddCopy(2, 0, 0), world.Air);

    Assert.Equal(BlockSandStation.BadPitCode, Refusal(world, flask));
  }

  // Fails when pattern-eyeweight.json drops its core, core-sashweight.json its sandcore, or pitbox.json its
  // fillerOffsets.
  [Fact]
  public void Rammed_pressed_cored_and_poured_it_gives_eight_sash_weights() {
    (TestWorld world, BlockSandStation flask) = Dug();
    using TestWorld _ = world;
    BlockEntitySandStation station = Stand(world, flask);
    BEBehaviorMoltenCell cell = station.GetBehavior<BEBehaviorMoltenCell>();
    TestPlayer player = world.Player();
    BlockPos far = At.AddCopy(1, 0, -1);

    Assert.True(player.Interact(far, Stack(world, "game:sand-granite")));
    Assert.Equal(SandStationLevel.Full, station.Sand);

    ItemStack pattern = Stack(world, "sashweights:pattern-eyeweight");
    for (int i = 0; i < 8; i++)
      Assert.True(player.Interact(far, pattern));
    Assert.Equal(8, station.Pressed);
    Assert.Equal(120, cell.MaxUnitCapacity);

    ItemStack cores = Stack(world, "sashweights:core-sashweight", 9);
    for (int i = 0; i < 8; i++)
      Assert.True(player.Interact(far, cores));
    Assert.Equal(8, station.Cores);
    Assert.Equal(1, cores.StackSize);

    var sink = (ILiquidMetalSink)station;
    int amount = 120;
    sink.BeginFill(new Vec3d(At.X + 0.5, At.Y + 0.5, At.Z + 0.5));
    sink.ReceiveLiquidMetal(Stack(world, "game:ingot-iron"), ref amount, 1500f);
    sink.OnPourOver();
    Assert.Equal(120, cell.CellAmount);

    player.Hold(null);
    ReflectionHelpers.Invoke(station, "OnServerTick", 1f);
    world.AdvanceHours(200);
    ReflectionHelpers.Invoke(station, "OnServerTick", 1f);
    Assert.True(cell.IsHardened);

    Assert.True(player.Interact(far, null));

    ItemStack weights = Assert.Single(
      player.Hotbar.Select(s => s.Itemstack).OfType<ItemStack>()
    );
    Assert.Equal("sashweights:sashweight", weights.Collectible.Code.ToString());
    Assert.Equal(8, weights.StackSize);
  }

  // Fails when pitbox.json drops its construction or the sand of its pit: nothing comes back.
  [Fact]
  public void Broken_it_gives_back_its_pits_sand_and_no_flask() {
    (TestWorld world, BlockSandStation flask) = Dug();
    using TestWorld _ = world;
    FirstSand.Record(Stand(world, flask), "granite");
    world.Drops.Clear();

    world.World.BlockAccessor.BreakBlock(At, world.Player().Player);

    ItemStack sand = Assert.Single(world.Drops);
    Assert.Equal("game:sand-granite", sand.Collectible.Code.ToString());
    Assert.Equal(2, sand.StackSize);
    Assert.All(Cells, c => Assert.Equal(0, world.GetBlock(c).Id));
  }

  // Fails when a pit station drops no block whether or not sand is recorded on it.
  [Fact]
  public void Placed_by_hand_and_broken_it_gives_back_itself() {
    (TestWorld world, BlockSandStation flask) = Dug();
    using TestWorld _ = world;
    Stand(world, flask);
    world.Drops.Clear();

    world.World.BlockAccessor.BreakBlock(At, world.Player().Player);

    ItemStack dropped = Assert.Single(world.Drops);
    Assert.Equal("sashweights:pitbox", dropped.Collectible.Code.ToString());
    Assert.Equal(1, dropped.StackSize);
  }

  // Fails when the sand is refunded by the block's break alone, which an explosion does not call.
  [Fact]
  public void Blown_up_it_gives_back_its_pits_sand_and_no_flask() {
    (TestWorld world, BlockSandStation flask) = Dug();
    using TestWorld _ = world;
    FirstSand.Record(Stand(world, flask), "granite");
    world.Drops.Clear();

    flask.OnBlockExploded(world.World, At, At, EnumBlastType.RockBlast, null!);
    world.World.BulkBlockAccessor.Commit();

    ItemStack sand = Assert.Single(world.Drops);
    Assert.Equal("game:sand-granite", sand.Collectible.Code.ToString());
    Assert.Equal(2, sand.StackSize);
  }
}
