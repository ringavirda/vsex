using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using ExpandedLib.Shapes.Ops.Boxes;
using ExpandedLib.Shapes.Serve;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Tests;

using Cell = ExpandedLib.Shapes.Ops.Boxes.Cell;

/// <summary>The box editor over blocks whose golden names a layout file: the nine forming machines' files as they stand
/// in the fixtures, each opened, edited and saved in a temporary copy.</summary>
public class BoxLayoutTests : IDisposable {
  private static readonly string[] Machines =
  [
    "bellyhelve",
    "boltcutter",
    "drillingpress",
    "lathe",
    "nailcutter",
    "riveter",
    "rollingmill",
    "shaper",
    "shear",
  ];

  private readonly string root = Path.Combine(
    Path.GetTempPath(),
    "boxlayout-" + Guid.NewGuid().ToString("N")
  );

  public void Dispose() {
    try {
      Directory.Delete(root, true);
    } catch (IOException) { }
  }

  private string Mod => Path.Combine(root, "mods", "iiex");

  private string LayoutOf(string name) =>
    Path.Combine(Mod, "assets", "iiex", "layouts", "forming", name + ".json");

  private string GoldenOf(string name) =>
    Path.Combine(Mod, "tests", "goldens", name + ".json");

  private BoxProject Project(params string[] names) {
    foreach (string name in names) {
      Directory.CreateDirectory(Path.GetDirectoryName(LayoutOf(name))!);
      Directory.CreateDirectory(Path.GetDirectoryName(GoldenOf(name))!);
      File.Copy(
        FixturePath.Of($"boxlayouts/layouts/{name}.json"),
        LayoutOf(name)
      );
      File.Copy(
        FixturePath.Of($"boxlayouts/goldens/{name}.json"),
        GoldenOf(name)
      );
      int stages = (
        (JArray)JObject.Parse(File.ReadAllText(LayoutOf(name)))["stages"]!
      ).Count;
      Sheet(name, name, stages - 1, null);
    }
    return new BoxProject(root);
  }

  private void Sheet(string code, string golden, int finished, string? type) {
    string sheets = Path.Combine(Mod, "tests", "boxsheets");
    Directory.CreateDirectory(sheets);
    File.WriteAllText(
      Path.Combine(sheets, code + ".json"),
      $$"""{"code": "{{code}}", "golden": "mods/iiex/tests/goldens/{{golden}}.json", "finishedStage": {{finished}}, "type": {{(type == null ? "null" : "\"" + type + "\"")}}, "readOnly": null, "drawn": [[]], "samples": []}"""
    );
  }

  private BoxProject Reopened() => new(root);

  private static JObject Op(string uid, string face, double value) =>
    JObject.Parse(
      $$"""{"uid": "{{uid}}", "face": "{{face}}", "value": {{value}}}"""
    );

  private static (string Old, string New) Changed(string before, string after) {
    int head = 0;
    while (
      head < before.Length && head < after.Length && before[head] == after[head]
    )
      head++;
    int tail = 0;
    while (
      tail < before.Length - head
      && tail < after.Length - head
      && before[^(tail + 1)] == after[^(tail + 1)]
    )
      tail++;
    return (before[head..^tail], after[head..^tail]);
  }

  // Fails when Save rewrites the file it opened instead of putting in only what changed: the patch formats the whole
  // document, so comments and layout go and the bytes differ.
  [Fact]
  public void Opening_and_saving_each_of_the_nine_files_unchanged_leaves_their_bytes() {
    BoxProject project = Project(Machines);
    foreach (string name in Machines) {
      string before = File.ReadAllText(LayoutOf(name));
      BoxSession s = project.Open(name)!;
      Assert.False(s.Dirty);
      Assert.Equal(LayoutOf(name), s.LayoutPath);
      Assert.Equal((LayoutOf(name), 0), s.Save());
      Assert.Equal(before, File.ReadAllText(LayoutOf(name)));
    }
  }

