using System.IO;
using System.Linq;
using ExpandedLib.Shapes.Ops.Boxes;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests.Boxes;

public class BoxSessionTests {
  private static JObject Args(string json) => JObject.Parse(json);

  private static DocBox Body(BoxDoc d) =>
    d.Cells[d.IndexOf(-2, 0, -1)].Boxes.First(b => b.Kind == BoxKind.Body);

  private static BoxSession Top(BoxFixture f) => f.Project().Open("cupolatop")!;

  // Fails when a face past the cell's -8..24 is refused on the move or lost on the way through the layout file.
  [Fact]
  public void A_box_past_a_face_of_its_cell_round_trips_through_the_layout_file() {
    using var f = new BoxFixture(true);
    BoxSession s = Top(f);
    s.Apply(
      "setFace",
      Args($$"""{"uid": "{{Body(s.Doc).Uid}}", "face": "x2", "value": 40}""")
    );
    s.Apply(
      "setFace",
      Args($$"""{"uid": "{{Body(s.Doc).Uid}}", "face": "x1", "value": 30}""")
    );
    s.Apply(
      "moveBox",
      Args($$"""{"uid": "{{Body(s.Doc).Uid}}", "d": [0, -30, 0]}""")
    );
    double[] want = Body(s.Doc).Box;
    Assert.Equal(40, want[3]);
    Assert.Equal(30, want[0]);
    Assert.True(want[1] < -8);
    s.Save();
    Assert.Equal(want, Body(Top(f).Doc).Box);
  }

  // Fails when Save leaves the door flag or the pinned mark out, or a reopened session opens dirty.
  [Fact]
  public void A_saved_edit_comes_back_when_the_project_is_opened_again() {
    using var f = new BoxFixture(true);
    BoxSession s = Top(f);
    s.Apply(
      "setFace",
      Args($$"""{"uid": "{{Body(s.Doc).Uid}}", "face": "z2", "value": 11}""")
    );
    DocBox leaf = s.Doc.Cells[0].Boxes.First(b => b.Kind == BoxKind.Door);
    s.Apply(
      "setDoorFlag",
      Args($$"""{"uid": "{{leaf.Uid}}", "openCollides": true}""")
    );
    s.Save();
    BoxSession again = Top(f);
    Assert.False(again.Dirty);
    Assert.True(again.Doc.Cells[0].OpenCollides["tunneldoor"]);
    Assert.Equal(11, Body(again.Doc).Box[5]);
    Assert.True(again.Doc.Cells[again.Doc.IndexOf(-2, 0, -1)].Pinned);
    Assert.False(again.Doc.Cells[again.Doc.IndexOf(-1, 0, -1)].Pinned);
  }

  // Fails when a control's name is not read from the mod's lang file under the block's code.
  [Fact]
  public void A_controls_name_comes_from_lang() {
    using var f = new BoxFixture(true);
    string lang = Path.Combine(
      f.Root,
      "mods",
      "iiex",
      "assets",
      "iiex",
      "lang"
    );
    Directory.CreateDirectory(lang);
    File.WriteAllText(
      Path.Combine(lang, "en.json"),
      """{"handbook-control-cupolatop-tally": "Tally board", "handbook-control-other-tunneldoor": "Door"}"""
    );
    BoxSession s = Top(f);
    Assert.Equal(
      "Tally board",
      s.Doc.Controls.Single(c => c.Id == "tally").Words
    );
    Assert.Null(s.Doc.Controls.Single(c => c.Id == "tunneldoor").Words);
  }

  // Fails when the sheets are read only directly under tests, or the mod is taken three folders above a sheet.
  [Fact]
  public void Sheets_under_the_data_folder_belong_to_their_mod() {
    using var f = new BoxFixture(true);
    string tests = Path.Combine(f.Root, "mods", "iiex", "tests");
    Directory.CreateDirectory(Path.Combine(tests, "Data"));
    Directory.Move(
      Path.Combine(tests, "boxsheets"),
      Path.Combine(tests, "Data", "boxsheets")
    );

    Assert.Contains("cupolatop", f.Project().Machines());
    Assert.Equal(
      Path.Combine(
        f.Root,
        ".exmod",
        "boxes",
        "iiex",
        "cupolatop.layout.draft.json"
      ),
      Top(f).DraftPath
    );
  }

