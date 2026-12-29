using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.BlockStructures.Engine.Blocks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The jet condenser's footprint: placement only, no process yet. New block, not an edit of the
/// single-cell <see cref="IronIndustryExpanded.BlockNetworkPipe.Blocks.BlockSteamCondenser"/> - both
/// ship.
/// </summary>
public class EngineJetCondenserTests {
  private static JArray FillerOffsetsJson() {
    ExBlockDef def = BlockEngineJetCondenser.Definitions("iiex").Single();
    return (JArray)def.ToJson()["attributes"]!["fillerOffsets"]!;
  }

  [Fact]
  public void The_footprint_reserves_twenty_six_fillers() {
    Assert.Equal(26, FillerOffsetsJson().Count);
  }

  [Fact]
  public void The_footprint_is_the_3x3x3_cube_less_the_corner_principal() {
    var cells = FillerOffsetsJson()
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .ToHashSet();

    Assert.Equal(26, cells.Count);
    Assert.DoesNotContain((0, 0, 0), cells);
    for (int x = 0; x <= 2; x++)
      for (int y = 0; y <= 2; y++)
        for (int z = 0; z <= 2; z++)
          if ((x, y, z) != (0, 0, 0))
            Assert.Contains((x, y, z), cells);
  }

  [Fact]
  public void The_three_ports_sit_where_the_note_places_them() {
    JArray fillers = FillerOffsetsJson();

    JToken steam = fillers.Single(o =>
      (int)o["x"]! == 0 && (int)o["y"]! == 2 && (int)o["z"]! == 1
    );
    Assert.Equal("w", (string)steam["portFace"]!);
    Assert.Equal("pipe", (string)steam["portNetwork"]!);

    JToken injection = fillers.Single(o =>
      (int)o["x"]! == 1 && (int)o["y"]! == 1 && (int)o["z"]! == 0
    );
    Assert.Equal("n", (string)injection["portFace"]!);
    Assert.Equal("pipe", (string)injection["portNetwork"]!);

    JToken delivery = fillers.Single(o =>
      (int)o["x"]! == 2 && (int)o["y"]! == 0 && (int)o["z"]! == 2
    );
    Assert.Equal("e", (string)delivery["portFace"]!);
    Assert.Equal("pipe", (string)delivery["portNetwork"]!);
  }
}