  // Fails when a cell is read to other boxes than the file lists: the shear's first filler holds a box with a control, a
  // box with a stage and a box only the collision lists.
  [Fact]
  public void A_cell_opens_with_its_boxes_by_kind_stage_and_control() {
    BoxSession s = Project("shear").Open("shear")!;
    Cell cell = s.Doc.Cells.Single(c => (c.X, c.Y, c.Z) == (-2, 0, 0));
    Assert.Equal(
      [
        (BoxKind.Body, "nest", 0),
        (BoxKind.Body, "blades", 2),
        (BoxKind.Body, null, 0),
      ],
      cell.Boxes.Select(b => (b.Kind, b.Control, b.Stage))
    );
    Assert.True(cell.Boxes[0].Listed);
    Assert.False(cell.Boxes[1].Listed);
    Assert.Equal(["frame", "shafts", "cutter"], s.Doc.Stages);
    Assert.Equal(
      (0, 0, 0),
      (s.Doc.Cells[0].X, s.Doc.Cells[0].Y, s.Doc.Cells[0].Z)
    );
    Assert.All(s.Doc.Cells, c => Assert.True(c.Pinned));
  }

  // Fails when the patch replaces a whole cell or list for one number: the saved file differs in more than that number.
  [Fact]
  public void A_one_value_change_is_a_one_value_diff() {
    BoxProject project = Project("shear");
    File.WriteAllText(
      LayoutOf("shear"),
      File.ReadAllText(LayoutOf("shear"))
        .Replace("{\n", "{\n  // kept\n", StringComparison.Ordinal)
        .Replace("\"schema\": 1", "\"schema\":   1", StringComparison.Ordinal)
    );
    string before = File.ReadAllText(LayoutOf("shear"));
    BoxSession s = project.Open("shear")!;
    s.Apply("setFace", Op("-2,1,0/0", "y2", 9));
    Assert.True(s.Dirty);
    Assert.Equal(
      [
        [-2, 1, 0],
      ],
      s.UnsavedCells
    );
    var saved = s.Save();
    Assert.Equal(1, saved.Changed);
    string after = File.ReadAllText(LayoutOf("shear"));
    Assert.Equal(("8", "9"), Changed(before, after));
    Assert.False(s.Dirty);
    Assert.Equal((LayoutOf("shear"), 0), s.Save());
  }

  // Fails when a box of the cell is saved in one list only: a face of a control's box stands in three lists of the file.
  [Fact]
  public void A_control_boxs_face_changes_in_each_list_that_holds_it() {
    BoxProject project = Project("shear");
    string before = File.ReadAllText(LayoutOf("shear"));
    BoxSession s = project.Open("shear")!;
    s.Apply("setFace", Op("-2,0,0/0", "y2", 10));
    Assert.Equal(3, s.Save().Changed);
    string[] was = before.Split('\n');
    string[] now = File.ReadAllText(LayoutOf("shear")).Split('\n');
    Assert.Equal(was.Length, now.Length);
    Assert.Equal(
      [("9", "10"), ("9", "10"), ("9", "10")],
      was.Zip(now)
        .Where(p => p.First != p.Second)
        .Select(p => Changed(p.First, p.Second))
    );
  }

  // Fails when Save does not compare the file with the text the session read, and writes over another change.
  [Fact]
  public void Save_refuses_a_layout_file_changed_on_disk_and_writes_nothing() {
    BoxProject project = Project("shear");
    BoxSession s = project.Open("shear")!;
    s.Apply("setFace", Op("-2,1,0/0", "y2", 9));
    File.AppendAllText(LayoutOf("shear"), "\n");
    string other = File.ReadAllText(LayoutOf("shear"));
    BoxOpException e = Assert.Throws<BoxOpException>(() => s.Save());
    Assert.Equal(
      "The layout file changed on disk; reopen the machine",
      e.Message
    );
    Assert.Equal(other, File.ReadAllText(LayoutOf("shear")));
    Assert.True(s.Dirty);
  }

