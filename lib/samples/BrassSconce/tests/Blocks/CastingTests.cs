using System;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;
using Scene = LeverShear.Tests.Scene;

namespace BrassSconce.Tests;

/// <summary>The way of a sconce from the sand of the box flask to the jaw of the lever shear.</summary>
public class CastingTests : LoadedTest {
  private const string Pair = "brasssconce:sconcepair";
  private const string Sconce = "brasssconce:sconce-empty-north";

  private static readonly BlockPos At = new(40, 100, 40, 0);

  private ItemStack Stack(string code, int size = 1) {
    var location = new AssetLocation(code);
    return World.World.GetItem(location) is { } item
      ? new ItemStack(item, size)
      : new ItemStack(World.World.GetBlock(location), size);
  }

  // Casts 200 units of the metal in a flask of the player's own ramming and shakes it out.
  private ItemStack Cast(string metal) {
    World.World.Side.Returns(EnumAppSide.Server);
    World.World.BlockAccessor.SetBlock(
      Stack("brasssconce:boxflask").Block.BlockId,
      At
    );
    var station = Assert.IsType<BlockEntitySandStation>(
      World.GetBlockEntity(At)
    );
    BEBehaviorMoltenCell cell = station.GetBehavior<BEBehaviorMoltenCell>();
    TestPlayer player = World.Player();

    Assert.True(player.Interact(At, Stack("game:sand-granite")));
    Assert.Equal(SandStationLevel.Full, station.Sand);
    Assert.True(player.Interact(At, Stack("brasssconce:pattern-sconce")));
    Assert.Equal(1, station.Pressed);
    Assert.Equal(200, cell.MaxUnitCapacity);

    var sink = (ILiquidMetalSink)station;
    int amount = 200;
    sink.BeginFill(new Vec3d(At.X + 0.5, At.Y + 0.5, At.Z + 0.5));
    sink.ReceiveLiquidMetal(Stack(metal), ref amount, 1200f);
    sink.OnPourOver();
    Assert.Equal(0, amount);
    Assert.Equal(200, cell.CellAmount);

    player.Hold(null);
    ReflectionHelpers.Invoke(station, "OnServerTick", 1f);
    World.AdvanceHours(200);
    ReflectionHelpers.Invoke(station, "OnServerTick", 1f);
    Assert.True(cell.IsHardened);
    Assert.True(player.Interact(At, null));
    Assert.Equal(SandStationLevel.Full, station.Sand);
    Assert.False(station.HasImpression);
    return Assert.Single(
      player.Hotbar.Select(s => s.Itemstack).OfType<ItemStack>()
    );
  }

  // Fails when a file of the flask, the pattern or a job names what is not there, or the shear gives another count.
  [Fact]
  public void Sand_pattern_brass_and_one_cut_give_two_sconces() {
    ItemStack pair = Cast("game:ingot-brass");
    Assert.Equal(Pair, pair.Collectible.Code.ToString());
    Assert.Equal(1, pair.StackSize);

    Scene scene = new Scene(World).Built().Turning();
    Assert.True(scene.Player.Interact(Scene.Pos, pair));
    Assert.Equal(Pair, scene.Shear.Piece!.Collectible.Code.ToString());
    int cuts = 0;
    scene.Hold(
      40,
      () => {
        cuts = Math.Max(cuts, scene.Shear.Cuts);
        return scene.Shear.Piece == null;
      }
    );

    Assert.Null(scene.Shear.Piece);
    Assert.Equal(0, cuts);
    ItemStack sconces = Assert.Single(
      scene.Player.Hotbar.Select(s => s.Itemstack).OfType<ItemStack>(),
      s => s.Collectible.Code.Domain == "brasssconce"
    );
    Assert.Equal(Sconce, sconces.Collectible.Code.ToString());
    Assert.Equal(2, sconces.StackSize);
  }

  // Fails when the job drops its metals: copper then pays the pair.
  [Fact]
  public void Copper_in_the_flask_shakes_out_as_copper_bits() =>
    Assert.Equal(
      "game:metalbit-copper",
      Cast("game:ingot-copper").Collectible.Code.ToString()
    );
}
