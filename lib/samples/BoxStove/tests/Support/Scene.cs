using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace BoxStove.Tests;

/// <summary>A box stove a player stood, with the hands to pipe, load and light it.</summary>
internal sealed class Scene {
  internal const string Firewood = "game:firewood";

  internal static readonly BlockPos Pos = new(100, 10, 100);

  private readonly TestWorld _world;

  internal TestPlayer Player { get; }

  /// <summary>Stands a stove for a player who is three cells off on its <paramref name="front"/>
  /// side.</summary>
  internal Scene(TestWorld world, BlockFacing? front = null) {
    _world = world;
    Player = world.Player();
    Vec3f to = (front ?? BlockFacing.NORTH).Normalf;
    Player.Entity.Pos.SetPos(
      Pos.ToVec3d().Add(0.5 + to.X * 3, 0, 0.5 + to.Z * 3)
    );
    Place("boxstove:stove-cold-north", Pos);
  }

  internal BlockEntityBoxStove Stove =>
    Assert.IsType<BlockEntityBoxStove>(_world.GetBlockEntity(Pos));

  internal PipeNetwork Run => Assert.IsType<PipeNetwork>(_world.NetworkAt(Pos));

  internal string CodeAt(BlockPos pos) =>
    _world.Accessor.GetBlock(pos).Code.ToString();

  internal static BlockPos Above(int cells) => Pos.UpCopy(cells);

  /// <summary>Places a block as the player's click on the cell under <paramref name="pos"/> does.</summary>
  internal void Place(string code, BlockPos pos) {
    ItemStack stack = Stack(code, 1);
    string failure = "";
    Assert.True(
      stack.Block.TryPlaceBlock(
        _world.World,
        Player.Player,
        stack,
        new BlockSelection {
          Position = pos.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );
  }

  internal Scene Piped(int cells = 2) {
    for (int i = 1; i <= cells; i++)
      Place("boxstove:pipe-boxstove_sheet-straight-ns", Above(i));
    return this;
  }

  /// <summary>Stands a stone on the last of <paramref name="cells"/> pipes.</summary>
  internal Scene Shut(int cells = 2) {
    _world.Accessor.SetBlock(
      _world.World.GetBlock(new AssetLocation("game:rock-granite")).BlockId,
      Above(cells + 1)
    );
    return this;
  }

  /// <summary>Clicks <paramref name="count"/> pieces of <paramref name="fuel"/> in, one a click.</summary>
  internal Scene Fuelled(int count = 1, string fuel = Firewood) {
    Player.Hold(Stack(fuel, count));
    for (int i = 0; i < count; i++)
      Assert.True(Player.Interact(Pos));
    Assert.Null(Player.ActiveSlot.Itemstack);
    return this;
  }

  // What the game asks when a flame is held to the cell.
  private IIgnitable? Flammable =>
    _world.Accessor.GetBlock(Pos).GetInterface<IIgnitable>(_world.World, Pos);

  /// <summary>What the stove answers a flame held to it for <paramref name="seconds"/>.</summary>
  internal EnumIgniteState Answer(float seconds = 3.1f) =>
    Assert
      .IsAssignableFrom<IIgnitable>(Flammable)
      .OnTryIgniteBlock(Player.Entity, Pos, seconds);

  /// <summary>What the stove answers a dead torch held to it for <paramref name="seconds"/>.</summary>
  internal EnumIgniteState Gives(float seconds) =>
    Assert
      .IsAssignableFrom<IIgnitable>(Flammable)
      .OnTryIgniteStack(
        Player.Entity,
        Pos,
        new DummySlot(Stack("game:torch-basic-extinct-up", 1)),
        seconds
      );

  /// <summary>Holds a lit torch to the stove for <paramref name="seconds"/>; its click is the torch's, not the
  /// stove's.</summary>
  internal void Flame(float seconds = 3.3f) {
    ItemStack torch = Stack("game:torch-basic-lit-up", 1);
    Assert.False(Player.Interact(Pos, torch));
    Player.UseHeld(Pos, torch, null, null, false, false, seconds);
    Player.Hold(null);
  }

  internal Scene Lit() {
    Flame();
    Assert.True(Stove.Lit);
    return this;
  }

  internal void Seconds(int seconds) {
    for (int i = 0; i < seconds; i++) {
      _world.AdvanceBlockEntityTime(1000);
      _world.Tick();
    }
  }

  /// <summary>The heat a body next to the stove gets of it.</summary>
  internal float Warmth =>
    _world
      .Accessor.GetBlock(Pos)
      .GetInterface<IHeatSource>(_world.World, Pos)
      .GetHeatStrength(_world.World, Pos, Pos.NorthCopy());

  internal ItemStack Stack(string code, int quantity) {
    var location = new AssetLocation(code);
    CollectibleObject? found =
      (CollectibleObject?)_world.World.GetItem(location)
      ?? _world.World.GetBlock(location);
    Assert.True(found != null, code);
    return new ItemStack(found, quantity);
  }

  /// <summary>Everything the world was given to drop, as "code quantity" lines in order of code.</summary>
  internal IEnumerable<string> Dropped() =>
    _world
      .Drops.GroupBy(s => s.Collectible.Code.ToString())
      .Select(g => $"{g.Key} {g.Sum(s => s.StackSize)}")
      .Order();
}
