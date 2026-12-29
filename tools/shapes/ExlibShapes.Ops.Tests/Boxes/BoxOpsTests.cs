using System.Linq;
using ExpandedLib.Shapes.Ops.Boxes;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests.Boxes;

public class BoxOpsTests {
  private static readonly int[] Edge = [-2, 0, -1];

  private static BoxDoc Doc() =>
    BoxFixture.Doc("cupolatop") with {
      ReadOnly = false,
    };

  private static Cell At(BoxDoc d, int[] at) =>
    d.Cells[d.IndexOf(at[0], at[1], at[2])];

  private static string TopUid(BoxDoc d) =>
    At(d, Edge).Boxes.Single(b => b.Kind == BoxKind.Control).Uid;

  [Fact]
  public void AddBox_appends_with_the_next_uid_pins_the_cell_and_names_it() {
    OpResult r = BoxOps.AddBox(
      Doc(),
      Edge,
      BoxKind.Collision,
      [0, 0, 0, 8, 8, 8]
    );
    Cell cell = At(r.Doc, Edge);
    Assert.True(cell.Pinned);
    Assert.Equal(Edge, r.Changed);
    Assert.Equal("-2,0,-1/6", cell.Boxes[^1].Uid);
    Assert.Equal(7, cell.Next);
  }

  [Fact]
  public void AddBox_refuses_a_control_with_no_id_a_door_with_no_leaf_and_a_cell_the_block_lacks() {
    Assert.Throws<BoxOpException>(() =>
      BoxOps.AddBox(Doc(), Edge, BoxKind.Control, [0, 0, 0, 1, 1, 1])
    );
    Assert.Throws<BoxOpException>(() =>
      BoxOps.AddBox(Doc(), Edge, BoxKind.Door, [0, 0, 0, 1, 1, 1], "d")
    );
    Assert.Throws<BoxOpException>(() =>
      BoxOps.AddBox(Doc(), [9, 9, 9], BoxKind.Collision, [0, 0, 0, 1, 1, 1])
    );
  }

  [Fact]
  public void AddBox_of_a_door_leaf_starts_the_doors_flag_shut() {
    BoxDoc d = BoxOps
      .AddBox(Doc(), Edge, BoxKind.Door, [0, 0, 0, 8, 8, 8], "hatch", "shut")
      .Doc;
    Assert.False(At(d, Edge).OpenCollides["hatch"]);
  }

  [Fact]
  public void AddBox_of_a_door_leaf_takes_the_flag_it_is_given() {
    BoxDoc d = BoxOps
      .AddBox(
        Doc(),
        Edge,
        BoxKind.Door,
        [0, 0, 0, 8, 8, 8],
        "hatch",
        "open",
        true
      )
      .Doc;
    Assert.True(At(d, Edge).OpenCollides["hatch"]);
    d = BoxOps
      .AddBox(d, Edge, BoxKind.Door, [0, 0, 0, 4, 4, 4], "hatch", "shut")
      .Doc;
    Assert.True(At(d, Edge).OpenCollides["hatch"]);
  }

  [Fact]
  public void DeleteBox_removes_it_and_the_last_leaf_takes_the_door_flag() {
    BoxDoc d = Doc();
    Cell principal = d.Cells[0];
    foreach (DocBox leaf in principal.Boxes.Where(b => b.Kind == BoxKind.Door))
      d = BoxOps.DeleteBox(d, leaf.Uid).Doc;
    Assert.DoesNotContain(d.Cells[0].Boxes, b => b.Kind == BoxKind.Door);
    Assert.Empty(d.Cells[0].OpenCollides);
    Assert.True(d.Cells[0].Pinned);
  }

