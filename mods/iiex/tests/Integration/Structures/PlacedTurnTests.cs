using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Networks.Energy.Wheels.Flywheels;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The variant a megablock's placement turns to, asked of <c>PlacedBlock</c> for a player standing on
/// each of the four sides: the preview draws the footprint of it, so it is what the placement puts down.</summary>
public class PlacedTurnTests {
  private static BlockFacing Side(string side) => BlockFacing.FromCode(side)!;

  [Theory]
  [InlineData("north", "ns", false)]
  [InlineData("east", "we", false)]
  [InlineData("south", "ns", false)]
  [InlineData("west", "we", false)]
  [InlineData("north", "ns", true)]
  [InlineData("east", "we", true)]
  [InlineData("south", "ns", true)]
  [InlineData("west", "we", true)]
  public void A_flywheel_turns_by_the_axis_of_the_side_stood_on(
    string stand,
    string orientation,
    bool large
  ) {
    var w = new FacingWorld(
      large
        ? BlockFlywheelLarge.Definitions("iiex").ToArray()
        : BlockFlywheel.Definitions("iiex").ToArray()
    );

    Block placed = w.PlacedBlockOf(
      w.Held<BlockFlywheel>("orientation", "ns"),
      Side(stand)
    )!;

    Assert.Equal(orientation, placed.Variant["orientation"]);
  }

  [Theory]
  [InlineData("north", "s")]
  [InlineData("east", "w")]
  [InlineData("south", "n")]
  [InlineData("west", "e")]
  public void A_belly_helve_turns_to_the_way_the_player_looks(
    string stand,
    string orientation
  ) {
    var w = new FacingWorld(BlockBellyHelve.Definitions("iiex").ToArray());

    Block placed = w.PlacedBlockOf(
      w.Held<BlockBellyHelve>("orientation", "n"),
      Side(stand)
    )!;

    Assert.Equal(orientation, placed.Variant["orientation"]);
  }

  [Theory]
  [InlineData("north", "n")]
  [InlineData("east", "e")]
  [InlineData("south", "s")]
  [InlineData("west", "w")]
  public void A_kiln_eye_sits_on_the_side_the_player_stands(
    string stand,
    string side
  ) {
    var w = new FacingWorld(
      BlockChargeDoor
        .Definitions("iiex")
        .Single(d =>
          (string)d.ToJson()["variantgroups"]![0]!["states"]![0]! == "kilneye"
        )
    );

    Block placed = w.PlacedBlockOf(
      w.Held<BlockChargeDoor>("side", "n"),
      Side(stand)
    )!;

    Assert.Equal(side, placed.Variant["side"]);
  }

  // Fails when the +270 in BlockCupolaTop.PlacedBlock is dropped: the side then equals the look and the door
  // lands on the player's right.
  [Theory]
  [InlineData("north", "w")]
  [InlineData("east", "n")]
  [InlineData("south", "e")]
  [InlineData("west", "s")]
  public void A_cupola_top_turns_its_door_to_the_player(
    string stand,
    string side
  ) {
    var w = new FacingWorld(BlockCupolaTop.Definitions("iiex").ToArray());

    Block placed = w.PlacedBlockOf(
      w.Held<BlockCupolaTop>("side", "n"),
      Side(stand)
    )!;

    Assert.Equal(side, placed.Variant["side"]);
    if (stand != "east")
      return;
    var top = (BlockCupolaTop)
      w.Place(w.Held<BlockCupolaTop>("side", "n"), Side(stand));
    List<BlockPos> cells = FacingWorld.Footprint(top, top.StructureAngle);
    Assert.Contains(FacingWorld.Pos.WestCopy(2), cells);
    Assert.DoesNotContain(FacingWorld.Pos.NorthCopy(2), cells);
    FacingWorld.AssertRunsToward(cells, Side(stand).Opposite);
  }

  // Fails when the turn of a cold blast top in BlockShaftTop.PlacedBlock is the cupola's: the side then puts the
  // door at the player's back.
  [Theory]
  [InlineData("north", "e")]
  [InlineData("east", "s")]
  [InlineData("south", "w")]
  [InlineData("west", "n")]
  public void A_cold_blast_top_turns_its_door_to_the_player(
    string stand,
    string side
  ) {
    var w = new FacingWorld(BlockColdBlastTop.Definitions("iiex").ToArray());

    Block placed = w.PlacedBlockOf(
      w.Held<BlockColdBlastTop>("side", "n"),
      Side(stand)
    )!;

    Assert.Equal(side, placed.Variant["side"]);
  }

