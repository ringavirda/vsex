using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The bending machine's footprint: placement only, no process yet.
/// </summary>
public class BendingMachineTests {
  private static JArray FillerOffsetsJson() {
    ExBlockDef def = BlockBendingMachine.Definitions("iiex").Single();
    return (JArray)def.ToJson()["attributes"]!["fillerOffsets"]!;
  }

  [Fact]
  public void The_footprint_reserves_sixteen_fillers() {
    Assert.Equal(16, FillerOffsetsJson().Count);
  }

  [Fact]
  public void The_footprint_is_the_roll_stand_and_its_supports() {
    var cells = FillerOffsetsJson()
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .ToHashSet();

    var expected = new HashSet<(int, int, int)>
    {
      (-1, 0, -1),
      (-1, 0, 0),
      (-1, 0, 1),
      (-1, 1, -1),
      (0, 0, -1),
      (0, 0, 1),
      (0, 1, -1),
      (0, 1, 0),
      (0, 1, 1),
      (0, 2, -1),
      (0, 2, 0),
      (0, 2, 1),
      (1, 0, -1),
      (1, 0, 0),
      (1, 0, 1),
      (1, 1, -1),
    };

    Assert.Equal(expected, cells);
  }

  /// <summary>The single drive cell couples north and south, passing the shaft through to whichever
  /// side feeds the machine.</summary>
  [Fact]
  public void The_drive_cell_carries_a_north_and_south_mp_port() {
    JToken driveCell = FillerOffsetsJson()
      .Single(o =>
        (int)o["x"]! == 0 && (int)o["y"]! == 0 && (int)o["z"]! == -1
      );

    var faces = driveCell["behaviors"]!
      .Select(b => (string)b["face"]!)
      .ToHashSet();
    Assert.Equal(new HashSet<string> { "north", "south" }, faces);
    Assert.All(
      driveCell["behaviors"]!,
      b => Assert.Equal("exlib.BEBehaviorMPFillerPort", (string)b["code"]!)
    );
  }
}