  [Fact]
  public void DuplicateBox_copies_into_the_same_cell_or_another() {
    BoxDoc d = Doc();
    string uid = TopUid(d);
    BoxDoc same = BoxOps.DuplicateBox(d, uid, null).Doc;
    Assert.Equal(At(d, Edge).Boxes.Count + 1, At(same, Edge).Boxes.Count);
    BoxDoc other = BoxOps.DuplicateBox(d, uid, [-1, 0, -1]).Doc;
    DocBox copy = At(other, [-1, 0, -1]).Boxes[^1];
    Assert.Equal("-1,0,-1/" + At(d, [-1, 0, -1]).Next, copy.Uid);
    Assert.Equal("top", copy.Control);
    Assert.False(At(other, Edge).Pinned);
  }

  [Fact]
  public void MoveBox_shifts_by_whole_sixteenths_and_refuses_a_fraction() {
    BoxDoc d = Doc();
    string uid = TopUid(d);
    double[] was = At(d, Edge).Boxes.Single(b => b.Uid == uid).Box;
    BoxDoc moved = BoxOps.MoveBox(d, uid, [1, 2, 3]).Doc;
    Assert.Equal(
      was.Select((v, i) => v + new double[] { 1, 2, 3 }[i % 3]),
      At(moved, Edge).Boxes.Single(b => b.Uid == uid).Box
    );
    Assert.Throws<BoxOpException>(() => BoxOps.MoveBox(d, uid, [0.5, 0, 0]));
  }

  // Fails when setFace rounds a fraction instead of refusing it.
  [Fact]
  public void SetFace_refuses_a_value_that_is_not_whole() {
    BoxDoc d = Doc();
    Assert.Throws<BoxOpException>(() =>
      BoxOps.SetFace(d, TopUid(d), "x2", 3.5)
    );
  }

  [Theory]
  [InlineData("z1", -20, 2)]
  [InlineData("z2", 40, 5)]
  public void SetFace_takes_a_face_past_the_cell(
    string face,
    double value,
    int index
  ) {
    BoxDoc d = Doc();
    BoxDoc set = BoxOps.SetFace(d, TopUid(d), face, value).Doc;
    Assert.Equal(
      value,
      At(set, Edge).Boxes.Single(b => b.Kind == BoxKind.Control).Box[index]
    );
  }

  // Fails when SetFace or AddBox accept a min face at or above its max face.
  [Fact]
  public void SetFace_refuses_a_face_past_its_opposite() {
    BoxDoc d = Doc();
    string uid = TopUid(d);
    double[] box = At(d, Edge).Boxes.Single(b => b.Uid == uid).Box;
    Assert.Throws<BoxOpException>(() => BoxOps.SetFace(d, uid, "x2", box[0]));
    Assert.Throws<BoxOpException>(() =>
      BoxOps.SetFace(d, uid, "y1", box[4] + 1)
    );
    Assert.Throws<BoxOpException>(() =>
      BoxOps.AddBox(d, Edge, BoxKind.Collision, [4, 0, 0, 4, 8, 8])
    );
  }

  [Fact]
  public void SetFace_sets_one_face_and_refuses_an_unknown_face() {
    BoxDoc d = Doc();
    string uid = TopUid(d);
    BoxDoc set = BoxOps.SetFace(d, uid, "y2", 7).Doc;
    double[] was = At(d, Edge).Boxes.Single(b => b.Uid == uid).Box;
    double[] now = At(set, Edge).Boxes.Single(b => b.Uid == uid).Box;
    Assert.Equal(was.Select((v, i) => i == 4 ? 7 : v), now);
    Assert.Throws<BoxOpException>(() => BoxOps.SetFace(d, uid, "w", 1));
  }

  [Fact]
  public void SetKind_changes_what_a_box_does_and_keeps_a_door_leaf_a_leaf() {
    BoxDoc d = Doc();
    string uid = TopUid(d);
    BoxDoc sel = BoxOps.SetKind(d, uid, BoxKind.Selection).Doc;
    DocBox b = At(sel, Edge).Boxes.Single(x => x.Uid == uid);
    Assert.Equal((BoxKind.Selection, (string?)null), (b.Kind, b.Control));
    Assert.Throws<BoxOpException>(() =>
      BoxOps.SetKind(sel, uid, BoxKind.Control)
    );
    Assert.Throws<BoxOpException>(() =>
      BoxOps.SetKind(
        d,
        d.Cells[0].Boxes.First(x => x.Kind == BoxKind.Door).Uid,
        BoxKind.Body
      )
    );
  }

