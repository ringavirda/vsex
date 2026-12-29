using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The steam hammer's footprint: placement only, no process yet.
/// </summary>
public class SteamHammerTests {
  private static JArray FillerOffsetsJson() {
    ExBlockDef def = BlockSteamHammer.Definitions("iiex").Single();
    return (JArray)def.ToJson()["attributes"]!["fillerOffsets"]!;
  }

  [Fact]
  public void The_footprint_reserves_seven_fillers() {
    Assert.Equal(7, FillerOffsetsJson().Count);
  }

  [Fact]
  public void The_footprint_is_the_column_lever_and_anvil_cells() {
    var cells = FillerOffsetsJson()
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .ToHashSet();

    var expected = new HashSet<(int, int, int)>
    {
      (-1, 0, 0),
      (-1, 1, 0),
      (0, 1, 0),
      (0, 2, 0),
      (0, 3, 0),
      (1, 0, 0),
      (1, 1, 0),
    };

    Assert.Equal(expected, cells);
  }

  /// <summary>The steam inlet is a passive west-facing pipe port on the cell behind the ram.</summary>
  [Fact]
  public void The_steam_inlet_cell_carries_a_west_facing_pipe_port() {
    JToken portCell = FillerOffsetsJson()
      .Single(o => (int)o["x"]! == 0 && (int)o["y"]! == 2 && (int)o["z"]! == 0);

    Assert.Equal("w", (string)portCell["portFace"]!);
    Assert.Equal("pipe", (string)portCell["portNetwork"]!);
  }
}
