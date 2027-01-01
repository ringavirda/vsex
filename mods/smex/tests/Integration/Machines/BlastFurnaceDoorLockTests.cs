using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>A padlock on the shipped blast furnace door keeps it shut.</summary>
public class BlastFurnaceDoorLockTests {
  private static readonly BlockPos At = new(3, 4, 5);

  // Fails when the door's behavior list asks Door before Lockable.
  [Theory]
  [InlineData("owner", true)]
  [InlineData("stranger", false)]
  public void Only_the_owner_opens_a_locked_door(string who, bool opens) {
    using TestWorld world = LoadedLine.Load(LoadedLine.Mods);
    world.StartModSystem<ModSystemBlockReinforcement>();
    Block block = world.World.Blocks.First(b =>
      b?.Code?.ToString().StartsWith("smex:blastfurnacedoor-") == true
    );
    world.Accessor.SetBlock(block.Id, At);
    BlockEntity entity = world.GetBlockEntity(At)!;
    world.Initialize(entity);
    byte[] data = SerializerUtil.Serialize(
      new Dictionary<int, BlockReinforcement> {
        [(At.Y << 16) | (At.Z << 8) | At.X] = new() {
          PlayerUID = world.Player("owner").Player.PlayerUID,
          Strength = 1,
          Locked = true,
        },
      }
    );
    world
      .Accessor.GetChunkAtBlockPos(At)
      .GetModdata("reinforcements")
      .Returns(data);
    TestPlayer player = world.Player(who);
    player.GameMode = EnumGameMode.Survival;
    // The substitute would otherwise answer a membership, and with it the owner's group.
    player
      .Player.GetGroup(Arg.Any<int>())
      .Returns((PlayerGroupMembership)null!);
    BEBehaviorDoor door = entity.GetBehavior<BEBehaviorDoor>();

    block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection {
        Position = At.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
      }
    );

    Assert.Equal(opens, door.Opened);
  }
}
