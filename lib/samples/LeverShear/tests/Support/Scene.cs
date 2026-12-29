using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace LeverShear.Tests;

/// <summary>A lever shear placed by a player, with the hands to build it and a water wheel to turn it.</summary>
internal sealed class Scene {
  internal sealed record Stage(string Tool, string Code, int Quantity);

  internal static readonly Stage[] Stages =
  [
    new("game:hammer-iron", "game:metalplate-iron", 2),
    new("game:hammer-iron", "game:ingot-iron", 1),
    new("game:hammer-iron", "game:ingot-iron", 2),
    new("game:wrench-iron", "game:metalplate-iron", 1),
  ];

  internal static readonly BlockPos Pos = new(100, 10, 100);

  private readonly TestWorld _world;

  internal TestPlayer Player { get; }

  // The side of the shear its jaw is on.
  private readonly BlockFacing _front;

  /// <summary>Places a shear for a player who stands three cells off on its <paramref name="front"/>
  /// side.</summary>
  internal Scene(TestWorld world, BlockFacing? front = null) {
    _world = world;
    _front = front ?? BlockFacing.NORTH;
    Player = world.Player();
    Player.Entity.Pos.SetPos(
      Pos.ToVec3d()
        .Add(0.5, 0, 0.5)
        .Add(_front.Normalf.X * 3, 0, _front.Normalf.Z * 3)
    );
    ItemStack placed = Stack("levershear:shear-n", 1);
    string failure = "";
    Assert.True(
      placed.Block.TryPlaceBlock(
        world.World,
        Player.Player,
        placed,
        new BlockSelection {
          Position = Pos.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );
  }

  internal BlockEntityLeverShear Shear =>
    Assert.IsType<BlockEntityLeverShear>(_world.GetBlockEntity(Pos));

  internal ExRightClickConstructable Construction =>
    Shear.GetBehavior<ExRightClickConstructable>()!;

  /// <summary>The cell behind the jaw, which holds the axle port.</summary>
  internal BlockPos Tail => Pos.AddCopy(_front.Opposite);

  /// <summary>The side of the tail cell the shaft stub stands out of, at the right hand of a
  /// player who faces the jaw.</summary>
  internal BlockFacing PortFace => _front.GetCCW();

  internal BEBehaviorMPFillerPort Port =>
    _world.GetBlockEntity(Tail)!.GetBehavior<BEBehaviorMPFillerPort>()!;

  internal void Pay(Stage stage) {
    Player.Hotbar[1].Itemstack = Stack(stage.Code, stage.Quantity);
    Player.Interact(Pos, Stack(stage.Tool, 1));
  }

  internal Scene Built() {
    foreach (Stage stage in Stages)
      Pay(stage);
    Assert.True(Construction.IsComplete);
    Player.Hold(null);
    return this;
  }

  /// <summary>Stands an axle on the port and a wheel over rapid water at its far end, and runs it up to
  /// speed.</summary>
  internal Scene Turning() {
    bool alongX = PortFace.Axis == EnumAxis.X;
    BlockPos axle = Tail.AddCopy(PortFace);
    BlockPos hub = axle.AddCopy(PortFace);
    Block water = Block(alongX ? "rapidwater-s-7" : "rapidwater-e-7");
    for (int d = -2; d <= 2; d++)
      _world.Place(
        alongX ? hub.AddCopy(0, -1, d) : hub.AddCopy(d, -1, 0),
        water
      );
    _world.Accessor.SetBlock(
      Block(alongX ? "woodenaxle-we" : "woodenaxle-ns").BlockId,
      axle
    );
    _world.Accessor.SetBlock(
      Block("waterwheel-3m-" + PortFace.Code).BlockId,
      hub
    );
    var wheel = _world
      .GetBlockEntity(hub)!
      .GetBehavior<BEBehaviorRightClickConstructable>();
    var tree = new TreeAttribute();
    tree.SetInt("currentStage", wheel.Stages);
    wheel.FromTreeAttributes(tree, _world.World);
    Run(20);
    return this;
  }

  internal void Run(float seconds) {
    for (int ms = 0; ms < seconds * 1000; ms += 20)
      _world.AdvanceBlockEntityTime(20);
  }

  /// <summary>Holds the use key on the shear while the world runs, until <paramref name="done"/>, the shear
  /// lets the hold go or <paramref name="seconds"/> are over.</summary>
  internal void Hold(float seconds, Func<bool>? done = null) {
    Assert.True(Player.Interact(Pos));
    var selection = new BlockSelection {
      Position = Pos.Copy(),
      Face = BlockFacing.UP,
    };
    for (int tenth = 1; tenth <= seconds * 10; tenth++) {
      Run(0.1f);
      if (
        done?.Invoke() == true
        || !Shear.Block.OnBlockInteractStep(
          tenth / 10f,
          _world.World,
          Player.Player,
          selection
        )
      )
        return;
    }
  }

  internal ItemStack Stack(string code, int quantity) {
    var location = new AssetLocation(code);
    CollectibleObject? found =
      (CollectibleObject?)_world.World.GetItem(location)
      ?? _world.World.GetBlock(location);
    Assert.True(found != null, code);
    return new ItemStack(found, quantity);
  }

  // A loaded world leaves OnLoaded of the game's own blocks to the caller.
  private Block Block(string code) {
    Block? found = _world.World.GetBlock(new AssetLocation("game", code));
    Assert.True(found != null, code);
    found!.OnLoaded(_world.Api);
    return found;
  }

  /// <summary>Everything the world was given to drop, as "code quantity" lines in order of code.</summary>
  internal IEnumerable<string> Dropped() =>
    _world
      .Drops.GroupBy(s => s.Collectible.Code.ToString())
      .Select(g => $"{g.Key} {g.Sum(s => s.StackSize)}")
      .Order();
}
