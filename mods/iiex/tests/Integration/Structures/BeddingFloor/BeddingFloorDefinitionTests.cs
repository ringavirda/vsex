using System;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using IronIndustryExpanded.BlockStructures.OreProcessing.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bedding floor's two defs: footprint, boxes at every facing, and the stage payments the
/// drawings imply.</summary>
public class BeddingFloorDefinitionTests {
  private static readonly JObject Brick = Def(0);
  private static readonly JObject Timber = Def(1);

  private static JObject Def(int index) =>
    BlockBeddingFloor.Definitions("iiex").ElementAt(index).ToJson();

  private static JArray Fillers(JObject def) =>
    (JArray)def["attributes"]!["fillerOffsets"]!;

  #region Footprint

  // Fails when the footprint drops or adds a cell, puts one off the floor layer, or hosts a behaviour.
  [Fact]
  public void The_footprint_is_eleven_fillers_around_the_principal() {
    var offsets = Fillers(Brick)
      .Select(c => ((int)c["x"]!, (int)c["y"]!, (int)c["z"]!))
      .ToHashSet();

    Assert.Equal(11, Fillers(Brick).Count);
    Assert.Equal(
      BeddingFloorRig
        .Cells()
        .Where(c => c != (0, 0))
        .Select(c => (c.Cx, 0, c.Cz))
        .ToHashSet(),
      offsets
    );
    Assert.All(Fillers(Brick), c => Assert.Null(c["behaviors"]));
  }

  // Fails when the brick and timber defs differ in footprint or boxes, so one material is shaped otherwise.
  [Fact]
  public void Brick_and_timber_share_footprint_and_boxes() {
    Assert.True(
      JToken.DeepEquals(
        Brick["attributes"]!["fillerOffsets"],
        Timber["attributes"]!["fillerOffsets"]
      )
    );
    Assert.True(
      JToken.DeepEquals(
        Brick["attributes"]!["principalCell"],
        Timber["attributes"]!["principalCell"]
      )
    );
  }

  // Fails when the two defs take different codes, or the timber def's group or shape is the brick's.
  [Fact]
  public void The_two_defs_share_a_code_and_split_on_group_and_shape() {
    var defs = BlockBeddingFloor.Definitions("iiex").ToList();

    Assert.All(defs, d => Assert.Equal("ore-beddingfloor", d.Code));
    Assert.Contains(defs[0].VariantGroups, g => g.Name == "brick");
    Assert.DoesNotContain(defs[0].VariantGroups, g => g.Name == "wood");
    Assert.Contains(defs[1].VariantGroups, g => g.Name == "wood");
    Assert.DoesNotContain(defs[1].VariantGroups, g => g.Name == "brick");
    Assert.Equal("iiex:ore/beddingfloor", (string)Brick["shape"]!["base"]!);
    Assert.Equal(
      "iiex:ore/beddingfloortimber",
      (string)Timber["shape"]!["base"]!
    );
  }

  #endregion

  #region Boxes

  private static CellBoxes Row(int cx, int cz) =>
    CellBoxes.Read(
      new JsonObject(
        (cx, cz) == (0, 0)
          ? Brick["attributes"]!["principalCell"]!
          : Fillers(Brick).Single(c => (int)c["x"]! == cx && (int)c["z"]! == cz)
      )
    )!;

  // Fails when a cell's bed control is not the bed selection box, so a click names a different part.
  [Fact]
  public void Every_cells_bed_control_is_its_bed_selection_box() {
    foreach ((int cx, int cz) in BeddingFloorRig.Cells()) {
      CellBoxes row = Row(cx, cz);

      ControlBox bed = Assert.Single(row.Controls!);
      Assert.Equal(BlockBeddingFloor.BedControl, bed.Id);
      Assert.Contains(row.Selection!, b => ReferenceEquals(b, bed.Box));
      Cuboidf expected = BeddingGeometry.BedSelectionBox(cx, cz)!;
      Assert.Equal(expected.X1, bed.Box.X1, 4);
      Assert.Equal(expected.Z2, bed.Box.Z2, 4);
      Assert.Equal(
        1 + BeddingGeometry.WallBoxes(cx, cz).Count + 1,
        row.Selection!.Length
      );
    }
  }

