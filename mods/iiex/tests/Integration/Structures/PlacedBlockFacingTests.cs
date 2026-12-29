using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using IronIndustryExpanded.BlockStructures.Engine.Blocks;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Blocks a player places by the side he looks toward, placed from each of the four sides: the
/// structure runs from the principal away from him, so its working end is the one on his side.</summary>
public class PlacedBlockFacingTests {
  private static BlockFacing Side(string side) => BlockFacing.FromCode(side)!;

  // Fails when the +180 on the sand bed's StructureAngle is dropped: the slot rows then run toward the
  // player and the basin end lies behind them.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_sand_bed_runs_away_from_the_player(string stand) {
    BlockFacing from = Side(stand);
    var w = new FacingWorld(BlockSandCastingBed.Definitions("iiex").ToArray());

    var placed = (BlockSandCastingBed)
      w.Place(w.Held<BlockSandCastingBed>("side", "n"), from);

    FacingWorld.AssertRunsToward(
      FacingWorld.Footprint(placed, placed.StructureAngle),
      from.Opposite
    );
    Assert.Equal(
      from.Opposite,
      FacingWorld.MeshFacing(BlockFacing.NORTH, placed)
    );
  }

  // Fails when the +180 on the long flask's StructureAngle is dropped: the cells then run toward the player.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_long_flask_runs_away_from_the_player(string stand) {
    BlockFacing from = Side(stand);
    var w = new FacingWorld(
      BlockSandCastingLongFlask.Definitions("iiex").ToArray()
    );

    var placed = (BlockSandCastingLongFlask)
      w.Place(w.Held<BlockSandCastingLongFlask>("side", "n"), from);

    FacingWorld.AssertRunsToward(
      FacingWorld.Footprint(placed, placed.StructureAngle),
      from.Opposite
    );
    Assert.Equal(
      from.Opposite,
      FacingWorld.MeshFacing(BlockFacing.NORTH, placed)
    );
  }

  // Fails when the engine loses its structureTurn of 180: the beam and gear housing then run toward the player
  // and the cylinder end is behind them.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_watt_engine_beam_runs_away_from_the_player(string stand) {
    BlockFacing from = Side(stand);
    var w = new FacingWorld(BlockEngineWatt.Definitions("iiex").ToArray());

    var placed = (BlockEngineWatt)
      w.Place(w.Held<BlockEngineWatt>("side", "n"), from);

    FacingWorld.AssertRunsToward(
      FacingWorld.Footprint(placed, placed.StructureAngle),
      from.Opposite
    );
    Assert.Equal(from, FacingWorld.MeshFacing(BlockFacing.NORTH, placed));
  }

  // Fails when the +180 on the horizontal engine's StructureAngle or its mesh spin is dropped: the
  // cylinder, steam inlet and exhaust end then lie away from the player and the crank end toward him.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_horizontal_engine_cylinder_faces_the_player(string stand) {
    BlockFacing from = Side(stand);
    var w = new FacingWorld(
      BlockEngineHorizontal.Definitions("iiex").ToArray()
    );

    var placed = (BlockEngineHorizontal)
      w.Place(w.Held<BlockEngineHorizontal>("side", "n"), from);

    FacingWorld.AssertRunsToward(
      FacingWorld.Footprint(placed, placed.StructureAngle),
      from.Opposite
    );
    Assert.Equal(from, FacingWorld.MeshFacing(BlockFacing.NORTH, placed));
    Assert.True(placed.HasConnectorAt(from));
  }
}
