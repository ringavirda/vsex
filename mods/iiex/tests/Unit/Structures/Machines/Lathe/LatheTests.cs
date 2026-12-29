using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The lathe's block on the redraw: its 21-cell footprint, drive node and controls, from
/// the layout plan.
/// </summary>
public class LatheTests {
  private static JArray FillerOffsetsJson() {
    ExBlockDef def = BlockLathe.Definitions("iiex").First();
    return (JArray)
      DefinitionLayouts.Resolved(def)["attributes"]!["fillerOffsets"]!;
  }

  private static JToken PrincipalJson() {
    ExBlockDef def = BlockLathe.Definitions("iiex").First();
    return DefinitionLayouts.Resolved(def)["attributes"]!["principalCell"]!;
  }

  private static HashSet<(int, int, int)> CellsWith(string control) =>
    FillerOffsetsJson()
      .Where(o =>
        o["controls"] is JArray cs && cs.Any(c => (string)c["id"]! == control)
      )
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .ToHashSet();

  [Fact]
  public void Footprint_is_the_period_plan() {
    var cells = FillerOffsetsJson()
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .ToHashSet();

    var expected = new HashSet<(int, int, int)>
    {
      (-4, 0, -1),
      (-3, 0, -1),
      (-2, 0, -1),
      (-1, 0, -1),
      (0, 0, -1),
      (1, 0, -1),
      (-4, 0, 0),
      (-3, 0, 0),
      (-2, 0, 0),
      (-1, 0, 0),
      (1, 0, 0),
      (-2, 1, -1),
      (-1, 1, -1),
      (0, 1, -1),
      (1, 1, -1),
      (-3, 1, 0),
      (-2, 1, 0),
      (-1, 1, 0),
      (0, 1, 0),
      (1, 1, 0),
    };

    Assert.Equal(20, FillerOffsetsJson().Count);
    Assert.Equal(expected, cells);
  }

  // Fails when the node's face is not east, flushPort is false, or the node carries a passThrough.
  [Fact]
  public void Drive_is_one_main_size_node_east() {
    JToken driveCell = FillerOffsetsJson()
      .Single(o => (int)o["x"]! == 1 && (int)o["y"]! == 0 && (int)o["z"]! == 0);

    JToken node = Assert.Single(
      driveCell["behaviors"]!,
      b => (string)b["code"]! == "iiex.BEBehaviorFlushPortMember"
    );
    Assert.Equal("east", (string)node["face"]!);
    Assert.Equal("mpshaft", (string)node["properties"]!["networkType"]!);
    Assert.True((bool)node["properties"]!["flushPort"]!);
    Assert.Null(node["properties"]!["passThrough"]);
  }

  // Fails when the drive cell hosts the turning behaviour: the network names the run on the principal, so the filler's
  // never gets one.
  [Fact]
  public void Drive_cell_carries_no_turning_behaviour() {
    JToken driveCell = FillerOffsetsJson()
      .Single(o => (int)o["x"]! == 1 && (int)o["y"]! == 0 && (int)o["z"]! == 0);

    Assert.DoesNotContain(
      driveCell["behaviors"]!,
      b => (string)b["code"]! == "exlib.BEBehaviorTurningParts"
    );
  }

  [Fact]
  public void No_vanilla_mp_port_remains() {
    string json = DefinitionLayouts
      .Resolved(BlockLathe.Definitions("iiex").First())
      .ToString();

    Assert.DoesNotContain("BEBehaviorMPFillerPort", json);
  }

  private static JToken ControlJson(string id) =>
    PrincipalControls().Single(c => (string)c["id"]! == id);

  private static JArray PrincipalControls() =>
    (JArray)
      DefinitionLayouts.Resolved(BlockLathe.Definitions("iiex").First())[
        "attributes"
      ]!["controls"]!;

  [Fact]
  public void Tailstock_control_is_a_moving_part_with_no_cell_boxes() =>
    MovingPartWithNoCellBoxes(
      "tailstock",
      "SpindleGroup/StaticSpindle",
      [-17, 7, 4, -2, 23, 12]
    );

  [Fact]
  public void Turret_control_is_a_moving_part_with_no_cell_boxes() =>
    MovingPartWithNoCellBoxes(
      "turret",
      "TurretGroup/Turret/SaddleGuideW/TurretTop",
      [10, 0.5, -13.25, 16.75, 15.5, 1.5]
    );

  private static void MovingPartWithNoCellBoxes(
    string id,
    string element,
    double[] rest
  ) {
    JToken part = MovingJson(id);

    Assert.Empty(CellsWith(id));
    Assert.Equal(element, (string)part["element"]!);
    Assert.True((bool)part["sweeps"]!);
    Assert.Equal(rest, part["boxes"]!["selection"]![0]!.Select(v => (double)v));
  }

  private static JToken MovingJson(string id) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "layouts",
          "forming",
          "lathe.json"
        )
      )
    )["moving"]![id]!;

  [Fact]
  public void Controls_on_their_cells() {
    Assert.Empty(CellsWith("cutter"));
    Assert.Equal("cutter", (string)MovingJson("cutter")["control"]!);
    Assert.Equal(
      new HashSet<(int, int, int)> { (0, 1, 0) },
      CellsWith("chuck")
    );
    Assert.Equal(
      new HashSet<(int, int, int)>
      {
        (-4, 0, 0),
        (-3, 0, 0),
        (-2, 0, 0),
        (-1, 0, 0),
      },
      CellsWith("bed")
    );
    Assert.Contains(
      PrincipalJson()["controls"]!,
      c => (string)c["id"]! == "bed"
    );
  }

  [Fact]
  public void Runtime_shape_has_the_feed_clips_and_no_items() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "forming",
      "lathe.json"
    );
    JObject shape = JObject.Parse(File.ReadAllText(path));
    var clips = ((JArray)shape["animations"]!).ToDictionary(
      a => (string)a["name"]!,
      a => (string?)a["onAnimationEnd"]
    );

    Assert.Equal(
      new[]
      {
        "idle",
        "cycle",
        "feed-l1",
        "feed-l1-flat-top",
        "feed-l1-flat-bottom",
        "feed-l1-grooved-top",
        "feed-l1-grooved-bottom",
        "feed-l1-flatwide",
        "feed-l4",
        "feed-l17",
        "feed-l6",
        "feed-l14",
        "feed-l16",
        "feed-l21",
        "feed-l7",
      }.OrderBy(n => n),
      clips.Keys.OrderBy(n => n)
    );
    Assert.All(
      clips.Where(c => c.Key.StartsWith("feed-")),
      c => Assert.Equal("Hold", c.Value)
    );
    Assert.DoesNotContain("rollerslathe", shape.ToString());
    Assert.DoesNotContain("\"Items\"", shape.ToString());
  }
}
