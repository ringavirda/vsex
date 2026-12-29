using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The horizontal boring machine's footprint: placement only, no process yet.
/// </summary>
public class HorizontalBoringMachineTests {
  private static JArray FillerOffsetsJson() {
    ExBlockDef def = BlockHorizontalBoringMachine.Definitions("iiex").Single();
    return (JArray)def.ToJson()["attributes"]!["fillerOffsets"]!;
  }

  [Fact]
  public void The_footprint_reserves_six_fillers() {
    Assert.Equal(6, FillerOffsetsJson().Count);
  }

  [Fact]
  public void The_footprint_is_the_window_bed_and_drive_cells() {
    var cells = FillerOffsetsJson()
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .ToHashSet();

    var expected = new HashSet<(int, int, int)>
    {
      (-1, 0, 0),
      (-1, 1, 0),
      (0, 0, 1),
      (0, 1, 0),
      (1, 0, 0),
      (1, 1, 0),
    };

    Assert.Equal(expected, cells);
  }

  [Fact]
  public void The_drive_cell_carries_an_east_and_west_mp_port() {
    JToken driveCell = FillerOffsetsJson()
      .Single(o =>
        (int)o["x"]! == -1 && (int)o["y"]! == 0 && (int)o["z"]! == 0
      );

    var faces = driveCell["behaviors"]!
      .Select(b => (string)b["face"]!)
      .ToHashSet();
    Assert.Equal(new HashSet<string> { "east", "west" }, faces);
  }
}