  [Fact]
  public void BindControl_binds_a_body_and_frees_it_and_refuses_a_control_with_no_id() {
    BoxDoc d = Doc();
    string body = At(d, Edge).Boxes.First(b => b.Kind == BoxKind.Collision).Uid;
    BoxDoc asBody = BoxOps.SetKind(d, body, BoxKind.Body).Doc;
    BoxDoc bound = BoxOps.BindControl(asBody, body, "top").Doc;
    Assert.Equal(
      "top",
      At(bound, Edge).Boxes.Single(b => b.Uid == body).Control
    );
    Assert.Null(
      At(BoxOps.BindControl(bound, body, null).Doc, Edge)
        .Boxes.Single(b => b.Uid == body)
        .Control
    );
    Assert.Throws<BoxOpException>(() => BoxOps.BindControl(d, TopUid(d), null));
    Assert.Throws<BoxOpException>(() =>
      BoxOps.BindControl(
        d,
        At(d, Edge).Boxes.First(b => b.Kind == BoxKind.Collision).Uid,
        "top"
      )
    );
  }

  [Fact]
  public void SetDoorFlag_sets_the_flag_of_the_leafs_door() {
    BoxDoc d = Doc();
    string leaf = d.Cells[0].Boxes.First(b => b.Kind == BoxKind.Door).Uid;
    Assert.True(
      BoxOps.SetDoorFlag(d, leaf, true).Doc.Cells[0].OpenCollides["tunneldoor"]
    );
    Assert.Throws<BoxOpException>(() => BoxOps.SetDoorFlag(d, TopUid(d), true));
  }

  [Fact]
  public void Unpin_returns_a_cell_to_the_golden_and_refuses_an_unpinned_one() {
    BoxDoc d = Doc();
    BoxDoc edited = BoxOps.SetFace(d, TopUid(d), "x2", 5).Doc;
    BoxDoc back = BoxOps.Unpin(edited, Edge).Doc;
    Assert.False(At(back, Edge).Pinned);
    Assert.Equal(
      At(d, Edge).Boxes.Select(b => b.Box),
      At(back, Edge).Boxes.Select(b => b.Box)
    );
    Assert.Throws<BoxOpException>(() => BoxOps.Unpin(d, Edge));
  }

  // Fails when a cell keeps its old boxes or its control ids, or is left unpinned so Save writes nothing for it.
  [Fact]
  public void FillBody_leaves_every_cell_one_pinned_full_body_box() {
    BoxDoc filled = BoxOps.Apply(Doc(), "fillBody", new JObject()).Doc;
    Assert.All(
      filled.Cells,
      c => {
        Assert.True(c.Pinned);
        DocBox only = Assert.Single(c.Boxes);
        Assert.Equal(BoxKind.Body, only.Kind);
        Assert.Null(only.Control);
        Assert.Equal([0, 0, 0, 16, 16, 16], only.Box);
      }
    );
  }

  // Fails when a cell clear touches another cell, leaves a box, or leaves the cell unpinned so Save drops it.
  [Fact]
  public void ClearBoxes_empties_one_cell_or_every_cell() {
    BoxDoc d = Doc();
    BoxDoc one = BoxOps
      .Apply(
        d,
        "clearBoxes",
        JObject.Parse($$"""{"cell": [{{Edge[0]}}, {{Edge[1]}}, {{Edge[2]}}]}""")
      )
      .Doc;
    Assert.True(At(one, Edge).Pinned);
    Assert.Empty(At(one, Edge).Boxes);
    Assert.All(
      one.Cells.Where(c => c != At(one, Edge)),
      c => Assert.Equal(d.Cells[one.Cells.IndexOf(c)], c)
    );
    BoxDoc all = BoxOps.Apply(d, "clearBoxes", new JObject()).Doc;
    Assert.All(
      all.Cells,
      c => {
        Assert.True(c.Pinned);
        Assert.Empty(c.Boxes);
      }
    );
  }