  // Fails when a layout file deleted since it was opened is written again.
  [Fact]
  public void Save_refuses_a_layout_file_that_is_gone() {
    BoxSession s = Project("shear").Open("shear")!;
    s.Apply("setFace", Op("-2,1,0/0", "y2", 9));
    File.Delete(LayoutOf("shear"));
    Assert.Throws<BoxOpException>(() => s.Save());
    Assert.False(File.Exists(LayoutOf("shear")));
  }

  // Fails when the writer's own hash check is gone: a byte-order mark leaves the text the session read as it was and
  // changes the file's bytes, so only the writer sees it.
  [Fact]
  public void Save_refuses_a_file_whose_bytes_changed_though_its_text_did_not() {
    BoxProject project = Project("shear");
    BoxSession s = project.Open("shear")!;
    s.Apply("setFace", Op("-2,1,0/0", "y2", 9));
    byte[] bom = [0xEF, 0xBB, 0xBF];
    File.WriteAllBytes(
      LayoutOf("shear"),
      [.. bom, .. File.ReadAllBytes(LayoutOf("shear"))]
    );
    Assert.Throws<BoxOpException>(() => s.Save());
    Assert.StartsWith("{", File.ReadAllText(LayoutOf("shear")));
    Assert.Equal(bom, File.ReadAllBytes(LayoutOf("shear"))[..3]);
    Assert.Equal((byte)'\n', File.ReadAllBytes(LayoutOf("shear"))[^1]);
    Assert.Equal(
      8,
      (
        (JArray)
          JObject.Parse(File.ReadAllText(LayoutOf("shear")))["cells"]![4]![
            "collision"
          ]![0]!["box"]!
      )[4]
        .Value<int>()
    );
  }

  // Fails when the result is not checked against the layout's rules before it is written: a box on a control the file
  // does not declare is written.
  [Fact]
  public void Save_refuses_an_invalid_layout_with_its_field_and_reason() {
    BoxProject project = Project("shear");
    string before = File.ReadAllText(LayoutOf("shear"));
    BoxSession s = project.Open("shear")!;
    s.Apply(
      "bindControl",
      JObject.Parse("""{"uid": "1,0,0/0", "id": "ghost"}""")
    );
    BoxOpException e = Assert.Throws<BoxOpException>(() => s.Save());
    Assert.Contains("control 'ghost' is not declared in controls", e.Message);
    Assert.Contains("cells[3].controls[0].id", e.Message);
    Assert.Equal(before, File.ReadAllText(LayoutOf("shear")));
    Assert.True(s.Dirty);
  }

  // Fails when an emptied cell keeps its mark after it gets a box, or a cell loses it on the way back.
  [Fact]
  public void An_emptied_cell_is_read_empty_and_leaves_the_mark_when_it_gets_a_box() {
    BoxProject project = Project("boltcutter");
    BoxSession s = project.Open("boltcutter")!;
    Cell cell = s.Doc.Cells.Single(c => (c.X, c.Y, c.Z) == (-1, 0, -1));
    Assert.True(cell.Pinned);
    Assert.Empty(cell.Boxes);
    s.Apply("fillBody", JObject.Parse("""{"cell": [-1, 0, -1]}"""));
    Assert.Equal(1, s.Save().Changed > 0 ? 1 : 0);
    JToken saved = JObject.Parse(File.ReadAllText(LayoutOf("boltcutter")))[
      "cells"
    ]!.Single(c =>
      (int)c["at"]![0]! == -1
      && (int)c["at"]![1]! == 0
      && (int)c["at"]![2]! == -1
    );
    Assert.Null(saved["emptied"]);
    Assert.True((bool)saved["pinned"]!);
    Assert.Null(saved["collision"]);
    Assert.Equal(16, (double)saved["selection"]![0]!["box"]![5]!);
    s.Apply("clearBoxes", JObject.Parse("""{"cell": [-1, 0, -1]}"""));
    s.Save();
    saved = JObject.Parse(File.ReadAllText(LayoutOf("boltcutter")))[
      "cells"
    ]!.Single(c =>
      (int)c["at"]![0]! == -1
      && (int)c["at"]![1]! == 0
      && (int)c["at"]![2]! == -1
    );
    Assert.True(saved["emptied"] != null, saved.ToString());
    Assert.True((bool)saved["emptied"]!);
    Assert.Null(saved["collision"]);
    Assert.Equal(
      File.ReadAllText(FixturePath.Of("boxlayouts/layouts/boltcutter.json")),
      File.ReadAllText(LayoutOf("boltcutter"))
    );
  }

