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

/// <summary>A padlock bars no work on the cast anvil, as on the game's own, and shows a stranger no line for it; its plate
/// and key are the owner's to take.</summary>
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

  // Fails when the bare anvil gives its key without asking the padlock (mutant: KeepsParts dropped before TakeBack).
  [Theory]
  [InlineData("owner", false)]
  [InlineData("stranger", true)]
  public void Only_the_owner_takes_the_key_off_a_locked_anvil(
    string who,
    bool stays
  ) {
    using var shared = new IiexWorld();
    using var rig = new CastAnvilVerbTests(shared);
    TestWorld world = shared.World;
    BlockEntityCastAnvil anvil = rig.Place("bare");
    TestPlayer smith = world.Player();
    Assert.True(smith.Interact(anvil.Pos, rig.Plate(), sneak: true));
    Assert.True(smith.Interact(anvil.Pos, rig.Key(), sneak: true));
    Padlock(world, anvil);

    Named(world, who).Interact(anvil.Pos);

    Assert.Equal(stays, anvil.Key != null);
    Assert.NotNull(anvil.Plate);
  }

  // Fails when the hold that knocks the key out starts without asking the padlock (mutant: KeepsParts dropped before
  // BeginHold).
  [Theory]
  [InlineData("owner", "iiex:castanvil-bare")]
  [InlineData("stranger", "iiex:castanvil-iron")]
  public void Only_the_owner_knocks_the_key_out_of_a_locked_anvil(
    string who,
    string after
  ) {
    using var shared = new IiexWorld();
    using var rig = new CastAnvilVerbTests(shared);
    TestWorld world = shared.World;
    BlockEntityCastAnvil anvil = rig.Place("iron");
    Padlock(world, anvil);

    Named(world, who)
      .UseControl(
        anvil.Pos,
        BlockCastAnvil.KeyControl,
        rig.Hammer(),
        sneak: true,
        seconds: 1.6f
      );

    Assert.Equal(after, world.Accessor.GetBlock(anvil.Pos).Code.ToString());
  }

  private static TestPlayer Stranger(TestWorld world) =>
    Named(world, "stranger");

  private static TestPlayer Named(TestWorld world, string name) {
    TestPlayer player = world.Player(name);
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
    anvil.Block.CollectibleBehaviors = [.. anvil.Block.BlockBehaviors];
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