  // Fails when the cells are sorted unstably, which loses the file's order past 16 cells, or when the draft puts a
  // cell's boxes into the entry that stands at the same position rather than at the same offset.
  [Fact]
  public void A_draft_of_many_cells_reopens_as_it_was_edited() {
    using var f = new BoxFixture(true);
    string path = Path.Combine(
      f.Root,
      "mods/iiex/assets/iiex/layouts/furnace/cupolatop.json"
    );
    JObject layout = JObject.Parse(File.ReadAllText(path));
    var cells = (JArray)layout["cells"]!;
    Assert.True(cells.Count >= 18);
    JToken principal = cells[0];
    principal.Remove();
    cells.Add(principal);
    JToken gone = cells[5];
    var empty = new JObject {
      ["at"] = gone["at"]!.DeepClone(),
      ["emptied"] = true,
    };
    gone.Replace(empty);
    ((JArray)layout["stages"]!).Add(
      new JObject { ["name"] = "iiex:flue/hood", ["elements"] = new JArray() }
    );
    JToken refit = cells[6];
    var held = new JObject {
      ["at"] = refit["at"]!.DeepClone(),
      ["emptied"] = true,
      ["collision"] = JArray.Parse(
        """[{"box": [0, 0, 0, 4, 4, 4], "stage": "iiex:flue/hood"}]"""
      ),
      ["selection"] = JArray.Parse(
        """[{"box": [0, 0, 0, 4, 4, 4], "stage": "iiex:flue/hood"}]"""
      ),
    };
    refit.Replace(held);
    File.WriteAllText(path, layout.ToString());
    string goldenPath = Path.Combine(
      f.Root,
      "mods/iiex/tests/goldens/iiex/blocktypes/furnace/cupolatop.json"
    );
    JObject golden = JObject.Parse(File.ReadAllText(goldenPath));
    golden["entityBehaviors"]![0]!["properties"]!["refits"] = JArray.Parse(
      """[{"name": "iiex:flue", "stages": [{"name": "hood"}]}]"""
    );
    File.WriteAllText(goldenPath, golden.ToString());
    static string At(JToken c) =>
      c["at"]!.ToString(Newtonsoft.Json.Formatting.None);
    static string[] Order(BoxDoc d) =>
      [.. d.Cells.Select(c => $"[{c.X},{c.Y},{c.Z}]")];
    string[] wanted = [At(principal), .. cells.SkipLast(1).Select(At)];

    BoxSession s = Top(f);
    s.Apply(
      "setFace",
      Args($$"""{"uid": "{{Body(s.Doc).Uid}}", "face": "x2", "value": 3}""")
    );
    BoxSession again = Top(f);

    Assert.True(again.Dirty);
    Assert.Equal(wanted, Order(again.Doc));
    Assert.Equal(LayoutDoc.Snapshot(s.Doc), LayoutDoc.Snapshot(again.Doc));
    JToken drafted = JObject.Parse(File.ReadAllText(again.DraftPath!))[
      "cells"
    ]!.Single(c => At(c) == At(empty));
    Assert.True((bool?)drafted["emptied"]);
    JToken refitted = JObject.Parse(File.ReadAllText(again.DraftPath!))[
      "cells"
    ]!.Single(c => At(c) == At(held));
    Assert.True((bool?)refitted["emptied"]);
    Assert.Equal(
      "iiex:flue/hood",
      (string?)refitted["collision"]![0]!["stage"]
    );
  }

  // Fails when the draft is written anywhere but under the checkout's .exmod folder.
  [Fact]
  public void A_draft_stands_under_the_checkouts_exmod_folder() {
    using var f = new BoxFixture(true);
    Assert.Equal(
      Path.Combine(
        f.Root,
        ".exmod",
        "boxes",
        "iiex",
        "cupolatop.layout.draft.json"
      ),
      Top(f).DraftPath
    );
  }

  // Fails when the journal drops the redo stack on undo: Redo then has nothing to redo and the box is not restored.
  [Fact]
  public void Undo_then_redo_restores_the_document() {
    using var f = new BoxFixture(true);
    BoxSession s = Top(f);
    string text = LayoutDoc.Snapshot(s.Doc);
    s.Apply(
      "setFace",
      Args($$"""{"uid": "{{Body(s.Doc).Uid}}", "face": "x2", "value": 3}""")
    );
    string edited = LayoutDoc.Snapshot(s.Doc);
    Assert.True(s.Dirty);
    s.Apply("undo", []);
    Assert.Equal(text, LayoutDoc.Snapshot(s.Doc));
    Assert.False(s.Dirty);
    Assert.True(s.CanRedo);
    s.Apply("redo", []);
    Assert.Equal(edited, LayoutDoc.Snapshot(s.Doc));
    s.Apply("undo", []);
    s.Apply(
      "addBox",
      Args("""{"cell": [0,0,0], "kind": "collision", "box": [0,0,0,1,1,1]}""")
    );
    Assert.False(s.CanRedo);
    Assert.Throws<BoxOpException>(() => s.Apply("redo", []));
  }

  [Fact]
  public void A_refused_op_leaves_the_journal_alone() {
    using var f = new BoxFixture(true);
    BoxSession s = Top(f);
    Assert.Throws<BoxOpException>(() =>
      s.Apply(
        "setFace",
        Args($$"""{"uid": "{{Body(s.Doc).Uid}}", "face": "x1", "value": 0.5}""")
      )
    );
    Assert.False(s.CanUndo);
    Assert.Throws<BoxOpException>(() => s.Apply("undo", []));
  }

  // Fails when a block whose golden names no layout file is left editable.
  [Fact]
  public void A_block_with_no_layout_file_opens_read_only_and_refuses_save() {
    using var f = new BoxFixture();
    BoxSession s = Top(f);
    Assert.True(s.Doc.ReadOnly);
    Assert.Null(s.LayoutPath);
    Assert.Null(s.DraftPath);
    Assert.Throws<BoxOpException>(() => s.Save());
    Assert.Throws<BoxOpException>(() => s.Apply("undo", []));
  }

  [Fact]
  public void Machines_lists_the_sheets_and_Open_answers_null_for_another_code() {
    using var f = new BoxFixture();
    Assert.Equal(
      ["cupolahearth", "cupolatop", "puddlinghearth"],
      f.Project().Machines()
    );
    Assert.Null(f.Project().Open("lathe"));
    Assert.Null(f.Project().Open("../x"));
  }
}