  // Fails when a door's flag is lost on the way through the file: the shaper's door cell is saved with the flag set and
  // reads back with it.
  [Fact]
  public void A_door_keeps_its_leaves_and_takes_its_open_collides_flag() {
    BoxProject project = Project("shaper");
    BoxSession s = project.Open("shaper")!;
    Cell cell = s.Doc.Cells.First(c =>
      c.Boxes.Any(b => b.Kind == BoxKind.Door)
    );
    DocBox leaf = cell.Boxes.First(b => b.Kind == BoxKind.Door);
    Assert.False(cell.OpenCollides[leaf.Control!]);
    s.Apply(
      "setDoorFlag",
      JObject.Parse($$"""{"uid": "{{leaf.Uid}}", "openCollides": true}""")
    );
    s.Save();
    BoxSession again = project.Open("shaper")!;
    Cell back = again.Doc.Cells.First(c =>
      (c.X, c.Y, c.Z) == (cell.X, cell.Y, cell.Z)
    );
    Assert.True(back.OpenCollides[leaf.Control!]);
    Assert.Equal(
      cell.Boxes.Where(b => b.Kind == BoxKind.Door)
        .Select(b => (b.Leaf, b.Box)),
      back.Boxes.Where(b => b.Kind == BoxKind.Door).Select(b => (b.Leaf, b.Box))
    );
  }

  // Fails when the stage a box stands from is ignored: the shear's blades box is composed below its stage.
  [Fact]
  public async Task The_game_strip_composes_boxes_by_their_stage() {
    using BoxServer app = BoxServer.Start(Project("shear"), 0, null);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    async Task<int> Collisions(int stage) {
      var body = JObject.Parse(
        await c.GetStringAsync($"/api/compose/shear?stage={stage}")
      );
      return (
        (JArray)
          body["cells"]!.Single(x =>
            (int)x["at"]![0]! == -2 && (int)x["at"]![1]! == 0
          )!["collision"]!
      ).Count;
    }
    Assert.Equal(2, await Collisions(1));
    Assert.Equal(3, await Collisions(2));
    var machine = JObject.Parse(await c.GetStringAsync("/api/machine/shear"));
    Assert.Equal(
      ["frame", "shafts", "cutter"],
      machine["stageNames"]!.ToObject<string[]>()
    );
    Assert.Equal(
      2,
      (int)
        machine["controls"]!.Single(x => (string?)x["id"] == "blades")["stage"]!
    );
    Assert.Equal(LayoutOf("shear"), (string?)machine["layout"]!["file"]);
  }

  // Fails when a save is answered with a 500 or an empty error: the page shows what the 400 says.
  [Fact]
  public async Task A_refused_save_answers_400_with_the_message() {
    BoxProject project = Project("shear");
    using BoxServer app = BoxServer.Start(project, 0, null);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    var op = await c.PostAsync(
      "/api/op/shear",
      new StringContent(
        """{"op": "bindControl", "args": {"uid": "1,0,0/0", "id": "ghost"}}""",
        Encoding.UTF8
      )
    );
    Assert.True(op.IsSuccessStatusCode);
    var save = await c.PostAsync("/api/save/shear", null);
    Assert.Equal(400, (int)save.StatusCode);
    Assert.Contains(
      "ghost",
      (string)JObject.Parse(await save.Content.ReadAsStringAsync())["error"]!
    );
  }

