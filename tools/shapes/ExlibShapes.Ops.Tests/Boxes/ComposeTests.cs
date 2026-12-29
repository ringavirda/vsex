using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Shapes.Ops.Boxes;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests.Boxes;

public class ComposeTests {
  private static void Same(JToken want, IReadOnlyList<Placed> got, bool ids) {
    Assert.Equal(want.Count(), got.Count);
    for (int i = 0; i < got.Count; i++) {
      JToken box = ids ? want[i]!["box"]! : want[i]!;
      for (int k = 0; k < 6; k++)
        Assert.Equal((double)box[k]! * 16, got[i].Box[k], 3);
      if (ids)
        Assert.Equal((string?)want[i]!["id"], got[i].Id);
    }
  }

  // Fails when a Hidden control is not dropped (its box is added to the selection) or keepEmpty is ignored (a hidden
  // door at stage 0 falls back to the body box): the sample's selection list differs.
  [Theory]
  [InlineData("cupolahearth")]
  [InlineData("cupolatop")]
  [InlineData("puddlinghearth")]
  public void Composed_cells_follow_the_sheet_samples(string code) {
    Sheet sheet = BoxFixture.Sheet(code);
    BoxDoc doc = BoxFixture.Doc(code);
    Assert.NotEmpty(sheet.Samples);
    foreach (JObject sample in sheet.Samples) {
      int stage = (int)sample["stage"]!;
      var overrides = ((JArray)sample["open"]!).ToDictionary(
        o => (string)o!,
        _ => ControlState.Open
      );
      var state = Compose.States(doc, stage, overrides);
      foreach (JObject want in (JArray)sample["cells"]!) {
        int[] at = [.. want["at"]!.Select(v => (int)v)];
        Cell cell = doc.Cells[doc.IndexOf(at[0], at[1], at[2])];
        ComposedCell got = Compose.Of(
          cell,
          state,
          doc.KeepEmpty,
          Compose.Within(doc)
        );
        Same(want["collision"]!, got.Collision, false);
        Same(want["selection"]!, got.Selection, true);
      }
    }
  }

  internal static BoxDoc Nested() =>
    BoxDoc.FromGolden(
      JObject.Parse(
        """
        {"attributes": {
          "controls": [{"id": "maindoor", "kind": "door"}, {"id": "smalldoor", "kind": "door"}],
          "principalCell": {"collisionBoxes": [{"x1":0,"y1":0,"z1":0,"x2":1,"y2":0.25,"z2":1}], "doors": [
            {"control": "maindoor", "shut": [{"x1":0,"y1":0.25,"z1":0.75,"x2":1,"y2":1,"z2":0.875}],
             "open": [{"x1":0,"y1":0.25,"z1":0,"x2":0.125,"y2":1,"z2":0.75}], "opening": [], "openCollides": false},
            {"control": "smalldoor", "within": "maindoor", "shut": [{"x1":0.25,"y1":0.5,"z1":0.875,"x2":0.75,"y2":0.75,"z2":1}],
             "open": [{"x1":0.75,"y1":0.5,"z1":0.875,"x2":0.875,"y2":0.75,"z2":1}], "opening": [], "openCollides": false}]}}}
        """
      ),
      new Sheet("t", "g", 0, [], []),
      new Dictionary<string, string>()
    );

  // Fails when Of stands a door's leaves while the door it is set in is open, or FromGolden drops the golden's
  // `within`: the small door's leaf stays in the collision and selection.
  [Fact]
  public void A_door_set_in_an_open_door_drops_its_leaves() {
    BoxDoc doc = Nested();
    var within = Compose.Within(doc);
    ComposedCell shut = Compose.Of(
      doc.Cells[0],
      _ => ControlState.Shown,
      true,
      within
    );
    ComposedCell open = Compose.Of(
      doc.Cells[0],
      id => id == "maindoor" ? ControlState.Open : ControlState.Shown,
      true,
      within
    );
    Assert.Equal("maindoor", Assert.Single(within).Value);
    Assert.Equal(
      ["maindoor", "smalldoor", null],
      shut.Selection.Select(p => p.Id)
    );
    Assert.Equal(3, shut.Collision.Count);
    Assert.Equal(["maindoor", null], open.Selection.Select(p => p.Id));
    Assert.Single(open.Collision);
  }

  [Fact]
  public void A_cell_with_no_particle_box_gives_its_collision_to_particles() {
    BoxDoc doc = BoxFixture.Doc("cupolatop");
    ComposedCell plain = Compose.Of(
      doc.Cells[1],
      _ => ControlState.Shown,
      true
    );
    Assert.Same(plain.Collision, plain.Particle);
    BoxDoc with = BoxOps
      .AddBox(doc, [-2, 0, -1], BoxKind.Particle, [0, 0, 0, 4, 4, 4])
      .Doc;
    ComposedCell own = Compose.Of(with.Cells[1], _ => ControlState.Shown, true);
    Assert.Equal([0, 0, 0, 4, 4, 4], Assert.Single(own.Particle).Box);
  }

