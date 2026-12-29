using System;
using System.Linq;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using IronIndustryExpanded.Items;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Sneak on a belted pulley with a belt, an empty hand and the crowbar, and on the second click of a belt: each gesture does its own work and none shadows another.</summary>
[Collection(IiexWorldCollection.Name)]
public class PulleyGestureTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private const string ShaftCode = "iiex:mpenergy-shaft-main-ns";
  private const string PulleyCode = "iiex:pulley-1-main";

  private readonly TestWorld _world = shared.World;

  private ItemStack Stack(string code, int count = 1) =>
    new(_world.World.GetItem(new AssetLocation(code)), count);

  private BEBehaviorPulley Pulley(BlockPos cell) =>
    Assert.IsType<BEBehaviorPulley>(
      _world
        .World.BlockAccessor.GetBlockEntity(cell)
        ?.GetBehavior<BEBehaviorPulley>()
    );

  // A shaft on the ground with a second one on a floor of its own at each end, so a pulley on the cell has two carrying points to span from.
  private BlockPos Shaft(BlockPos ground) {
    Block block = _world.World.GetBlock(new AssetLocation(ShaftCode));
    block.OnLoaded(_world.Api);
    _world.Place(
      ground,
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );
    TestPlayer maker = _world.Player();
    maker.GameMode = EnumGameMode.Creative;
    BlockPos cell = ground.UpCopy();
    maker.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    string failure = "";
    Assert.True(
      block.TryPlaceBlock(
        _world.World,
        maker.Player,
        new ItemStack(block),
        new BlockSelection {
          Position = ground.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 0.5, 0.5),
        },
        ref failure
      )
    );
    BlockPos beside = cell.AddCopy(0, 0, -1);
    _world.Place(
      beside.DownCopy(),
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );
    _world.World.BlockAccessor.SetBlock(block.BlockId, beside);
    BlockPos front = cell.AddCopy(0, 0, 1);
    _world.Place(
      front.DownCopy(),
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );
    _world.World.BlockAccessor.SetBlock(block.BlockId, front);
    return cell;
  }

  private TestPlayer Survivor(BlockPos cell) {
    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    player.OffHandSlot.Itemstack = Stack("game:hammer-iron");
    player.Hotbar[1].Itemstack = Stack("iiex:shaftkey", 4);
    return player;
  }

  private object? Server(
    string type,
    string method,
    TestPlayer player,
    params (string Name, object Value)[] set
  ) {
    Type spec = typeof(ExpandedLib.Assembling.HandAssemblySpec);
    object packet = Activator.CreateInstance(
      spec.Assembly.GetType("ExpandedLib.Assembling." + type)!
    )!;
    foreach ((string name, object value) in set)
      packet.GetType().GetField(name)!.SetValue(packet, value);
    return spec
      .Assembly.GetType("ExpandedLib.Assembling.HandAssemblyServer")!
      .GetMethod(method)!
      .Invoke(null, [_world.World, player.Player, packet]);
  }

  private static string? Code(object? result) =>
    result?.GetType().GetField("Code")!.GetValue(result) as string;

  private (BlockPos A, BlockPos B, TestPlayer Player) Fitted() {
    BlockPos ground = shared.Cell(4);
    _world
      .World.GetBlock(new AssetLocation("iiex:mpenergy-shaft-pulley1-ns"))
      .OnLoaded(_world.Api);
    BlockPos a = Shaft(ground);
    BlockPos b = Shaft(ground.EastCopy(3));
    TestPlayer player = Survivor(a);
    foreach (BlockPos cell in new[] { a, b }) {
      player.Hold(Stack(PulleyCode));
      Assert.Null(
        Code(
          Server(
            "AssemblyFit",
            "Fit",
            player,
            ("X", cell.X),
            ("Y", cell.Y),
            ("Z", cell.Z),
            ("Slot", player.ActiveNumber),
            ("ItemCode", PulleyCode)
          )
        )
      );
    }
    return (a, b, player);
  }

  private (BlockPos A, BlockPos B, TestPlayer Player) Belted() {
    var (a, b, player) = Fitted();
    Assert.Null(ItemBelt.TryString(_world.World, a, b, 0f, false));
    Assert.True(Pulley(a).Belted && Pulley(b).Belted);
    _world.Drops.Clear();
    return (a, b, player);
  }

  // The client's press of the right button on the pulley with the player's main hand: whether hand assembly claims it, and the packets it sent.
  private (bool Claimed, int Sent) Press(TestPlayer player, BlockPos cell) {
    Type type =
      typeof(ExpandedLib.Assembling.HandAssemblySpec).Assembly.GetType(
        "ExpandedLib.Assembling.HandAssemblyControl"
      )!;
    var channel = Substitute.For<IClientNetworkChannel>();
    object control = Activator.CreateInstance(
      type,
      channel,
      (Action<string, string[]>)((_, _) => { })
    )!;
    var aim = new BlockSelection {
      Position = cell.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
    };
    type.GetMethod("Refresh")!
      .Invoke(control, [_world.World, player.Player, aim]);
    bool claimed = (bool)
      type.GetMethod("Press")!
        .Invoke(control, [_world.World, player.Player, aim, true])!;
    return (
      claimed,
      channel.ReceivedCalls().Count(c => c.GetMethodInfo().Name == "SendPacket")
    );
  }

  // Fails when OnClick claims a sneak click with a belt in hand (mutant: drop slot.Empty from BEBehaviorPulley.OnClick), or hand assembly claims a sneak press of any item on a fixed piece (mutant: HandAssemblyControl.Press without the Short return).
  [Fact]
  public void Sneak_with_a_belt_leaves_a_belted_pair_alone() {
    var (a, b, player) = Belted();
    ItemStack belt = Stack("iiex:belt");

    bool taken = player.Interact(a, belt, sneak: true);
    (bool claimed, int sent) = Press(player, a);

    Assert.False(taken);
    Assert.False(claimed);
    Assert.Equal(0, sent);
    Assert.True(Pulley(a).Fitted && Pulley(b).Fitted);
    Assert.True(Pulley(a).Belted && Pulley(b).Belted);
    Assert.Same(belt, player.ActiveSlot.Itemstack);
    Assert.Empty(_world.Drops);
  }

  private void Fixing(BlockPos cell, bool fixedPiece) =>
    Assert
      .IsType<ExpandedLib.Assembling.BEBehaviorAssembled>(
        _world
          .World.BlockAccessor.GetBlockEntity(cell)
          ?.GetBehavior<ExpandedLib.Assembling.BEBehaviorAssembled>()
      )
      .Fixed = fixedPiece;

  private void Wrench(TestPlayer player, BlockPos cell) =>
    ((BlockNetworkNode)_world.World.BlockAccessor.GetBlock(cell)).Rotate(
      player.Entity,
      new BlockSelection { Position = cell.Copy(), Face = BlockFacing.UP },
      1
    );

  // Fails when Rotate stops telling the wrench holder of a fitted pulley about the crowbar (mutant: BlockCastIronPulleyShaft.Rotate with the Fitted check inverted).
  [Fact]
  public void Wrench_on_a_fitted_pulley_names_the_crowbar() {
    var (a, _, player) = Fitted();
    Fixing(a, false);

    Wrench(player, a);

    player
      .ServerPlayer!.Received(1)
      .SendIngameError(
        "iiex-pulley-crowbar",
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
  }

  // Fails when Rotate names the crowbar on a fixed fitted pulley, which the base refusal answers (mutant: BlockCastIronPulleyShaft.Rotate without the Fixed check).
  [Fact]
  public void Wrench_on_a_fixed_pulley_leaves_the_base_refusal() {
    var (a, _, player) = Fitted();
    Fixing(a, true);

    Wrench(player, a);

    player
      .ServerPlayer!.DidNotReceive()
      .SendIngameError(
        "iiex-pulley-crowbar",
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
  }

  // Fails when Rotate names the crowbar on a bare shaft (mutant: BlockCastIronPulleyShaft.Rotate with the Fitted check inverted).
  [Fact]
  public void Wrench_on_a_bare_shaft_says_nothing_of_the_crowbar() {
    BlockPos cell = Shaft(shared.Cell(4));
    TestPlayer player = Survivor(cell);

    Wrench(player, cell);

    player
      .ServerPlayer!.DidNotReceive()
      .SendIngameError(
        "iiex-pulley-crowbar",
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
  }

  // Fails when sneak with an empty hand no longer takes the belt back, or takes a pulley with it (mutant: BEBehaviorPulley.OnClick skips DropBelt).
  [Fact]
  public void Sneak_with_an_empty_hand_takes_the_belt_back() {
    var (a, b, player) = Belted();

    player.Interact(a, null, sneak: true);

    Assert.True(Pulley(a).Fitted && Pulley(b).Fitted);
    Assert.False(Pulley(a).Belted || Pulley(b).Belted);
    Assert.Equal(
      1,
      _world.Drops.Count(s => s.Collectible.Code.ToString() == "iiex:belt")
    );
  }

  // Fails when the crowbar's sneak press is not claimed by hand assembly or the take-off leaves the belt strung (mutant: BEBehaviorPulley.TakeOff without DropBelt).
  [Fact]
  public void Sneak_with_the_crowbar_takes_the_pulley_off() {
    var (a, b, player) = Belted();
    int keys = player
      .Hotbar.Where(s => s.Itemstack?.Collectible.Code.Path == "shaftkey")
      .Sum(s => s.StackSize);
    player.Hold(CrowbarTool.In(_world));
    player.Sneaking = true;

    bool taken = player.Interact(a, player.ActiveSlot.Itemstack, sneak: true);
    (bool claimed, int sent) = Press(player, a);
    string? refusal = Code(
      Server(
        "AssemblyTakeOff",
        "TakeOff",
        player,
        ("X", a.X),
        ("Y", a.Y),
        ("Z", a.Z)
      )
    );

    Assert.True(taken);
    Assert.True(claimed);
    Assert.Equal(1, sent);
    Assert.Null(refusal);
    Assert.False(Pulley(a).Fitted);
    Assert.True(Pulley(b).Fitted);
    Assert.False(Pulley(b).Belted);
    Assert.Equal(
      1,
      _world.Drops.Count(s => s.Collectible.Code.ToString() == "iiex:belt")
    );
    Assert.Equal(
      keys + 1,
      player
        .Hotbar.Where(s => s.Itemstack?.Collectible.Code.Path == "shaftkey")
        .Sum(s => s.StackSize)
    );
  }

  // Fails when the held belt's second click with sneak is claimed by the block, or strung open (mutant: OnHeldInteractStart passes crossed: false).
  [Fact]
  public void Sneak_on_the_second_click_strings_the_belt_crossed() {
    var (a, b, player) = Fitted();
    ItemStack belt = Stack("iiex:belt", 2);
    player.UseHeld(a, belt, null, null, false, false, 0f);

    bool taken = player.Interact(b, belt, sneak: true);
    player.UseHeld(b, belt, null, null, true, false, 0f);

    Assert.False(taken);
    Assert.Equal(
      -1,
      _world
        .World.BlockAccessor.GetBlockEntity(a)!
        .GetBehavior<BEBehaviorMpBelt>()!
        .Sign
    );
    Assert.True(Pulley(a).Belted && Pulley(b).Belted);
  }
}