  private const string Typed = """
    {
      "attributesByType": {
        "typed-a": {"layout": "iiex:forming/own"},
        "typed-b": {"layout": "iiex:forming/own"},
        "typed-c": {"layout": "iiex:forming/other"}
      },
      "entityBehaviors": [{"name": "ExRightClickConstructable", "properties": {"stages": [{"name": "one"}]}}]
    }
    """;

  private const string Own = """
    {"schema": 1, "stages": [{"name": "one", "elements": ["Base"]}],
     "cells": [{"at": [0, 0, 0], "pinned": true, "collision": [{"box": [0, 0, 0, 16, 8, 16]}], "selection": [{"box": [0, 0, 0, 16, 8, 16]}]}]}
    """;

  private BoxProject TypedProject(string type) {
    string forming = Path.GetDirectoryName(LayoutOf("x"))!;
    Directory.CreateDirectory(forming);
    Directory.CreateDirectory(Path.GetDirectoryName(GoldenOf("typed"))!);
    File.WriteAllText(Path.Combine(forming, "own.json"), Own);
    File.WriteAllText(Path.Combine(forming, "other.json"), Own);
    File.WriteAllText(GoldenOf("typed"), Typed);
    Sheet("typed", "typed", 0, type);
    return new BoxProject(root);
  }

  // Fails when the types that name the same file are not found, or the file of another type is listed as shared.
  [Fact]
  public async Task A_layout_per_type_opens_the_types_file_and_names_the_types_that_share_it() {
    BoxProject project = TypedProject("typed-a");
    using BoxServer app = BoxServer.Start(project, 0, null);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    var machine = JObject.Parse(await c.GetStringAsync("/api/machine/typed"));
    Assert.Equal(
      ["typed-b"],
      machine["layout"]!["sharedWith"]!.ToObject<string[]>()
    );
    Assert.Equal("typed-a", (string?)machine["layout"]!["type"]);
    Assert.EndsWith("own.json", (string?)machine["layout"]!["file"]);
    BoxSession other = TypedProject("typed-c").Open("typed")!;
    Assert.Empty(other.SharedWith);
  }

  private const string Staged = """
    {"schema": 1, "stages": [{"name": "one", "elements": ["Base"]}, {"name": "two", "elements": ["Base"]}],
     "cells": [{"at": [0, 0, 0], "pinned": true, "collision": [
       {"box": [0, 0, 0, 16, 4, 16]},
       {"box": [0, 0, 0, 16, 8, 16], "stage": "two"},
       {"box": [0, 0, 0, 16, 12, 16], "until": "two"}]}]}
    """;

  // Fails when a box that stands from a stage, or is gone at one, is composed at the other stage.
  [Fact]
  public async Task The_game_strip_leaves_out_a_box_below_its_stage_and_one_gone_by_it() {
    BoxProject project = TypedProject("typed-a");
    File.WriteAllText(
      Path.Combine(Path.GetDirectoryName(LayoutOf("x"))!, "own.json"),
      Staged
    );
    File.WriteAllText(
      GoldenOf("typed"),
      Typed.Replace(
        "[{\"name\": \"one\"}]",
        "[{\"name\": \"one\"}, {\"name\": \"two\"}]"
      )
    );
    using BoxServer app = BoxServer.Start(project, 0, null);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    async Task<string> Tops(int stage) =>
      string.Join(
        ",",
        JObject.Parse(
          await c.GetStringAsync($"/api/compose/typed?stage={stage}")
        )["cells"]!.Single()["collision"]!
          .Select(b => (int)b["box"]![4]!)
          .Order()
      );
    Assert.Equal("4,12", await Tops(0));
    Assert.Equal("4,8", await Tops(1));
  }

