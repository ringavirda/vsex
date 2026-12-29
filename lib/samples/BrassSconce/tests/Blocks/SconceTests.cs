using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace BrassSconce.Tests;

/// <summary>The sconce on a wall, on the game's own torch holder classes.</summary>
public class SconceTests : LoadedTest {
  private const string Torch = "game:torch-basic-lit-up";

  private static readonly BlockPos At = new(40, 100, 40, 0);

  private ItemStack Stack(string code) =>
    new(World.World.GetBlock(new AssetLocation(code)));

  private string Standing => World.Accessor.GetBlock(At).Code.ToString();

  // Fails when a state or a side is missing, or the class and its entity are not the game's.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void A_lit_torch_goes_in_and_comes_out_again(string side) {
    World.Accessor.SetBlock(
      World.World.GetBlock(Code("empty", side)).BlockId,
      At
    );
    Assert.IsType<BlockTorchHolder>(World.Accessor.GetBlock(At));
    Assert.IsType<BlockEntityTorchHolder>(World.GetBlockEntity(At));
    TestPlayer player = World.Player();

    Assert.True(player.Interact(At, Stack(Torch)));
    Assert.Equal(Code("filled", side).ToString(), Standing);
    Assert.True(player.ActiveSlot.Empty);

    Assert.True(player.Interact(At, null));
    Assert.Equal(Code("empty", side).ToString(), Standing);
    Assert.Contains(
      player.Hotbar,
      s => s.Itemstack?.Collectible.Code.ToString() == Torch
    );
  }

  // Fails when a side's box is not turned with its shape: the plate must lie on the wall the side names.
  [Theory]
  [InlineData("north", 0.5f, 0f)]
  [InlineData("east", 1f, 0.5f)]
  [InlineData("south", 0.5f, 1f)]
  [InlineData("west", 0f, 0.5f)]
  public void The_plate_lies_on_the_wall_of_its_side(
    string side,
    float x,
    float z
  ) {
    foreach (
      (string state, float top) in new[]
      {
        ("empty", 0.5625f),
        ("filled", 0.875f),
      }
    ) {
      Cuboidf box = Assert.Single(
        World.World.GetBlock(Code(state, side)).SelectionBoxes
      );
      Assert.Equal(top, box.Y2, 0.001f);
      Assert.InRange(x, box.X1 - 0.001f, box.X2 + 0.001f);
      Assert.InRange(z, box.Z1 - 0.001f, box.Z2 + 0.001f);
    }
  }

  // Fails when a broken sconce keeps its torch or is lost.
  [Theory]
  [InlineData("empty", new[] { "brasssconce:sconce-empty-north" })]
  [InlineData("filled", new[] { "brasssconce:sconce-empty-north", Torch })]
  public void A_break_gives_the_empty_sconce_and_its_torch(
    string state,
    string[] dropped
  ) {
    World.Place(At, World.World.GetBlock(Code(state, "east"))!);

    ItemStack[] drops = World
      .Accessor.GetBlock(At)
      .GetDrops(World.World, At, World.Player().Player);

    Assert.Equal(dropped, drops.Select(d => d.Collectible.Code.ToString()));
  }

  private static AssetLocation Code(string state, string side) =>
    new("brasssconce", $"sconce-{state}-{side}");
}
