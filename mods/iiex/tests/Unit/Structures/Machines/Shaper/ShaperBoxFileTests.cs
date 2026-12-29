using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>defs/forming/shaper.json stands on the layout file iiex:forming/shaper: the file holds no box, and the
/// row it keeps for the shaft port meets the layout's boxes of that cell.</summary>
public class ShaperBoxFileTests {
  private static JObject Attributes(JObject json) =>
    (JObject)json["attributes"]!;

  // Fails when the file names no layout, or holds a principal cell or control table of its own again (mutant: the
  // layout key removed from defs/forming/shaper.json, a principalCell put back).
  [Fact]
  public void The_file_names_its_layout_and_holds_no_box() {
    JObject file = Attributes(IiexFileDefs.Block("forming/shaper").ToJson());

    Assert.Equal("iiex:forming/shaper", (string?)file["layout"]);
    Assert.Null(file["principalCell"]);
    Assert.Null(file["controls"]);
  }

  // Fails when the port row keeps a box or loses its host (mutant: its behaviors dropped from the file, a box put back).
  [Fact]
  public void The_port_cell_keeps_its_host_and_takes_its_boxes_from_the_layout() {
    JObject file = Attributes(IiexFileDefs.Block("forming/shaper").ToJson());
    JObject row = (JObject)Assert.Single(file["fillerOffsets"]!);
    JObject resolved = Attributes(
      DefinitionLayouts.Resolved(IiexFileDefs.Block("forming/shaper"))
    );
    JObject cell = resolved["fillerOffsets"]!
      .Cast<JObject>()
      .Single(c =>
        (int)c["x"]! == 0 && (int)c["y"]! == 0 && (int)c["z"]! == -1
      );

    Assert.Equal(
      ["x", "y", "z", "behaviors", "allowAttach"],
      row.Properties().Select(p => p.Name)
    );
    Assert.True(JToken.DeepEquals(row["behaviors"], cell["behaviors"]));
    Assert.True((bool)cell["allowAttach"]!);
    Assert.NotEmpty(cell["collisionBoxes"]!);
  }
}
