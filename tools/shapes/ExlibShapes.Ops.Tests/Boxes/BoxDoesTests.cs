using System.Linq;
using ExpandedLib.Shapes.Ops.Boxes;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests.Boxes;

public class BoxDoesTests {
  private static readonly int[] At0 = [0, 0, 0];
  private static readonly double[] Small = [0, 0, 0, 4, 4, 4];

  private static JObject Args(string json) => JObject.Parse(json);

  private static BoxDoc Base() =>
    BoxFixture.Doc("cupolatop") with {
      ReadOnly = false,
    };

  private static Cell Cell0(BoxDoc d) => d.Cells[d.IndexOf(0, 0, 0)];

  // A cell holding one body box and a second box added with the given switches.
  private static (BoxDoc Doc, string Uid) TwoBoxes(
    bool c,
    bool s,
    bool p,
    string kind = "body"
  ) {
    BoxDoc d = BoxOps.FillBody(Base(), At0).Doc;
    d = BoxOps
      .Apply(
        d,
        "addBox",
        Args(
          $$"""{"cell": [0,0,0], "kind": "{{kind}}", "box": [0,0,0,4,4,4], "particles": true}"""
        )
      )
      .Doc;
    string uid = Cell0(d)
      .Boxes.Single(b => !BoxDoes.IsRecord(Cell0(d), b) && b.Box[3] == 4)
      .Uid;
    return (BoxOps.SetDoes(d, uid, c, s, p).Doc, uid);
  }

  private static string Written(BoxDoc d) =>
    new JArray(d.Cells.Select(c => LayoutDoc.CellJson(c, []))).ToString();

  private static BoxDoc Reread(BoxDoc d) =>
    LayoutDoc.Read(
      new JObject {
        ["controls"] = new JArray(
          d.Controls.Select(c => new JObject {
            ["id"] = c.Id,
            ["kind"] = c.Kind,
          })
        ),
        ["cells"] = JArray.Parse(Written(d)),
      },
      BoxFixture.Sheet("cupolatop"),
      new System.Collections.Generic.Dictionary<string, string>()
    );

  private static int Records(BoxDoc d) =>
    Cell0(d).Boxes.Count(b => b.Kind == BoxKind.Particle);

  public static TheoryData<bool, bool, bool> Combinations() {
    var data = new TheoryData<bool, bool, bool>();
    foreach (bool c in new[] { true, false })
      foreach (bool s in new[] { true, false })
        foreach (bool p in new[] { true, false })
          if (c || s || p)
            data.Add(c, s, p);
    return data;
  }

  // Fails when a box's particle switch is read from a record that is not its own: with collides and selects on and
  // particles off the cell holds one record, the first box's, and the second box would read it as its own.
  [Theory]
  [MemberData(nameof(Combinations))]
  public void Every_combination_survives_a_layout_write_and_read(
    bool c,
    bool s,
    bool p
  ) {
    BoxDoc back = Reread(TwoBoxes(c, s, p).Doc);
    Cell cell = Cell0(back);
    DocBox two = cell.Boxes.Single(b =>
      !BoxDoes.IsRecord(cell, b) && b.Box[3] == 4
    );
    Assert.Equal(c, BoxDoes.Collides(cell, two));
    Assert.Equal(s, BoxDoes.Selects(two));
    Assert.Equal(p, BoxDoes.Particles(cell, two));
    DocBox one = cell.Boxes.Single(b =>
      !BoxDoes.IsRecord(cell, b) && b.Box[3] == 16
    );
    Assert.True(BoxDoes.Particles(cell, one));
  }

  // Fails when the cell always carries particle records: boxes that all stop particles then still write one.
  [Fact]
  public void Particle_records_are_written_only_while_the_cell_needs_them() {
    (BoxDoc on, string uid) = TwoBoxes(true, true, true);
    Assert.Equal(0, Records(on));
    Assert.DoesNotContain("particle", Written(on));
    BoxDoc off = BoxOps.SetDoes(on, uid, true, true, false).Doc;
    Assert.Equal(1, Records(off));
    Assert.Contains("\"particle\"", Written(off));
    BoxDoc again = BoxOps.SetDoes(off, uid, true, true, true).Doc;
    Assert.Equal(0, Records(again));
    Assert.DoesNotContain("particle", Written(again));
  }

