using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Shapes.Ops.Boxes;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests.Boxes;

public class BoxDocTests {
  private static BoxDoc Of(string principal, string? fillers = null) =>
    BoxDoc.FromGolden(
      JObject.Parse(
        $$$"""{"attributes": {"principalCell": {{{principal}}}, "fillerOffsets": [{{{fillers}}}], "controls": []}}"""
      ),
      new Sheet("t", "g", 0, [], []),
      new Dictionary<string, string>()
    );

  private const string Cube =
    """{"x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 1, "z2": 1}""";
  private const string CubeNoisy =
    """{"x1": 0, "y1": 0, "z1": 0, "x2": 1.00005, "y2": 1, "z2": 1}""";

  // Fails when the Near tolerance in the golden read is 0: the noisy selection box is no body match, so the cell
  // reads as one collision and one selection box.
  [Fact]
  public void A_collision_box_equal_within_tolerance_to_a_selection_box_is_one_body_box() {
    BoxDoc doc = Of(
      $$"""{"collisionBoxes": [{{Cube}}], "selectionBoxes": [{{CubeNoisy}}]}"""
    );
    DocBox box = Assert.Single(doc.Cells[0].Boxes);
    Assert.Equal(BoxKind.Body, box.Kind);
    Assert.Equal([0, 0, 0, 16, 16, 16], box.Box);
  }

  [Fact]
  public void A_selection_box_a_control_row_names_is_a_control_box_with_its_id() {
    BoxDoc doc = Of(
      $$$"""{"collisionBoxes": [{{{Cube}}}], "selectionBoxes": [{"x1": 0, "y1": 0, "z1": 0, "x2": 2, "y2": 1, "z2": 1}], "controls": [{"id": "top", "box": {"x1": 0, "y1": 0, "z1": 0, "x2": 2, "y2": 1, "z2": 1}}]}"""
    );
    Assert.Equal(
      [(BoxKind.Collision, (string?)null), (BoxKind.Control, "top")],
      doc.Cells[0].Boxes.Select(b => (b.Kind, b.Control))
    );
  }

  [Fact]
  public void A_row_with_no_selection_key_derives_its_selection_and_has_a_full_cube_collision_by_default() {
    BoxDoc doc = Of("""{"controls": []}""");
    Cell cell = doc.Cells[0];
    Assert.True(cell.SelectionNull);
    Assert.Equal([0, 0, 0, 16, 16, 16], Assert.Single(cell.Boxes).Box);
  }

  private static BoxDoc Bare(string golden, string? type = null) =>
    BoxDoc.FromGolden(
      JObject.Parse(golden),
      new Sheet("t", "g", 0, [], [], null, type),
      new Dictionary<string, string>()
    );

  // Fails when the missing principalCell throws again: the watt-shaped golden does not open.
  [Fact]
  public void A_golden_with_no_principal_cell_opens_with_a_full_cube_principal() {
    BoxDoc doc = Bare(
      """{"attributes": {"fillerOffsets": [{"x": 1, "y": 0, "z": 0}], "controls": []}}"""
    );
    Assert.Equal(2, doc.Cells.Count);
    Assert.Equal([0, 0, 0, 16, 16, 16], Assert.Single(doc.Cells[0].Boxes).Box);
  }

  // Fails when the principal is always the full cube: the root collisionbox is ignored.
  [Fact]
  public void A_golden_with_no_principal_cell_opens_on_its_root_collision_box() {
    BoxDoc doc = Bare(
      """{"collisionbox": {"x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 0.5, "z2": 0.25}, "attributes": {"controls": []}}"""
    );
    Assert.Equal([0, 0, 0, 16, 8, 4], Assert.Single(doc.Cells[0].Boxes).Box);
  }

  // Fails when the type is ignored: the cells of the attributesByType entry are not read and only the principal opens.
  [Fact]
  public void A_sheet_type_lays_its_attributes_by_type_entry_over_the_attributes() {
    const string golden = """
      {"attributes": {"controls": []},
       "attributesByType": {
        "*-floor-*": {"fillerOffsets": [{"x": -1, "y": 0, "z": 0}]},
        "*-pit-*": {"fillerOffsets": [{"x": -1, "y": -2, "z": 0}, {"x": -1, "y": -2, "z": 1}]}}}
      """;
    Assert.Equal(
      [(0, 0, 0), (-1, -2, 0), (-1, -2, 1)],
      Bare(golden, "*-pit-*").Cells.Select(c => (c.X, c.Y, c.Z))
    );
    Assert.Single(Bare(golden).Cells);
  }

  [Fact]
  public void A_document_read_off_a_golden_is_read_only() {
    BoxDoc doc = BoxDoc.FromGolden(
      JObject.Parse(
        """{"attributes": {"principalCell": {}, "controls": []}}"""
      ),
      new Sheet("t", "g", 0, [], [], null, null, "the code decides"),
      new Dictionary<string, string>()
    );
    Assert.True(doc.ReadOnly);
  }

  [Fact]
  public void A_control_a_moving_part_carries_is_tracked() {
    BoxDoc doc = Bare(
      """{"attributes": {"controls": [{"id": "arm"}, {"id": "top"}], "moving": {"a": {"control": "arm"}}}}"""
    );
    Assert.Equal(
      [("arm", true), ("top", false)],
      doc.Controls.Select(c => (c.Id, c.Tracked))
    );
  }

  [Fact]
  public void The_cupola_top_reads_its_door_leaves_and_the_hearth_its_cells() {
    BoxDoc top = BoxFixture.Doc("cupolatop");
    Assert.Equal(33, top.Cells.Count);
    Assert.Equal(
      ["shut", "open", "opening"],
      top.Cells[0].Boxes.Where(b => b.Kind == BoxKind.Door).Select(b => b.Leaf!)
    );
    Assert.False(top.Cells[0].OpenCollides["tunneldoor"]);
    Assert.True(top.KeepEmpty);
    Assert.Equal(25, BoxFixture.Doc("cupolahearth").Cells.Count);
  }

  [Fact]
  public void Off_grid_shipped_values_keep_four_decimals() {
    BoxDoc top = BoxFixture.Doc("cupolatop");
    DocBox shut = top.Cells[0].Boxes.Single(b => b.Leaf == "shut");
    Assert.Equal(17.4, shut.Box[3]);
  }
}