  [Fact]
  public void Editing_a_cell_with_a_derived_selection_gives_it_selection_boxes_of_its_own() {
    BoxDoc d = BoxDoc.FromGolden(
      JObject.Parse(
        """{"attributes": {"principalCell": {"collisionBoxes": [{"x1":0,"y1":0,"z1":0,"x2":1,"y2":0.5,"z2":1}]}}}"""
      ),
      new Sheet("t", "g", 0, [], []),
      new System.Collections.Generic.Dictionary<string, string>()
    );
    BoxDoc set = BoxOps.SetFace(d, "0,0,0/0", "y2", 4).Doc;
    Cell cell = set.Cells[0];
    Assert.False(cell.SelectionNull);
    Assert.Equal(BoxKind.Body, Assert.Single(cell.Boxes).Kind);
    Assert.Equal([0, 0, 0, 16, 4, 16], cell.Boxes[0].Box);
  }

  [Fact]
  public void A_read_only_document_refuses_every_op() {
    BoxDoc d = BoxFixture.Doc("cupolatop");
    Assert.Throws<BoxOpException>(() =>
      BoxOps.Apply(d, "unpin", JObject.Parse("""{"cell": [0,0,0]}"""))
    );
  }

  [Fact]
  public void Apply_runs_an_op_by_name_and_refuses_an_unknown_one() {
    BoxDoc d = Doc();
    OpResult r = BoxOps.Apply(
      d,
      "addBox",
      JObject.Parse(
        """{"cell": [-2,0,-1], "kind": "particle", "box": [0,0,0,4,4,4]}"""
      )
    );
    Assert.Equal(BoxKind.Particle, At(r.Doc, Edge).Boxes[^1].Kind);
    Assert.Throws<BoxOpException>(() => BoxOps.Apply(d, "nothing", []));
  }

  // Fails when SetRole leaves the old door flag behind or does not start one for a new door leaf.
  [Fact]
  public void SetRole_sets_kind_control_and_leaf_together_and_the_door_flags_follow() {
    BoxDoc d = Doc();
    string uid = TopUid(d);
    BoxDoc door = BoxOps.SetRole(d, uid, BoxKind.Door, "hatch", "open").Doc;
    DocBox leaf = At(door, Edge).Boxes.Single(b => b.Uid == uid);
    Assert.Equal(
      (BoxKind.Door, "hatch", "open"),
      (leaf.Kind, leaf.Control, leaf.Leaf)
    );
    Assert.False(At(door, Edge).OpenCollides["hatch"]);
    BoxDoc back = BoxOps
      .SetRole(door, uid, BoxKind.Selection, "hatch", "open")
      .Doc;
    DocBox sel = At(back, Edge).Boxes.Single(b => b.Uid == uid);
    Assert.Equal(
      (BoxKind.Selection, (string?)null, (string?)null),
      (sel.Kind, sel.Control, sel.Leaf)
    );
    Assert.DoesNotContain("hatch", At(back, Edge).OpenCollides.Keys);
  }

  // Fails when SetRole stops checking a control id for Control or Door, or a leaf for Door.
  [Fact]
  public void SetRole_refuses_a_control_or_door_with_no_id_and_a_door_with_no_leaf() {
    BoxDoc d = Doc();
    string uid = TopUid(d);
    Assert.Throws<BoxOpException>(() =>
      BoxOps.SetRole(d, uid, BoxKind.Control, null, null)
    );
    Assert.Throws<BoxOpException>(() =>
      BoxOps.SetRole(d, uid, BoxKind.Door, null, "shut")
    );
    Assert.Throws<BoxOpException>(() =>
      BoxOps.SetRole(d, uid, BoxKind.Door, "hatch", null)
    );
  }