  // Fails when BlockShaftTop.PlacedBlock never looks for the hearth under the top, or looks at the wrong cell: a
  // top standing on its furnace's hearth then takes the look, not the hearth's side.
  [Theory]
  [InlineData(false, "w", "north")]
  [InlineData(false, "e", "east")]
  [InlineData(false, "s", "south")]
  [InlineData(false, "e", "west")]
  [InlineData(true, "e", "north")]
  [InlineData(true, "s", "east")]
  [InlineData(true, "w", "south")]
  [InlineData(true, "n", "west")]
  public void A_top_on_its_hearth_takes_the_hearths_side(
    bool cupola,
    string hearthSide,
    string stand
  ) {
    var w = cupola
      ? new FacingWorld(
        BlockCupolaTop
          .Definitions("iiex")
          .ToArray()
          .Concat(BlockCupolaHearth.Definitions("iiex"))
          .ToArray()
      )
      : new FacingWorld(
        BlockColdBlastTop
          .Definitions("iiex")
          .ToArray()
          .Concat(BlockColdBlastHearth.Definitions("iiex"))
          .ToArray()
      );
    BlockShaftTop top = cupola
      ? w.Held<BlockCupolaTop>("side", "n")
      : w.Held<BlockColdBlastTop>("side", "n");
    Block hearth = cupola
      ? w.Held<BlockCupolaHearth>("side", hearthSide)
      : w.Held<BlockColdBlastHearth>("side", hearthSide);
    Vec3i off = ExOrientation.RotateOffset(
      cupola ? 1 : -1,
      cupola ? 5 : 10,
      0,
      ExOrientation.AngleFromSide(hearthSide)
    );
    w.World.Accessor.SetBlock(
      hearth.Id,
      FacingWorld.Pos.AddCopy(-off.X, -off.Y, -off.Z)
    );

    Block placed = w.PlacedBlockOf(top, Side(stand))!;

    Assert.Equal(hearthSide, placed.Variant["side"]);
  }

  // Fails when BlockShaftTop.PlacedBlock takes only a hearth of its own side: a top whose throat stands on a hearth
  // turned another way then takes the look, not the side that puts the hearth's throat under it.
  [Theory]
  [InlineData(false, "n", "n")]
  [InlineData(false, "n", "e")]
  [InlineData(false, "e", "s")]
  [InlineData(false, "s", "w")]
  [InlineData(false, "w", "e")]
  [InlineData(true, "n", "w")]
  [InlineData(true, "e", "n")]
  [InlineData(true, "s", "s")]
  [InlineData(true, "w", "e")]
  public void A_top_on_a_hearth_of_another_turn_takes_the_side_over_the_throat(
    bool cupola,
    string hearthSide,
    string topSide
  ) {
    var w = cupola
      ? new FacingWorld(
        BlockCupolaTop
          .Definitions("iiex")
          .ToArray()
          .Concat(BlockCupolaHearth.Definitions("iiex"))
          .ToArray()
      )
      : new FacingWorld(
        BlockColdBlastTop
          .Definitions("iiex")
          .ToArray()
          .Concat(BlockColdBlastHearth.Definitions("iiex"))
          .ToArray()
      );
    BlockShaftTop top = cupola
      ? w.Held<BlockCupolaTop>("side", "n")
      : w.Held<BlockColdBlastTop>("side", "n");
    Block hearth = cupola
      ? w.Held<BlockCupolaHearth>("side", hearthSide)
      : w.Held<BlockColdBlastHearth>("side", hearthSide);
    Vec3i off = ExOrientation.RotateOffset(
      cupola ? 1 : -1,
      cupola ? 5 : 10,
      0,
      ExOrientation.AngleFromSide(topSide)
    );
    w.World.Accessor.SetBlock(
      hearth.Id,
      FacingWorld.Pos.AddCopy(-off.X, -off.Y, -off.Z)
    );

    Block placed = w.PlacedBlockOf(top, Side("north"))!;

    Assert.Equal(topSide, placed.Variant["side"]);
  }

  // Fails when the +90 in BlockCupolaHearth.PlacedBlock is dropped: the side then equals the look and the
  // tuyere at layout south faces the player instead of the iron tap.
  [Theory]
  [InlineData("north", "e")]
  [InlineData("east", "s")]
  [InlineData("south", "w")]
  [InlineData("west", "n")]
  public void A_cupola_hearth_turns_its_iron_tap_to_the_player(
    string stand,
    string side
  ) {
    var w = new FacingWorld(BlockCupolaHearth.Definitions("iiex").ToArray());

    Block placed = w.PlacedBlockOf(
      w.Held<BlockCupolaHearth>("side", "n"),
      Side(stand)
    )!;

    Assert.Equal(side, placed.Variant["side"]);
  }
}