  // Fails when a box that does not collide but stops particles leaves the cell with no records.
  [Fact]
  public void A_selection_box_that_stops_particles_gives_every_such_box_a_record() {
    (BoxDoc d, _) = TwoBoxes(false, true, true);
    Assert.Equal(2, Records(d));
  }

  // Fails when a move leaves the record at the box's old corners: the stale one would read as a box of its own.
  [Fact]
  public void A_record_follows_its_box_through_a_move_and_goes_with_a_delete() {
    (BoxDoc d, string uid) = TwoBoxes(false, true, true);
    BoxDoc moved = BoxOps
      .Apply(d, "moveBox", Args($$"""{"uid": "{{uid}}", "d": [2,0,0]}"""))
      .Doc;
    Cell cell = Cell0(moved);
    Assert.Equal(2, Records(moved));
    Assert.DoesNotContain(
      cell.Boxes,
      b => b.Kind == BoxKind.Particle && b.Box[0] == 0 && b.Box[3] == 4
    );
    Assert.True(BoxDoes.Particles(cell, cell.Boxes.Single(b => b.Uid == uid)));
    BoxDoc gone = BoxOps
      .Apply(moved, "deleteBox", Args($$"""{"uid": "{{uid}}"}"""))
      .Doc;
    Assert.Equal(0, Records(gone));
  }

  // Fails when the switches of a control's box map to body whatever Collides says, or Selects off is accepted.
  [Fact]
  public void A_controls_box_selects_and_collides_as_body_or_control() {
    BoxDoc d = Base();
    string uid = Cell0(BoxOps.FillBody(d, At0).Doc).Boxes[0].Uid;
    d = BoxOps.FillBody(d, At0).Doc;
    d = BoxOps.SetDoes(d, uid, true, true, true, true, "irontap", null).Doc;
    Assert.Equal(BoxKind.Body, Cell0(d).Boxes[0].Kind);
    Assert.Equal("irontap", Cell0(d).Boxes[0].Control);
    d = BoxOps.SetDoes(d, uid, false, true, true).Doc;
    Assert.Equal(BoxKind.Control, Cell0(d).Boxes[0].Kind);
    Assert.Equal("irontap", Cell0(d).Boxes[0].Control);
    Assert.Throws<BoxOpException>(() =>
      BoxOps.SetDoes(d, uid, true, false, true)
    );
  }

  // Fails when a door control's box stays a body box, or the switches change a door leaf's kind.
  [Fact]
  public void A_door_controls_box_is_a_door_leaf_the_switches_leave_alone() {
    BoxDoc d = BoxOps.FillBody(Base(), At0).Doc;
    string uid = Cell0(d).Boxes[0].Uid;
    d = BoxOps
      .SetDoes(d, uid, false, false, true, true, "tunneldoor", "open")
      .Doc;
    DocBox box = Cell0(d).Boxes.Single(b => b.Uid == uid);
    Assert.Equal(BoxKind.Door, box.Kind);
    Assert.Equal("open", box.Leaf);
    d = BoxOps.SetDoes(d, uid, true, false, true).Doc;
    Assert.Equal(BoxKind.Door, Cell0(d).Boxes[0].Kind);
    Assert.Equal("open", Cell0(d).Boxes[0].Leaf);
  }

  [Fact]
  public void A_box_that_does_nothing_is_refused_and_a_particle_only_box_is_a_particle_box() {
    (BoxDoc d, string uid) = TwoBoxes(true, true, true);
    Assert.Throws<BoxOpException>(() =>
      BoxOps.SetDoes(d, uid, false, false, false)
    );
    BoxDoc only = BoxOps.SetDoes(d, uid, false, false, true).Doc;
    Assert.Equal(
      BoxKind.Particle,
      Cell0(only).Boxes.Single(b => b.Uid == uid).Kind
    );
  }

  // Fails when the document lists a record as a box of its own.
  [Fact]
  public void The_document_json_lists_the_switches_and_hides_records() {
    (BoxDoc d, string uid) = TwoBoxes(true, true, false);
    Assert.Equal(1, Records(d));
    JArray boxes = (JArray)BoxJson.Cell(Cell0(d))["boxes"]!;
    Assert.Equal(2, boxes.Count);
    JToken two = boxes.Single(b => (string?)b["uid"] == uid);
    Assert.True((bool)two["collides"]!);
    Assert.True((bool)two["selects"]!);
    Assert.False((bool)two["particles"]!);
  }
}
