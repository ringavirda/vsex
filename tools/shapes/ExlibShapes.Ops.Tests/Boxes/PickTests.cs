using System.Collections.Generic;
using ExpandedLib.Shapes.Ops.Boxes;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests.Boxes;

public class PickTests {
  private static BoxDoc Two() =>
    BoxDoc.FromGolden(
      JObject.Parse(
        """
        {"attributes": {"principalCell": {"collisionBoxes": [{"x1":0,"y1":0,"z1":0,"x2":1,"y2":1,"z2":1}], "selectionBoxes": [{"x1":0,"y1":0,"z1":0,"x2":1,"y2":1,"z2":1}]},
         "fillerOffsets": [{"x": 1, "y": 0, "z": 0, "collisionBoxes": [{"x1":0,"y1":0,"z1":0,"x2":1,"y2":1,"z2":1}], "selectionBoxes": [{"x1":0,"y1":0,"z1":0,"x2":1,"y2":1,"z2":1}]}]}}
        """
      ),
      new Sheet("t", "g", 0, [], []),
      new Dictionary<string, string>()
    );

  private static readonly System.Func<string, ControlState> Shown = _ =>
    ControlState.Shown;

  // Fails when the nearest hit is replaced by the farthest: the ray from -1 along +x answers cell 1.
  [Fact]
  public void The_nearer_box_wins_across_cells() {
    PickResult r = Pick.At(Two(), Shown, [-1, 0.5, 0.5], [1, 0, 0]);
    Assert.Equal("0,0,0/0", r.Uid);
    Assert.Equal(1, r.Distance, 6);
    Assert.Empty(r.Tie);
    PickResult back = Pick.At(Two(), Shown, [3, 0.5, 0.5], [-1, 0, 0]);
    Assert.Equal("1,0,0/0", back.Uid);
  }

  // Fails when the tie order is reversed: the later box in compose order wins.
  [Fact]
  public void Boxes_at_the_same_distance_tie_and_the_earlier_in_compose_order_wins() {
    BoxDoc d = Two();
    d = BoxOps
      .AddBox(
        d with {
          ReadOnly = false,
        },
        [0, 0, 0],
        BoxKind.Selection,
        [0, 0, 0, 16, 16, 16]
      )
      .Doc;
    PickResult r = Pick.At(d, Shown, [-1, 0.5, 0.5], [1, 0, 0]);
    Assert.Equal("0,0,0/0", r.Uid);
    Assert.Equal(["0,0,0/1"], r.Tie);
  }

  [Fact]
  public void A_hidden_control_box_is_not_hit_and_a_miss_answers_null() {
    BoxDoc d = Two() with { ReadOnly = false };
    d = BoxOps
      .SetKind(
        BoxOps
          .BindControl(
            BoxOps.SetKind(d, "0,0,0/0", BoxKind.Body).Doc,
            "0,0,0/0",
            "c"
          )
          .Doc,
        "0,0,0/0",
        BoxKind.Control
      )
      .Doc;
    PickResult hidden = Pick.At(
      d,
      id => id == "c" ? ControlState.Hidden : ControlState.Shown,
      [-1, 0.5, 0.5],
      [1, 0, 0]
    );
    Assert.Equal("1,0,0/0", hidden.Uid);
    Assert.Null(Pick.At(d, Shown, [-1, 5, 0.5], [1, 0, 0]).Uid);
  }

  [Fact]
  public void A_door_leaf_is_hit_by_the_leaf_its_state_shows_and_the_opening_not_at_all() {
    BoxDoc d = Two() with { ReadOnly = false };
    d = BoxOps
      .AddBox(d, [0, 0, 0], BoxKind.Door, [0, 0, 0, 4, 16, 16], "dr", "shut")
      .Doc;
    d = BoxOps
      .AddBox(d, [0, 0, 0], BoxKind.Door, [12, 0, 0, 16, 16, 16], "dr", "open")
      .Doc;
    d = BoxOps
      .AddBox(d, [0, 0, 0], BoxKind.Door, [0, 0, 0, 1, 1, 1], "dr", "opening")
      .Doc;
    Assert.Equal("0,0,0/1", Pick.At(d, Shown, [-1, 0.5, 0.5], [1, 0, 0]).Uid);
    Assert.Equal("0,0,0/0", Pick.At(d, Shown, [0.8, 0.5, 0.5], [1, 0, 0]).Uid);
    Assert.Equal(
      "0,0,0/2",
      Pick.At(d, _ => ControlState.Open, [0.8, 0.5, 0.5], [1, 0, 0]).Uid
    );
    Assert.Equal(
      "0,0,0/0",
      Pick.At(d, _ => ControlState.Hidden, [-1, 0.5, 0.5], [1, 0, 0]).Uid
    );
  }

  // Fails when Pick tries the leaves of a door set in a door that is open: the ray meets the small door's shut leaf
  // before the body.
  [Fact]
  public void A_door_set_in_an_open_door_is_not_hit() {
    BoxDoc d = ComposeTests.Nested();
    Assert.Equal(
      "smalldoor",
      Control(d, Pick.At(d, _ => ControlState.Shown, [0.5, 0.6, 2], [0, 0, -1]))
    );
    Assert.Null(
      Control(
        d,
        Pick.At(
          d,
          id => id == "maindoor" ? ControlState.Open : ControlState.Shown,
          [0.5, 0.6, 2],
          [0, 0, -1]
        )
      )
    );
  }

  private static string? Control(BoxDoc d, PickResult r) =>
    d.Cells[0].Boxes.Find(b => b.Uid == r.Uid)?.Control;
}
