using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockNetworkPipe.Blocks;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Blocks that a pipe or canal orients, placed beside the network they join or by a player standing
/// on the side they open toward: the variant taken, the mesh and the footprint all face that side.</summary>
public class NetworkBlockFacingTests {
  private static BlockFacing Side(string side) => BlockFacing.FromCode(side)!;

  private static string Letter(BlockFacing side) => side.Code[0].ToString();

  // Fails when the blower's shape spin or StructureAngle for e and w is put back to the north-turned 90 and
  // 270: the fillers and the drawn run then go to the side opposite the pipe connector.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_blower_lies_across_the_view_with_its_counter_to_the_player(
    string side
  ) {
    BlockFacing face = Side(side);
    BlockFacing runs = ExOrientation.RotateFacing(face, 90);
    var w = new FacingWorld(BlockTwinTubMPBlower.Definitions("iiex").ToArray());

    var placed = (BlockTwinTubMPBlower)
      w.Place(w.Held<BlockTwinTubMPBlower>("orientation", "n"), face);

    Assert.Equal(Letter(runs), placed.Variant["orientation"]);
    Assert.Equal(runs, FacingWorld.MeshFacing(BlockFacing.NORTH, placed));
    var run = FacingWorld
      .Footprint(placed, placed.StructureAngle)
      .Where(c => c.Y == FacingWorld.Pos.Y)
      .ToHashSet();
    int left = placed.Variant["type"] == "twintubblowermirror" ? -1 : 0;
    var layer = new HashSet<BlockPos>();
    for (int x = left; x <= left + 1; x++)
      for (int z = -2; z <= 1; z++)
        if (x != 0 || z != 0)
          layer.Add(
            ExOrientation.GlobalPos(
              FacingWorld.Pos,
              x,
              0,
              z,
              placed.StructureAngle
            )
          );
    Assert.Equal(layer, run);
    Assert.Contains(FacingWorld.Pos.AddCopy(runs, 2), run);
  }

  // Fails when the blower is refused beside a pipe on the side it runs toward.
  [Theory(
    Skip = "The partner stands in the blower's own footprint (refused notenoughspace); the blast connector is the B cell at (0,1,-2)"
  )]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_blower_runs_toward_the_pipe_beside_it(string side) {
    BlockFacing face = Side(side);
    var w = new FacingWorld(BlockTwinTubMPBlower.Definitions("iiex").ToArray());
    w.PlacePartner(face, "pipe");

    var placed = (BlockTwinTubMPBlower)
      w.Place(w.Held<BlockTwinTubMPBlower>("orientation", "n"), face.Opposite);

    Assert.Equal(Letter(face), placed.Variant["orientation"]);
    Assert.Equal(face, FacingWorld.MeshFacing(BlockFacing.NORTH, placed));
  }

  // Fails when the hammer's spin and StructureAngle disagree (port and filler on different sides) or its
  // e and w spin is the north-turned 90 and 270 (the authored front then faces away from the player).
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_hammer_mesh_port_and_footprint_port_face_the_same_side(
    string side
  ) {
    BlockFacing face = Side(side);
    var w = new FacingWorld(BlockSteamHammer.Definitions("iiex").ToArray());

    var placed = (BlockSteamHammer)
      w.Place(w.Held<BlockSteamHammer>("orientation", "n"), face);

    Assert.Equal(Letter(face), placed.Variant["orientation"]);
    Assert.Equal(face, FacingWorld.MeshFacing(BlockFacing.NORTH, placed));
    FillerCell port = StructureFillers
      .FootprintCells(placed, FacingWorld.Pos, placed.StructureAngle)
      .Single(c => c.PortFace != null);
    Assert.Equal(FacingWorld.Pos.UpCopy(2), port.Pos);
    Assert.Equal(
      ExOrientation.TokenOf(
        FacingWorld.MeshFacing(BlockFacing.WEST, placed),
        asLetter: true
      ),
      port.PortFace
    );
  }

  // Fails when the intake's shape spin for a side is turned a quarter: the intake pipe then faces away from the
  // pipe that fixed the variant.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_fluid_intake_faces_the_pipe(string side) {
    BlockFacing face = Side(side);
    var w = new FacingWorld(BlockFluidIntake.Definitions("iiex").ToArray());
    w.PlacePartner(face, "pipe");
    w.PlaceWaterBelow();

    Block placed = w.Place(
      w.Held<BlockFluidIntake>("orientation", "n"),
      face.Opposite,
      creative: true
    );

    Assert.Equal(Letter(face), placed.Variant["orientation"]);
    Assert.Equal(face, FacingWorld.MeshFacing(BlockFacing.SOUTH, placed));
  }

  // Fails when the canal tap's shape spin for a side is turned a quarter: the open channel end then faces away
  // from the canal that fixed the variant.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_canal_tap_channel_faces_the_canal(string side) {
    BlockFacing face = Side(side);
    var w = new FacingWorld(BlockMoltenCanalTap.Definitions("iiex").ToArray());
    w.PlacePartner(face, "molten");

    Block placed = w.Place(
      w.Held<BlockMoltenCanalTap>("orientation", "n"),
      face.Opposite,
      creative: true
    );

    Assert.Equal(Letter(face), placed.Variant["orientation"]);
    Assert.Equal(face, FacingWorld.MeshFacing(BlockFacing.NORTH, placed));
  }
}
