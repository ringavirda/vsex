using System;
using System.Collections.Generic;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A crucible held by a sneaking player over a padlocked sink, whose use goes past the block's own
/// click.</summary>
[Collection(ExHarmonyCollection.Name)]
public sealed class CrucibleFillerLockTests : IDisposable {
  private const int Group = 7;

  private static readonly BlockPos Principal = new(3, 4, 5);

  private readonly HarmonyFixture _patches = new(
    "exlibtest.cruciblelock",
    typeof(CrucibleFillerPourPatch).Assembly
  );
  private readonly TestWorld _world = new();
  private readonly Sink _sink = new();

  public CrucibleFillerLockTests() {
    _world.StartModSystem<ModSystemBlockReinforcement>();
    _world.RegisterItem("game:ingot-iron", 1500f);
    var block = TestBlocks.Configure(new Block(), "exlibtest:sink", 40);
    var lockable = new BlockBehaviorLockable(block);
    block.BlockBehaviors = [lockable];
    block.CollectibleBehaviors = [.. block.BlockBehaviors];
    block.CollectibleBehaviors = [lockable];
    _world.Place(Principal, block, _sink);
    _world.Attach(_sink);
    var filler = new BlockEntityStructureFiller {
      Principal = Principal.Copy(),
    };
    _world.Place(
      Principal.EastCopy(),
      TestBlocks.Configure(
        new BlockStructureFiller(),
        "exlib:structurefiller",
        41
      ),
      filler
    );
    _world.Attach(filler);
  }

  public void Dispose() => _patches.Dispose();

  // Red while the step of the crucible asks no padlock, or asks it at the aimed filler (mutants: StepPrefix answers
  // true; LockedSink asks at blockSel.Position).
  [Theory]
  [InlineData(0, "stranger", false)]
  [InlineData(1, "stranger", false)]
  [InlineData(0, "owner", true)]
  [InlineData(1, "owner", true)]
  [InlineData(0, "member", true)]
  [InlineData(1, "member", true)]
  public void A_padlocked_sink_takes_a_crucible_from_its_owner_and_group_only(
    int east,
    string who,
    bool pours
  ) {
    Padlock();
    IPlayer player = Pourer(who);

    bool goes = Step(player, Crucible(), east);

    Assert.Equal(pours, goes);
    Assert.Equal(pours ? 2 : 0, _sink.Units);
  }

  // Red while the start asks no padlock, or leaves a refused use to the block and the off hand (mutants: StartPrefix
  // answers true; handHandling left as it is).
  [Theory]
  [InlineData(0, "stranger", false)]
  [InlineData(1, "stranger", false)]
  [InlineData(0, "owner", true)]
  [InlineData(1, "member", true)]
  public void A_padlocked_sink_begins_a_pour_for_its_owner_and_group_only(
    int east,
    string who,
    bool begins
  ) {
    Padlock();

    EnumHandHandling handling = Start(Pourer(who), Crucible(), east, true);

    Assert.Equal(EnumHandHandling.PreventDefault, handling);
    Assert.Equal(begins ? 1 : 0, _sink.Begun);
  }

  // Red when the padlock is read off a record that locks nothing, or off a block without the behavior.
  [Theory]
  [InlineData(true, false)]
  [InlineData(false, true)]
  public void An_unlocked_sink_takes_a_strangers_crucible(
    bool lockable,
    bool locked
  ) {
    Padlock(locked);
    if (!lockable)
      _sink.Block.BlockBehaviors = [];
    _sink.Block.CollectibleBehaviors = [.. _sink.Block.BlockBehaviors];

    Assert.True(Step(Pourer("stranger"), Crucible(), 0));

    Assert.Equal(2, _sink.Units);
  }

  // Red when a refused pour tells twice, or not at all where the block's own click has not told (mutants: the step
  // tells without the pouring key; firstEvent, the sneak term or the cell term dropped).
  [Theory]
  [InlineData(0, true, 1)]
  [InlineData(1, true, 1)]
  [InlineData(1, false, 1)]
  [InlineData(0, false, 0)]
  public void A_refused_pour_tells_the_stranger_once(
    int east,
    bool sneak,
    int told
  ) {
    Padlock();
    IPlayer player = Pourer("stranger", onClient: true);
    player.Entity.Controls.ShiftKey = sneak;
    ItemStack crucible = Crucible();

    Start(player, crucible, east, true);
    for (int step = 0; step < 3; step++)
      Step(player, crucible, east);
    Start(player, crucible, east, false);
    Step(player, crucible, east);

    AssertTold(told);
  }

