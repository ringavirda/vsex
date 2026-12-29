using System.Collections.Generic;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A padlock bars no work on the cast anvil, as on the game's own, and shows a stranger no line.</summary>
[Collection(HarmonyCollection.Name)]
public class CastAnvilLockTests {
  // Fails when the anvil's pipeline asks the padlock before its verbs.
  [Fact]
  public void A_stranger_works_a_locked_anvil() {
    using var shared = new IiexWorld();
    using var rig = new CastAnvilVerbTests(shared);
    TestWorld world = shared.World;
    BlockEntityCastAnvil anvil = rig.Place("bare");
    Padlock(world, anvil);
    TestPlayer stranger = Stranger(world);

    Assert.True(stranger.Interact(anvil.Pos, rig.Plate(), sneak: true));
    Assert.True(stranger.Interact(anvil.Pos, rig.Key(), sneak: true));

    Assert.NotNull(anvil.Plate);
    Assert.NotNull(anvil.Key);
  }

  // Fails when a click the anvil passes on still asks its Lockable behavior (mutant: IgnoresLock() dropped from
  // the anvil's pipeline).
  [Fact]
  public void A_click_the_locked_anvil_passes_on_shows_no_line() {
    using var shared = new IiexWorld();
    using var rig = new CastAnvilVerbTests(shared);
    TestWorld world = shared.World;
    BlockEntityCastAnvil anvil = rig.Place("bare");
    ClientTwin.Stand(world, anvil);
    Padlock(world, anvil);
    TestPlayer stranger = Stranger(world);
    stranger.LookAt(anvil.Pos, BlockCastAnvil.HornControl);
    // The client's stand-in refuses every claim, and the behaviors are asked only past one.
    world
      .ClientApi.World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(true);

    Assert.False(
      anvil.Block.OnBlockInteractStart(
        world.ClientApi.World,
        stranger.Player,
        stranger.Player.CurrentBlockSelection
      )
    );

    world
      .ClientApi.DidNotReceive()
      .TriggerIngameError(
        Arg.Any<object>(),
        Arg.Any<string>(),
        Arg.Any<string>()
      );
  }

  private static TestPlayer Stranger(TestWorld world) {
    TestPlayer player = world.Player("stranger");
    player.GameMode = EnumGameMode.Survival;
    // The substitute would otherwise answer a membership, and with it the owner's group.
    player
      .Player.GetGroup(Arg.Any<int>())
      .Returns((PlayerGroupMembership)null!);
    return player;
  }

  private static void Padlock(TestWorld world, BlockEntityCastAnvil anvil) {
    world.RegisterClass("Lockable", typeof(BlockBehaviorLockable));
    world.StartModSystem<ModSystemBlockReinforcement>();
    anvil.Block.BlockBehaviors = [new BlockBehaviorLockable(anvil.Block)];
    BlockPos pos = anvil.Pos;
    byte[] data = SerializerUtil.Serialize(
      new Dictionary<int, BlockReinforcement> {
        [(pos.Y % 32 << 16) | (pos.Z % 32 << 8) | (pos.X % 32)] = new() {
          PlayerUID = world.Player("owner").Player.PlayerUID,
          Strength = 1,
          Locked = true,
        },
      }
    );
    foreach (
      IBlockAccessor blocks in new[]
      {
        world.Accessor,
        world.ClientApi.World.BlockAccessor,
      }
    )
      blocks.GetChunkAtBlockPos(pos).GetModdata("reinforcements").Returns(data);
  }
}