  [Fact]
  public void Unbound_lists_a_control_no_cell_carries_and_no_tracked_one() {
    BoxDoc doc = BoxFixture.Doc("cupolatop");
    Assert.Empty(Compose.Unbound(doc));
    BoxDoc bare = doc with {
      Controls =
      [
        .. doc.Controls,
        new ControlInfo("ghost", "valve", 0, null, false),
        new ControlInfo("arm", "lever", 0, null, true),
      ],
    };
    Assert.Equal(["ghost"], Compose.Unbound(bare));
  }

  // Fails when the overlap check skips pinned cells or the grid check is dropped: the findings list lacks its code.
  [Fact]
  public void Findings_report_each_cheap_check_on_pinned_cells() {
    BoxDoc doc = BoxFixture.Doc("cupolatop") with { ReadOnly = false };
    Assert.Empty(Compose.Findings(doc));
    doc = BoxOps.ClearBoxes(doc, [-1, 0, 1]).Doc;
    doc = BoxOps
      .AddBox(doc, [-1, 0, 1], BoxKind.Selection, [0, 0, 0, 4, 4, 4])
      .Doc;
    doc = BoxOps
      .AddBox(doc, [-1, 0, 1], BoxKind.Selection, [4, 4, 4, 8, 8, 8])
      .Doc;
    doc = BoxOps
      .AddBox(doc, [-1, 0, -1], BoxKind.Control, [0, 0, 0, 4, 4, 4], "nothere")
      .Doc;
    doc = BoxOps
      .AddBox(
        doc,
        [-2, 0, -1],
        BoxKind.Control,
        [0, 0, 0, 4, 4, 4],
        "tunneldoor"
      )
      .Doc;
    doc = BoxOps
      .AddBox(doc, [-2, 0, -1], BoxKind.Control, [2, 2, 2, 8, 8, 8], "top")
      .Doc;
    Cell edge = doc.Cells[doc.IndexOf(-2, 0, -1)];
    doc = doc with {
      Cells = doc.Cells.SetItem(
        doc.IndexOf(-2, 0, -1),
        edge with {
          Boxes = edge.Boxes.Add(
            new DocBox("x/0", BoxKind.Collision, [0.5, 0, 0, 30, 1, 1])
          ),
        }
      ),
    };
    string[] codes =
    [
      .. Compose.Findings(doc).Select(f => f.Code).Distinct().Order(),
    ];
    Assert.Equal(
      ["grid", "idlessSelection", "overlap", "unknownControl"],
      codes
    );
  }

  // Fails when every selection box with no id is a finding: one such box over a smaller collision box, as a cell's
  // footprint that stops clicks passing through while particles leave past the collision, is what the game takes.
  [Fact]
  public void One_selection_box_with_no_id_over_a_collision_box_is_no_finding() {
    BoxDoc doc = BoxFixture.Doc("cupolatop") with { ReadOnly = false };
    doc = BoxOps.ClearBoxes(doc, [-1, 0, 1]).Doc;
    doc = BoxOps
      .AddBox(doc, [-1, 0, 1], BoxKind.Selection, [-8, 0, -8, 24, 11, 24])
      .Doc;
    doc = BoxOps
      .AddBox(doc, [-1, 0, 1], BoxKind.Collision, [-7, 5, -7, 23, 11, 23])
      .Doc;
    Assert.Empty(Compose.Findings(doc));
    doc = BoxOps.AddBox(doc, [-1, 0, 1], BoxKind.Body, [0, 0, 0, 4, 4, 4]).Doc;
    Assert.Equal(
      ["idlessSelection"],
      Compose.Findings(doc).Select(f => f.Code)
    );
  }

  [Fact]
  public void States_hide_a_control_above_the_stage_and_let_an_override_win() {
    BoxDoc doc = BoxFixture.Doc("cupolatop");
    var none = new Dictionary<string, ControlState>();
    Assert.Equal(
      ControlState.Hidden,
      Compose.States(doc, 6, none)("tunneldoor")
    );
    Assert.Equal(
      ControlState.Shown,
      Compose.States(doc, 7, none)("tunneldoor")
    );
    Assert.Equal(
      ControlState.Open,
      Compose.States(
        doc,
        0,
        new Dictionary<string, ControlState> {
          ["tunneldoor"] = ControlState.Open,
        }
      )("tunneldoor")
    );
  }
}