  // Red when a pour that meets the padlock ends without a word (mutant: the step's Tell dropped).
  [Fact]
  public void A_pour_padlocked_on_its_way_ends_and_tells_the_stranger_once() {
    IPlayer player = Pourer("stranger", onClient: true);
    ItemStack crucible = Crucible();
    Start(player, crucible, 0, true);
    Assert.True(Step(player, crucible, 0));

    Padlock();

    Assert.False(Step(player, crucible, 0));
    AssertTold(1);
    Assert.Equal(2, _sink.Units);
  }

  private void AssertTold(int times) =>
    _world
      .ClientApi.Received(times)
      .TriggerIngameError(_sink.Block, "locked", Arg.Any<string>());

  private IPlayer Pourer(string who, bool onClient = false) {
    IPlayer player = _world.Player(who).Player;
    player
      .GetGroup(Arg.Any<int>())
      .Returns(c =>
        who == "member" && c.Arg<int>() == Group
          ? new PlayerGroupMembership()
          : null!
      );
    if (onClient) {
      IModLoader mods = _world.Api.ModLoader;
      _world.ClientApi.ModLoader.Returns(mods);
      var client = Substitute.For<IWorldAccessor>();
      client.Api.Returns(_world.ClientApi);
      client.Side.Returns(EnumAppSide.Client);
      client.BlockAccessor.Returns(_world.Accessor);
      client.Calendar.Returns(_world.World.Calendar);
      client.PlayerByUid(Arg.Any<string>()).Returns(player);
      client
        .GetItem(Arg.Any<int>())
        .Returns(c => _world.World.GetItem(c.Arg<int>()));
      player.Entity.World = client;
    }
    return player;
  }

  private ItemStack Crucible() {
    var crucible = TestBlocks.Configure(
      new BlockSmeltedContainer(),
      "game:crucible-blue-smelted",
      42
    );
    var stack = new ItemStack(crucible);
    crucible.SetContents(
      stack,
      MoltenMetal.CreateStack(_world.World, "game:ingot-iron", 1700f)!,
      100
    );
    crucible.SetTemperature(_world.World, stack, 1700f);
    return stack;
  }

  private static BlockSelection Aim(int east) =>
    new() {
      Position = Principal.AddCopy(east, 0, 0),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };

  private static EnumHandHandling Start(
    IPlayer player,
    ItemStack crucible,
    int east,
    bool firstEvent
  ) {
    var handling = EnumHandHandling.NotHandled;
    crucible.Collectible.OnHeldInteractStart(
      new DummySlot(crucible),
      player.Entity,
      Aim(east),
      null,
      firstEvent,
      ref handling
    );
    return handling;
  }

  private static bool Step(IPlayer player, ItemStack crucible, int east) =>
    crucible.Collectible.OnHeldInteractStep(
      1f,
      new DummySlot(crucible),
      player.Entity,
      Aim(east),
      null
    );

  private void Padlock(bool locked = true) {
    byte[] data = SerializerUtil.Serialize(
      new Dictionary<int, BlockReinforcement> {
        [(Principal.Y << 16) | (Principal.Z << 8) | Principal.X] = new() {
          PlayerUID = _world.Player("owner").Player.PlayerUID,
          GroupUid = Group,
          Strength = 1,
          Locked = locked,
        },
      }
    );
    foreach (
      IBlockAccessor blocks in new[]
      {
        _world.Accessor,
        _world.ClientApi.World.BlockAccessor,
      }
    )
      blocks
        .GetChunkAtBlockPos(Principal)
        .GetModdata("reinforcements")
        .Returns(data);
  }

  private sealed class Sink : BlockEntity, ILiquidMetalSink {
    public int Units { get; private set; }
    public int Begun { get; private set; }
    public bool CanReceiveAny => true;

    public bool CanReceive(ItemStack metal) => true;

    public void BeginFill(Vec3d hitPosition) => Begun++;

    public void ReceiveLiquidMetal(
      ItemStack metal,
      ref int amount,
      float temperature
    ) {
      Units += amount;
      amount = 0;
    }

    public void OnPourOver() { }
  }
}
