using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Engine.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The horizontal engine's footprint: placement only, no process yet.
/// </summary>
public class EngineHorizontalTests {
  private static JArray FillerOffsetsJson() {
    ExBlockDef def = BlockEngineHorizontal.Definitions("iiex").Single();
    return (JArray)def.ToJson()["attributes"]!["fillerOffsets"]!;
  }

  [Fact]
  public void The_footprint_reserves_seven_fillers() {
    Assert.Equal(7, FillerOffsetsJson().Count);
  }

  [Fact]
  public void The_footprint_is_the_1x2x4_column_less_the_principal() {
    var cells = FillerOffsetsJson()
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .ToHashSet();

    var expected = new HashSet<(int, int, int)>
    {
      (0, 0, 1),
      (0, 0, 2),
      (0, 0, 3),
      (0, 1, 0),
      (0, 1, 1),
      (0, 1, 2),
      (0, 1, 3),
    };

    Assert.Equal(expected, cells);
  }

  [Fact]
  public void The_crank_cell_carries_an_east_and_west_mp_port() {
    JToken crankCell = FillerOffsetsJson()
      .Single(o => (int)o["x"]! == 0 && (int)o["y"]! == 0 && (int)o["z"]! == 3);

    var faces = crankCell["behaviors"]!
      .Select(b => (string)b["face"]!)
      .ToHashSet();
    Assert.Equal(new HashSet<string> { "east", "west" }, faces);
  }

  /// <summary>The exhaust vent is the filler's own passive port, not the principal's connector.</summary>
  [Fact]
  public void The_upper_back_cell_carries_the_exhaust_vent_up() {
    JToken exhaustCell = FillerOffsetsJson()
      .Single(o => (int)o["x"]! == 0 && (int)o["y"]! == 1 && (int)o["z"]! == 0);

    Assert.Equal("u", (string)exhaustCell["portFace"]!);
    Assert.Equal("pipe", (string)exhaustCell["portNetwork"]!);
  }

  [Fact]
  public void The_principal_answers_the_steam_connector_on_its_own_face_and_it_rotates_with_placement() {
    var north = TestBlocks.Configure(
      new BlockEngineHorizontal {
        Attributes = ShippedAttributes.EngineHorizontal,
      },
      "iiex:enginehorizontal-n",
      1,
      ("side", "n")
    );
    Assert.True(north.HasConnectorAt(BlockFacing.SOUTH));
    Assert.False(north.HasConnectorAt(BlockFacing.NORTH));

    var east = TestBlocks.Configure(
      new BlockEngineHorizontal {
        Attributes = ShippedAttributes.EngineHorizontal,
      },
      "iiex:enginehorizontal-e",
      2,
      ("side", "e")
    );
    Assert.True(east.HasConnectorAt(BlockFacing.WEST));
    Assert.False(east.HasConnectorAt(BlockFacing.NORTH));
  }
}