  // Fails when a facing turns the bed box a second time or not at all, so the same click lands on another
  // part at half the facings.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_bed_box_stands_where_the_facing_turns_it(string side) {
    var rig = new BeddingFloorRig(side);
    foreach ((int cx, int cz) in BeddingFloorRig.Cells()) {
      BlockPos pos = rig.Cell(cx, cz);
      Block under = rig.World.GetBlock(pos);

      Cuboidf[] boxes = under.GetSelectionBoxes(
        rig.World.World.BlockAccessor,
        pos
      );

      Cuboidf bed = Assert.Single(
        boxes.OfType<CuboidfWithId>().Where(b => b.Id == "bed")
      );
      Cuboidf expected = ExOrientation.RotateBoxes(
        [BeddingGeometry.BedSelectionBox(cx, cz)!],
        rig.Block.StructureAngle
      )[0];
      Assert.Equal(expected.X1, bed.X1, 4);
      Assert.Equal(expected.Z1, bed.Z1, 4);
      Assert.Equal(expected.X2, bed.X2, 4);
      Assert.Equal(expected.Z2, bed.Z2, 4);
    }
  }

  // Fails when the principal has top-level boxes beside its principalCell.
  [Fact]
  public void The_boxes_come_from_the_cells_alone() {
    Assert.Null(Brick["collisionboxes"]);
    Assert.Null(Brick["selectionboxes"]);
    Assert.Equal(1, ((JArray)Brick["attributes"]!["controls"]!).Count);
  }

  #endregion

  #region Stage payments

  private static double Volume(JToken element) =>
    element["children"] is JArray { Count: > 0 } children
      ? children.Sum(Volume)
      : Enumerable
        .Range(0, 3)
        .Aggregate(
          1d,
          (v, i) =>
            v * ((double)element["to"]![i]! - (double)element["from"]![i]!)
        );

  private static double Drawn(string shape, string group) =>
    Volume(
      JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            "ore",
            shape + ".json"
          )
        )
      )["elements"]!.Single(e => (string)e["name"]! == group)
    );

  private static double Drawn(string shape, params string[] groups) =>
    groups.Sum(g => Drawn(shape, g));

  private static JArray Stages(JObject def) =>
    (JArray)
      def["entityBehaviors"]!.Single(b =>
        (string?)b["name"] == "ExRightClickConstructable"
      )["properties"]!["stages"]!;

  private static string[] Added(JToken stage) =>
    [.. ((JArray)stage["addElements"]!).Select(e => (string)e!)];

  // Fails when the floor's first stage reveals the back wall or a side wall, or the second stage drops
  // the back wall or reveals the floor again.
  [Fact]
  public void Each_stage_reveals_only_its_own_part() {
    foreach (JObject def in new[] { Brick, Timber }) {
      JArray stages = Stages(def);

      Assert.Equal(2, stages.Count);
      Assert.Equal(["Floor"], Added(stages[0]));
      Assert.Equal(["BackWall", "SideWalls"], Added(stages[1]));
    }
  }

  // Fails when the brick stage pays another count than the back and side walls' drawn volume at 2048 vx3
  // a brick (to within a brick), or the bench and the stage together stop paying the floor's old 7 bricks.
  [Fact]
  public void The_brick_walls_pay_their_drawn_volume_and_the_totals_hold() {
    double drawn = Drawn("beddingfloor", "BackWall", "SideWalls") / 2048;

    JArray stacks = (JArray)Brick.SelectTokens("$..requireStacks").Single();
    double bricks = (double)
      stacks.Single(s => ((string)s["code"]!).StartsWith("game:burnedbrick"))[
        "quantity"
      ]!;

    Assert.Equal(4, bricks);
    Assert.InRange(drawn, bricks - 1, bricks + 1);
    Assert.Equal(7, Math.Round(Drawn("beddingfloor", "Floor") / 2048) + bricks);
    Assert.Equal(
      1,
      (int)stacks.Single(s => (string)s["code"]! == "game:mortar")["quantity"]!
    );
    Assert.Equal(StageTools.Trowel, (string)Stages(Brick)[1]["tool"]!);
  }

  // Fails when the timber stage's planks leave the walls' drawn volume (a plank a 1024 vx3), it pays a nail the
  // drawing does not show, or the bench and stage stop paying 10 planks.
  [Fact]
  public void The_timber_walls_pay_their_drawn_volume_and_the_totals_hold() {
    double drawn = Drawn("beddingfloortimber", "BackWall", "SideWalls");
    double planks = Math.Round(drawn / 1024);

    JArray stacks = (JArray)Timber.SelectTokens("$..requireStacks").Single();

    Assert.Equal(
      planks,
      (double)
        stacks.Single(s => ((string)s["code"]!).StartsWith("game:plank"))[
          "quantity"
        ]!
    );
    Assert.DoesNotContain(
      stacks,
      s => ((string)s["code"]!).Contains("nailsandstrips")
    );
    Assert.Equal(
      10,
      Math.Round(Drawn("beddingfloortimber", "Floor") / 1024) + planks
    );
  }

  #endregion
}
