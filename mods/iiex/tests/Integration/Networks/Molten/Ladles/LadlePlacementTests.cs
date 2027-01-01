using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Networks.Molten.Ladles;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The ladle is put down by a click on the ground: its bottom row takes the aimed cell, the outlet cell
/// stays free under the principal, and the lever faces the player.</summary>
public class LadlePlacementTests {
  private static FacingWorld Stand() =>
    new([
      .. BlockLadle.Definitions("iiex"),
      .. BlockMoltenCanalStart.Definitions("iiex"),
    ]);

  // Fails when the ladle's lift is 0: the principal then stands in the aimed cell and the standards of the bottom
  // row fall into the ground.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void A_click_on_the_ground_stands_the_ladle_with_its_bottom_row_on_it(
    string stand
  ) {
    BlockFacing from = BlockFacing.FromCode(stand)!;
    var w = Stand();
    w.PlaceGroundBelow();
    var held = w.Held<BlockLadle>("side", "n");

    var placed = (BlockLadle)w.Place(held, from);

    BlockPos principal = FacingWorld.Pos.UpCopy();
    Assert.Equal(0, w.World.GetBlock(FacingWorld.Pos).Id);
    Assert.Equal(
      FacingWorld.Pos.Y,
      placed.ReservedCellsAt(w.World.World, principal).Min(c => c.Pos.Y)
    );
  }

  // Fails when the placement drops the lever from its choice: the ladle then turns to the look and the standards
  // stand one behind the other along it.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_ladle_lever_faces_the_player(string stand) {
    BlockFacing from = BlockFacing.FromCode(stand)!;
    var w = Stand();
    w.PlaceGroundBelow();
    var held = w.Held<BlockLadle>("side", "n");

    var placed = (BlockLadle)w.Place(held, from);
    Vec3i lever = ExOrientation.RotateOffset(1, 0, 0, placed.StructureAngle);

    Assert.Equal((from.Normali.X, from.Normali.Z), (lever.X, lever.Z));
    Assert.Equal(placed.Code, w.PlacedBlockOf(held, from)!.Code);
  }

  // Fails when the lift ignores the canal: the ladle then stands one above the canal start it was aimed at, and
  // the canal start no longer lies under the nozzle.
  [Fact]
  public void A_click_on_a_canal_start_stands_the_ladle_over_it() {
    var w = Stand();
    w.PlaceGroundBelow();
    w.World.Place(
      FacingWorld.Pos,
      w.Defined.OfType<BlockMoltenCanalStart>().First()
    );
    var held = w.Held<BlockLadle>("side", "n");
    BlockPos above = FacingWorld.Pos.UpCopy();

    Assert.Equal(0, held.PlacingLift(w.World.World, above));
    Assert.Equal(1, held.PlacingLift(w.World.World, FacingWorld.Pos));
  }

  // Fails when the server refuses the ladle for the canal its click is sent into, or takes the canal (mutant:
  // ignoreServerReplaceableTest dropped from the ladle).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_server_stands_a_ladle_over_a_canal(bool sentIntoCanal) {
    var w = Stand();
    w.PlaceGroundBelow();
    Block canal = w.Defined.OfType<BlockMoltenCanalStart>().First();
    w.World.Place(FacingWorld.Pos, canal);
    TestPlayer player = w.World.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(
      FacingWorld.Pos.X + 5.5,
      FacingWorld.Pos.Y + 0.5,
      FacingWorld.Pos.Z + 0.5
    );
    player.Hold(new ItemStack(w.Held<BlockLadle>("side", "n")));

    Assert.Null(
      ServerPlacing.Refusal(
        w.World,
        player,
        new BlockSelection {
          Position = sentIntoCanal ? FacingWorld.Pos : FacingWorld.Pos.UpCopy(),
          Face = sentIntoCanal ? BlockFacing.EAST : BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 0.5, 0.5),
          DidOffset = true,
        }
      )
    );

    Assert.IsType<BlockLadle>(w.World.GetBlock(FacingWorld.Pos.UpCopy()));
    Assert.Equal(canal, w.World.GetBlock(FacingWorld.Pos));
  }
}
