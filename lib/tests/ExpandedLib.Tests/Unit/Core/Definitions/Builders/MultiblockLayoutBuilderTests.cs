using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>
/// Pins the ASCII layout DSL's origin check: <c>Core(symbol)</c> marks the anchor glyph, and
/// <see cref="MultiblockLayoutBuilder.Build"/> requires <c>Origin</c> to land it at <c>(0,0,0)</c>.
/// </summary>
public class MultiblockLayoutBuilderTests {
  private static void Build(Action<MultiblockLayoutBuilder> configure) =>
    ExBlockDef.Create("d", "c").MultiblockLayout(configure);

  [Fact]
  public void Build_rejects_an_origin_that_does_not_match_the_anchor() {
    // 'C' sits at column 1, row 0; the matching Origin is (-1, 0), not (0, 0).
    var ex = Assert.Throws<InvalidOperationException>(() =>
      Build(s =>
        s.Origin(0, 0)
          .Core('C')
          .Legend('#', "game:refractorybricks-good-tier*")
          .Legend('C', "mod:core")
          .Layer(0, "# C")
      )
    );
    Assert.Contains("'C'", ex.Message);
    Assert.Contains("Origin(0,0)", ex.Message);
    Assert.Contains("(1,0,0)", ex.Message);
  }

  [Fact]
  public void Build_accepts_the_matching_origin() {
    var json = ExBlockDef
      .Create("d", "c")
      .MultiblockLayout(s =>
        s.Origin(-1, 0)
          .Core('C')
          .Legend('#', "game:refractorybricks-good-tier*")
          .Legend('C', "mod:core")
          .Layer(0, "# C")
      )
      .ToJson();

    Assert.NotNull(json["attributes"]!["multiblockStructure"]);
  }

  [Fact]
  public void Build_rejects_a_core_symbol_with_no_legend_entry() {
    var ex = Assert.Throws<InvalidOperationException>(() =>
      Build(s =>
        s.Origin(0, 0)
          .Core('C')
          .Legend('#', "game:refractorybricks-good-tier*")
          .Layer(0, "#")
      )
    );
    Assert.Contains("'C'", ex.Message);
    Assert.Contains("Legend", ex.Message);
  }

  [Fact]
  public void Build_rejects_a_core_symbol_never_drawn() {
    var ex = Assert.Throws<InvalidOperationException>(() =>
      Build(s =>
        s.Origin(0, 0)
          .Core('C')
          .Legend('#', "game:refractorybricks-good-tier*")
          .Legend('C', "mod:core")
          .Layer(0, "#")
      )
    );
    Assert.Contains("'C'", ex.Message);
    Assert.Contains("never draws", ex.Message);
  }

  [Fact]
  public void A_layout_that_never_calls_Core_is_not_checked() {
    // An unmarked layout builds whatever its Origin says, right or wrong.
    var json = ExBlockDef
      .Create("d", "c")
      .MultiblockLayout(s =>
        s.Origin(0, 0)
          .Legend('#', "game:refractorybricks-good-tier*")
          .Legend('C', "mod:core")
          .Layer(0, "# C")
      )
      .ToJson();

    Assert.NotNull(json["attributes"]!["multiblockStructure"]);
  }

  [Fact]
  public void Slice_draws_a_fixed_x_elevation() {
    // A front elevation at x=0: 'C' at column 0 (z=0), '#' at column 1 (z=1); both at y=0 (originB).
    JObject structure = (JObject)
      ExBlockDef
        .Create("d", "c")
        .MultiblockLayout(s =>
          s.Origin(0, 0)
            .Core('C')
            .Legend('#', "game:refractorybricks-good-tier*")
            .Legend('C', "mod:core")
            .Slice(0, "C #")
        )
        .ToJson()["attributes"]!["multiblockStructure"]!;

    Assert.Equal(2, ((JArray)structure["offsets"]!).Count);
  }

  [Fact]
  public void Face_draws_a_fixed_z_elevation() {
    // A front elevation at z=0: 'C' at column 0 (x=0), '#' at column 1 (x=1); both at y=0 (originB).
    JObject structure = (JObject)
      ExBlockDef
        .Create("d", "c")
        .MultiblockLayout(s =>
          s.Origin(0, 0)
            .Core('C')
            .Legend('#', "game:refractorybricks-good-tier*")
            .Legend('C', "mod:core")
            .Face(0, "C #")
        )
        .ToJson()["attributes"]!["multiblockStructure"]!;

    Assert.Equal(2, ((JArray)structure["offsets"]!).Count);
  }

  private static JObject Handed(string grid, int left, string east, int flips) {
    JObject attributes = (JObject)
      ExBlockDef
        .Create("d", "c")
        .MultiblockLayout(s => {
          string west = east == "e" ? "w" : "e";
          s.Origin(left, 0)
            .Core('C')
            .Legend('C', "mod:core")
            .Legend('a', $"mod:arm-{east}")
            .Legend('b', $"mod:beam-{(east == "e" ? "west" : "east")}")
            .LegendAnyFacing('f', "mod:flue-e")
            .Connector('a', BlockFacing.FromFirstLetter(east))
            .Connector('b', BlockFacing.FromFirstLetter(west), BlockFacing.UP)
            .Role('a', CellRole.Of("arm"))
            .FreeTurn('b', 'a')
            .Layer(0, grid);
          for (int i = 0; i < flips; i++)
            s.MirrorX();
        })
        .ToJson()["attributes"]!;
    foreach (JProperty table in attributes.Properties())
      Sort(table.Value);
    return attributes;
  }

  // Cell lists come out in drawing order, which a reflected grid reverses along a row.
  private static void Sort(JToken token) {
    foreach (JToken child in token.Children().ToList())
      Sort(child);
    if (token is JArray array && array.First is JObject) {
      List<JToken> sorted = array
        .OrderBy(t => t.ToString(), StringComparer.Ordinal)
        .ToList();
      array.RemoveAll();
      foreach (JToken t in sorted)
        array.Add(t);
    }
  }

  // Fails when MirrorX leaves x, a connector face, a free turn's axis or a pinned segment as drawn.
  [Fact]
  public void A_grid_reflected_twice_is_the_grid() {
    JObject drawn = Handed("f C a . b", -1, "e", flips: 0);
    JObject twice = Handed("b . a C f", -3, "w", flips: 1);

    Assert.Equal(drawn.ToString(), twice.ToString());
  }

  // Fails when a second MirrorX reflects again or does nothing to the first.
  [Fact]
  public void A_second_MirrorX_restores_the_drawn_structure() {
    JObject drawn = Handed("f C a . b", -1, "e", flips: 0);

    Assert.Equal(
      drawn.ToString(),
      Handed("f C a . b", -1, "e", flips: 2).ToString()
    );
    Assert.NotEqual(
      drawn.ToString(),
      Handed("f C a . b", -1, "e", flips: 1).ToString()
    );
  }
}