  // Fails when the golden is written by Save.
  [Fact]
  public void Save_leaves_the_golden_as_it_was() {
    BoxProject project = TypedProject("typed-a");
    BoxSession s = project.Open("typed")!;
    s.Apply("setFace", Op("0,0,0/0", "y2", 12));
    s.Save();
    Assert.Equal(Typed, File.ReadAllText(GoldenOf("typed")));
    Assert.Contains(
      "12",
      File.ReadAllText(
        Path.Combine(Path.GetDirectoryName(LayoutOf("x"))!, "own.json")
      )
    );
  }

  // Fails when an op leaves no draft, when Open ignores the draft, or when Save leaves it behind.
  [Fact]
  public void An_unsaved_layout_edit_survives_a_new_server_and_save_clears_its_draft() {
    BoxProject project = Project("shear");
    string before = File.ReadAllText(LayoutOf("shear"));
    BoxSession first = project.Open("shear")!;
    Assert.Null(first.DraftSince);
    first.Apply("setFace", Op("-2,1,0/0", "y2", 9));
    Assert.True(File.Exists(first.DraftPath));
    Assert.NotNull(first.DraftSince);
    Assert.Equal(before, File.ReadAllText(LayoutOf("shear")));

    BoxSession second = Reopened().Open("shear")!;
    Assert.NotSame(first, second);
    Assert.True(second.Dirty);
    Assert.Equal(
      [
        [-2, 1, 0],
      ],
      second.UnsavedCells
    );
    Assert.Equal(LayoutDoc.Snapshot(first.Doc), LayoutDoc.Snapshot(second.Doc));
    Assert.NotNull(second.DraftSince);

    second.Save();
    Assert.False(File.Exists(second.DraftPath));
    Assert.Equal(
      ("8", "9"),
      Changed(before, File.ReadAllText(LayoutOf("shear")))
    );
    Assert.False(Reopened().Open("shear")!.Dirty);
  }

  // Fails when an undo back to the saved document leaves the draft behind.
  [Fact]
  public void Undoing_a_layout_edit_drops_its_draft() {
    BoxSession s = Project("shear").Open("shear")!;
    s.Apply("setFace", Op("-2,1,0/0", "y2", 9));
    s.Apply("undo", new JObject());
    Assert.False(s.Dirty);
    Assert.False(File.Exists(s.DraftPath));
    Assert.Null(s.DraftSince);
  }

  private const string Plain = """
    {
      "schema": 1,
      "stages": [{"name": "one", "elements": ["Base"]}],
      "cells": [
        {"at":   [0,   0, 0],   "collision": [{"box": [0, 0, 0, 16, 8, 16]}], "selection": [{"box": [0, 0, 0, 16, 8, 16]}]}
      ]
    }
    """;

  // Fails when the first edit of an unpinned cell rewrites its text, or leaves it unpinned.
  [Fact]
  public void The_first_edit_of_an_unpinned_cell_changes_its_value_and_adds_the_pinned_mark() {
    BoxProject project = TypedProject("typed-a");
    string path = Path.Combine(
      Path.GetDirectoryName(LayoutOf("x"))!,
      "own.json"
    );
    File.WriteAllText(path, Plain);
    BoxSession s = project.Open("typed")!;
    Assert.False(s.Doc.Cells[0].Pinned);
    s.Apply("setFace", Op("0,0,0/0", "y2", 12));
    s.Save();
    string after = File.ReadAllText(path);
    Assert.Contains("\"at\":   [0,   0, 0],   \"collision\"", after);
    Assert.Equal(
      Plain.Replace("[0, 0, 0, 16, 8, 16]", "[0, 0, 0, 16, 12, 16]"),
      after.Replace(", \"pinned\": true", "")
    );
    Assert.True((bool)JObject.Parse(after)["cells"]![0]!["pinned"]!);
  }
}
