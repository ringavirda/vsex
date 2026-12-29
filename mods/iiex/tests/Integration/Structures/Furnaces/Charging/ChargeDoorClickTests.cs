using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The clicks of the furnace doors: a held flame and the kiln eye's two controls.</summary>
public class ChargeDoorClickTests {
  private static readonly BlockPos Pos = new(0, 64, 0);

  private static (TestWorld World, TestPlayer Player) Placed(
    string type,
    BlockEntityChargeDoor entity
  ) {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    Block block = TestBlocks.Configure(
      new BlockChargeDoor(),
      $"iiex:furnace-{type}-n",
      97,
      ("type", type),
      ("side", "north")
    );
    entity.Pos = Pos;
    entity.Block = block;
    world.Place(Pos, block, entity);
    world.Attach(entity);
    return (world, TestPlayer.Create(world));
  }

  private static BlockSelection Selection(string? box = null) =>
    new() {
      Position = Pos.Copy(),
      Face = BlockFacing.NORTH,
      SelectionBoxId = box,
    };

  // Fails when a torch held to a coke oven's door swings it (mutant: the LeavesToPlacement line dropped).
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  public void A_held_torch_is_left_the_click_and_the_oven_door_stays_shut(
    int east
  ) {
    var door = new BlockEntityChargeDoor();
    var (world, player) = Placed("cokechargedoor", door);
    player.ActiveSlot.Itemstack = BlowInRig.LitTorch(world);

    bool taken = ((BlockChargeDoor)door.Block).Clicks.Run(
      world.World,
      player.Player,
      Selection(),
      Pos.AddCopy(east, 0, 0)
    );

    Assert.False(taken);
    Assert.False(door.MainOpen);
  }

  // Fails when the register's box swings the door, or the door's opens the register (mutant: the id test of the
  // door rule turned to `!=`).
  [Theory]
  [InlineData(BlockEntityKilnEye.RegisterControl, false, true)]
  [InlineData(null, true, false)]
  public void The_eyes_register_box_works_the_register_and_the_rest_the_door(
    string? box,
    bool open,
    bool register
  ) {
    var eye = new BlockEntityKilnEye();
    var (world, player) = Placed("kilneye", eye);

    bool taken = eye.Block.OnBlockInteractStart(
      world.World,
      player.Player,
      Selection(box)
    );

    Assert.True(taken);
    Assert.Equal(open, eye.MainOpen);
    Assert.Equal(register, eye.RegisterOpen);
  }
}
