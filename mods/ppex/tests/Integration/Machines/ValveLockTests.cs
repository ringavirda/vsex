using System.Collections.Generic;
using ExpandedLib.Testing;
using NSubstitute;
using PipesAndPowerExpanded.BlockNetworkPipe.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace PipesAndPowerExpanded.Tests;

/// <summary>A padlock on the shipped valves: the handwheel and the gate pressure are the owner's.</summary>
public class ValveLockTests {
  private static readonly BlockPos At = new(3, 4, 5);

  // Fails when the valve turns without asking the padlock.
  [Theory]
  [InlineData("owner", true)]
  [InlineData("stranger", false)]
  public void Only_the_owner_turns_a_locked_valve(string who, bool turns) {
    using TestWorld world = LoadedLine.Load("ppex");
    var valve = (BlockEntityValve)Locked(world, "ppex:pipe-valve-");
    bool open = valve.IsOpen();

    Click(world, valve, who);

    Assert.Equal(turns, open != valve.IsOpen());
  }

  // Fails when the pressure valve takes a setting without asking the padlock.
  [Theory]
  [InlineData("owner", true)]
  [InlineData("stranger", false)]
  public void Only_the_owner_sets_a_locked_pressure_valve(string who, bool sets) {
    using TestWorld world = LoadedLine.Load("ppex");
    var valve = (BlockEntityPressureValve)Locked(
      world,
      "ppex:pipe-pressurevalve-"
    );
    float gate = valve.GatePressure;

    Click(world, valve, who);

    Assert.Equal(sets, gate != valve.GatePressure);
  }

  private static void Click(TestWorld world, BlockEntity valve, string who) {
    TestPlayer player = world.Player(who);
    player.GameMode = EnumGameMode.Survival;
    // The substitute would otherwise answer a membership, and with it the owner's group.
    player
      .Player.GetGroup(Arg.Any<int>())
      .Returns((PlayerGroupMembership)null!);
    Assert.True(
      valve.Block.OnBlockInteractStart(
        world.World,
        player.Player,
        new BlockSelection {
          Position = At.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 0.5, 0.5),
        }
      )
    );
  }

  private static BlockEntity Locked(TestWorld world, string code) {
    world.StartModSystem<ModSystemBlockReinforcement>();
    Block block = null!;
    foreach (Block candidate in world.World.Blocks)
      if (candidate?.Code?.ToString().StartsWith(code) == true) {
        block = candidate;
        break;
      }
    world.Accessor.SetBlock(block.Id, At);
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
    return world.GetBlockEntity(At)!;
  }
}