  // Fails when SetBox drops the value check (2.5 is in order) or the order check (3 over 2 is in range).
  [Fact]
  public void SetBox_sets_all_six_faces_and_refuses_a_fraction_and_a_min_past_its_max() {
    BoxDoc d = Doc();
    string uid = TopUid(d);
    BoxDoc set = BoxOps.SetBox(d, uid, [1, 2, 3, 9, 10, 11]).Doc;
    Assert.Equal(
      [1, 2, 3, 9, 10, 11],
      At(set, Edge).Boxes.Single(b => b.Uid == uid).Box
    );
    Assert.Throws<BoxOpException>(() =>
      BoxOps.SetBox(d, uid, [0, 0, 0, 2.5, 4, 4])
    );
    Assert.Throws<BoxOpException>(() =>
      BoxOps.SetBox(d, uid, [3, 0, 0, 2, 4, 4])
    );
    Assert.Throws<BoxOpException>(() =>
      BoxOps.SetBox(d, "9,9,9/0", [0, 0, 0, 4, 4, 4])
    );
  }

  // Fails when FillBody ignores its cell and fills the block.
  [Fact]
  public void FillBody_given_a_cell_fills_only_that_cell() {
    BoxDoc d = Doc();
    BoxDoc one = BoxOps
      .Apply(d, "fillBody", JObject.Parse("""{"cell": [-2,0,-1]}"""))
      .Doc;
    Cell cell = At(one, Edge);
    Assert.Equal([0, 0, 0, 16, 16, 16], Assert.Single(cell.Boxes).Box);
    Assert.All(
      one.Cells.Where(c => c != cell),
      c => Assert.Equal(d.Cells[one.Cells.IndexOf(c)], c)
    );
  }

  // Fails when a batch skips a refused op instead of refusing, or leaves the cell out of the message.
  [Fact]
  public void Batch_runs_its_ops_in_order_and_a_refused_op_refuses_all_and_names_the_cell() {
    BoxDoc d = Doc();
    JObject ok = JObject.Parse(
      """{"ops": [{"op": "addBox", "args": {"cell": [-2,0,-1], "kind": "particle", "box": [0,0,0,4,4,4]}}, {"op": "deleteBox", "args": {"uid": "-2,0,-1/6"}}]}"""
    );
    OpResult r = BoxOps.Apply(d, "batch", ok);
    Assert.Null(r.Changed);
    Assert.DoesNotContain(At(r.Doc, Edge).Boxes, b => b.Uid == "-2,0,-1/6");
    Assert.Equal(7, At(r.Doc, Edge).Next);
    BoxOpException e = Assert.Throws<BoxOpException>(() =>
      BoxOps.Apply(
        d,
        "batch",
        JObject.Parse(
          """{"ops": [{"op": "fillBody", "args": {}}, {"op": "addBox", "args": {"cell": [-2,0,-1], "kind": "body", "box": [0,0,0,4.5,4,4]}}]}"""
        )
      )
    );
    Assert.Contains("cell -2,0,-1", e.Message);
    Assert.Contains("op 2", e.Message);
  }

  // Fails when a batch lets undo, redo, revert or another batch run inside it.
  [Theory]
  [InlineData("undo")]
  [InlineData("redo")]
  [InlineData("revert")]
  [InlineData("batch")]
  public void Batch_refuses_the_journal_ops_inside_it(string op) {
    Assert.Throws<BoxOpException>(() =>
      BoxOps.Apply(
        Doc(),
        "batch",
        JObject.Parse("{\"ops\": [{\"op\": \"" + op + "\", \"args\": {}}]}")
      )
    );
  }
}
