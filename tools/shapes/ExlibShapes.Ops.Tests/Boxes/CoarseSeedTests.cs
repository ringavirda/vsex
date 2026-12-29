using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using ExpandedLib.Shapes.Ops.Boxes;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests.Boxes;

public class CoarseSeedTests {
  private static readonly ControlInfo[] Controls =
  [
    new("lever", "control", 1, null, false),
    new("frame", "part", 1, null, false),
    new("dial", "instrument", 1, null, false),
  ];

  private static readonly Dictionary<string, string[]> Elements = new() {
    ["lever"] = ["Root/Arm"],
    ["frame"] = ["Root/Frame"],
    ["dial"] = ["Root/Dial"],
  };

  private static Cell Empty(int x, int y, int z) =>
    new(x, y, z, false, true, [], ImmutableDictionary<string, bool>.Empty, 0);

  private static BoxDoc Doc(bool readOnly = false, params Cell[] cells) =>
    new("seed", readOnly, false, Controls, [.. cells], [.. cells]);

  private static Cell At(BoxDoc d, int x, int y, int z) =>
    d.Cells[d.IndexOf(x, y, z)];

  private static DrawnPiece Piece(string path, params double[] box) =>
    new(path, box);

  private static BoxDoc Seed(BoxDoc doc, params DrawnPiece[] drawn) =>
    CoarseSeed.Apply(doc, Elements, drawn).Doc;

  // Fails when the full-cube branch is removed: a cell filled past the threshold takes the voxel bounds.
  [Fact]
  public void A_cell_the_voxels_fill_is_one_full_cube_and_a_sparse_one_takes_their_bounds() {
    BoxDoc d = Seed(
      Doc(false, Empty(0, 0, 0), Empty(0, 1, 0), Empty(1, 0, 0)),
      Piece("Frame/Slab", 1, 1, 0, 15, 15, 16),
      Piece("Frame/Slab", 16, 0, 0, 20, 16, 4)
    );
    Assert.Equal(
      [0, 0, 0, 16, 16, 16],
      Assert.Single(At(d, 0, 0, 0).Boxes).Box
    );
    Cell sparse = At(d, 1, 0, 0);
    Assert.Equal([0, 0, 0, 4, 16, 4], Assert.Single(sparse.Boxes).Box);
    Assert.All(d.Cells, c => Assert.True(c.Pinned));
  }

  [Fact]
  public void A_control_has_one_box_per_cell_with_its_id_and_the_bounds_of_its_voxels_there() {
    BoxDoc d = Seed(
      Doc(false, Empty(0, 0, 0), Empty(1, 0, 0)),
      Piece("Arm", 4, 2, 4, 20, 10, 8)
    );
    DocBox a = Assert.Single(At(d, 0, 0, 0).Boxes);
    Assert.Equal(("lever", BoxKind.Body), (a.Control, a.Kind));
    Assert.Equal([4, 2, 4, 16, 10, 8], a.Box);
    DocBox b = Assert.Single(At(d, 1, 0, 0).Boxes);
    Assert.Equal("lever", b.Control);
    Assert.Equal([0, 2, 4, 4, 10, 8], b.Box);
  }

  // Fails when a part keeps its id or an instrument gets a box.
  [Fact]
  public void A_part_has_no_id_and_an_instrument_no_box() {
    BoxDoc d = Seed(
      Doc(false, Empty(0, 0, 0), Empty(1, 0, 0)),
      Piece("Frame/Post", 0, 0, 0, 16, 16, 16),
      Piece("Dial", 16, 0, 0, 20, 4, 4)
    );
    DocBox part = Assert.Single(At(d, 0, 0, 0).Boxes);
    Assert.Null(part.Control);
    Assert.Empty(At(d, 1, 0, 0).Boxes);
  }

  // Fails when the stood-on test is dropped and every cell splits, or the split is never made.
  [Fact]
  public void Collision_is_split_off_only_on_a_cell_a_player_stands_on() {
    var stood = Piece("Frame/Deck", 0, 0, 0, 16, 10, 16);
    BoxDoc open = Seed(Doc(false, Empty(0, 0, 0)), stood);
    Cell top = At(open, 0, 0, 0);
    Assert.Equal(
      [BoxKind.Selection, BoxKind.Collision],
      top.Boxes.Select(b => b.Kind)
    );
    Assert.Equal([0, 0, 0, 16, 16, 16], top.Boxes[0].Box);
    Assert.Equal([0, 0, 0, 16, 10, 16], top.Boxes[1].Box);

    BoxDoc covered = Seed(
      Doc(false, Empty(0, 0, 0), Empty(0, 1, 0)),
      stood,
      Piece("Frame/Roof", 0, 16, 0, 16, 32, 16)
    );
    DocBox below = Assert.Single(At(covered, 0, 0, 0).Boxes);
    Assert.Equal(BoxKind.Body, below.Kind);
    Assert.Equal([0, 0, 0, 16, 16, 16], below.Box);
  }

  [Fact]
  public void A_pinned_cell_and_a_cells_particle_boxes_stay() {
    Cell pinned = Empty(0, 0, 0) with {
      Pinned = true,
      Boxes = [new DocBox("0,0,0/0", BoxKind.Collision, [0, 0, 0, 2, 2, 2])],
      Next = 1,
    };
    Cell loose = Empty(1, 0, 0) with {
      Boxes = [new DocBox("1,0,0/0", BoxKind.Particle, [0, 0, 0, 4, 4, 4])],
      Next = 1,
    };
    BoxDoc d = Seed(
      Doc(false, pinned, loose),
      Piece("Frame/Post", 0, 0, 0, 40, 16, 16)
    );
    Assert.Equal(pinned, At(d, 0, 0, 0));
    Cell seeded = At(d, 1, 0, 0);
    Assert.Equal(
      [BoxKind.Particle, BoxKind.Body],
      seeded.Boxes.Select(b => b.Kind)
    );
    Assert.Equal("1,0,0/1", seeded.Boxes[1].Uid);
  }

  [Fact]
  public void A_read_only_document_is_refused() {
    Assert.Throws<BoxOpException>(() =>
      CoarseSeed.Apply(Doc(true, Empty(0, 0, 0)), Elements, [])
    );
  }

  // Fails when Seed writes the layout file, or leaves no draft, or is not one undo step.
  [Fact]
  public void The_session_seeds_into_the_draft_and_writes_the_layout_file_only_on_save() {
    using var fixture = new BoxFixture(true);
    BoxSession s = fixture.Project().Open("cupolatop")!;
    string before = File.ReadAllText(s.LayoutPath!);
    s.Seed([Piece("Any", 0, 0, 0, 4, 4, 4)]);
    Assert.True(s.Dirty);
    Assert.True(File.Exists(s.DraftPath));
    Assert.Equal(before, File.ReadAllText(s.LayoutPath!));
    Assert.All(s.Doc.Cells, c => Assert.True(c.Pinned));
    s.Apply("undo", new Newtonsoft.Json.Linq.JObject());
    Assert.False(s.Dirty);
    s.Apply("redo", new Newtonsoft.Json.Linq.JObject());
    s.Save();
    Assert.NotEqual(before, File.ReadAllText(s.LayoutPath!));
  }
}
