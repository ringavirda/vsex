using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using ExpandedLib.Shapes.Ops.Boxes;
using ExpandedLib.Shapes.Serve;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Tests;

public class BoxServerTests : IDisposable {
  private readonly string root = Path.Combine(
    Path.GetTempPath(),
    "boxserve-" + Guid.NewGuid().ToString("N")
  );

  public void Dispose() {
    try {
      Directory.Delete(root, true);
    } catch (IOException) { }
  }

  private const string Golden = """
    {"attributes": {"layout": "m:blk"},
     "entityBehaviors": [{"name": "ExRightClickConstructable", "properties": {"stages": [{"name": "one"}]}}]}
    """;

  private const string Layout = """
    {"schema": 1,
     "controls": [{"id": "lid", "kind": "door"}, {"id": "base", "kind": "part"}],
     "stages": [{"name": "one", "elements": ["Base"]}],
     "cells": [
       {"at": [0, 0, 0], "collision": [{"box": [0, 0, 0, 16, 16, 16]}], "selection": [{"box": [0, 0, 0, 16, 16, 16]}],
        "controls": [{"id": "base", "box": {"box": [0, 0, 0, 16, 16, 16]}}]},
       {"at": [1, 0, 0], "collision": [{"box": [0, 0, 0, 16, 16, 16]}]}
     ]}
    """;

  private string LayoutPath =>
    Path.Combine(root, "mods", "m", "assets", "m", "layouts", "blk.json");

  // A second project over the same root keeps the files the first one wrote.
  private BoxProject Project(bool layout = true, string? readOnly = null) {
    string sheets = Path.Combine(root, "mods", "m", "tests", "boxsheets");
    if (Directory.Exists(sheets))
      return new BoxProject(root);
    Directory.CreateDirectory(sheets);
    File.WriteAllText(
      Path.Combine(sheets, "blk.json"),
      $$"""{"code": "blk", "golden": "mods/m/g.json", "finishedStage": 0, "readOnly": {{(readOnly == null ? "null" : "\"" + readOnly + "\"")}}, "drawn": [["Stage0/*"]], "samples": []}"""
    );
    File.WriteAllText(
      Path.Combine(root, "mods", "m", "g.json"),
      layout ? Golden : "{\"attributes\": {}}"
    );
    Directory.CreateDirectory(Path.GetDirectoryName(LayoutPath)!);
    File.WriteAllText(LayoutPath, Layout);
    return new BoxProject(root);
  }

  private static async Task<(int Status, JToken Body)> Send(
    HttpClient c,
    HttpMethod method,
    string url,
    string? body = null
  ) {
    using var req = new HttpRequestMessage(method, url);
    if (body != null)
      req.Content = new StringContent(body, Encoding.UTF8, "application/json");
    using HttpResponseMessage r = await c.SendAsync(req);
    return (
      (int)r.StatusCode,
      JToken.Parse(await r.Content.ReadAsStringAsync())
    );
  }

  // Fails when the localhost prefix is dropped: the name resolves to an address nothing listens on or answers 404.
  [Fact]
  public async Task The_localhost_name_reaches_the_routes() {
    using BoxServer app = BoxServer.Start(Project(), 0, null);
    using var c = new HttpClient();
    using HttpResponseMessage r = await c.GetAsync(
      $"http://localhost:{new Uri(app.Url).Port}/api/machines"
    );
    Assert.Equal(200, (int)r.StatusCode);
    Assert.Equal(
      ["blk"],
      JToken.Parse(await r.Content.ReadAsStringAsync()).ToObject<string[]>()
    );
  }

  // Fails when the localhost prefix is dropped: nothing listens on [::1] and the connection is refused.
  [SkippableFact]
  public async Task The_IPv6_loopback_reaches_the_routes_by_the_localhost_name() {
    Skip.IfNot(
      Dns.GetHostAddresses("localhost").Contains(IPAddress.IPv6Loopback),
      "localhost does not resolve to [::1] on this host"
    );
    using BoxServer app = BoxServer.Start(Project(), 0, null);
    using var c = new HttpClient();
    int port = new Uri(app.Url).Port;
    using var req = new HttpRequestMessage(
      HttpMethod.Get,
      $"http://[::1]:{port}/api/machines"
    );
    req.Headers.Host = $"localhost:{port}";
    using HttpResponseMessage r = await c.SendAsync(req);
    Assert.Equal(200, (int)r.StatusCode);
    Assert.Equal(
      ["blk"],
      JToken.Parse(await r.Content.ReadAsStringAsync()).ToObject<string[]>()
    );
  }

  // Fails when a route is not wired: the status is 404 and the body has no JSON, so the parse or the status check fails.
  [Fact]
  public async Task Every_route_answers_on_a_temp_root() {
    using BoxServer app = BoxServer.Start(Project(), 0, null);
    {
      using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
      var machines = await Send(c, HttpMethod.Get, "/api/machines");
      Assert.Equal(["blk"], machines.Body.ToObject<string[]>());
      var machine = await Send(c, HttpMethod.Get, "/api/machine/blk");
      Assert.Equal(1, (int)machine.Body["stages"]!);
      Assert.False((bool)machine.Body["readOnly"]!);
      Assert.Equal(2, ((JArray)machine.Body["controls"]!).Count);
      var boxes = await Send(c, HttpMethod.Get, "/api/boxes/blk");
      Assert.Equal(
        "0,0,0/0",
        (string)boxes.Body["cells"]![0]!["boxes"]![0]!["uid"]!
      );
      var compose = await Send(
        c,
        HttpMethod.Get,
        "/api/compose/blk?stage=0&states=lid:Open"
      );
      Assert.Single((JArray)compose.Body["cells"]![0]!["selection"]!);
      Assert.Equal(["lid"], compose.Body["red"]!.ToObject<string[]>());
      var pick = await Send(
        c,
        HttpMethod.Get,
        "/api/pick/blk?ray=-1,0.5,0.5,1,0,0"
      );
      Assert.Equal("0,0,0/0", (string)pick.Body["uid"]!);
      var op = await Send(
        c,
        HttpMethod.Post,
        "/api/op/blk",
        """{"op": "setFace", "args": {"uid": "1,0,0/0", "face": "x2", "value": 8}}"""
      );
      Assert.Equal(200, op.Status);
      Assert.Equal([1, 0, 0], op.Body["changed"]!.ToObject<int[]>());
      Assert.True((bool)op.Body["document"]!["dirty"]!);
      var save = await Send(c, HttpMethod.Post, "/api/save/blk");
      Assert.True((int)save.Body["changed"]! > 0);
      Assert.True(File.Exists((string)save.Body["path"]!));
      var undo = await Send(
        c,
        HttpMethod.Post,
        "/api/op/blk",
        """{"op": "undo"}"""
      );
      Assert.True((bool)undo.Body["document"]!["dirty"]!);
    }
  }

  [Fact]
  public async Task Refusals_answer_with_a_status_and_an_error() {
    using BoxServer app = BoxServer.Start(Project(), 0, null);
    {
      using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
      var bad = await Send(
        c,
        HttpMethod.Post,
        "/api/op/blk",
        """{"op": "setFace", "args": {"uid": "1,0,0/0", "face": "x2", "value": 8.5}}"""
      );
      Assert.Equal(400, bad.Status);
      Assert.Contains("whole sixteenth", (string)bad.Body["error"]!);
      Assert.Equal(
        400,
        (await Send(c, HttpMethod.Post, "/api/op/blk", "{")).Status
      );
      Assert.Equal(
        404,
        (await Send(c, HttpMethod.Get, "/api/boxes/none")).Status
      );
      Assert.Equal(
        400,
        (await Send(c, HttpMethod.Get, "/api/pick/blk?ray=1,2")).Status
      );
      Assert.Equal(
        400,
        (
          await Send(c, HttpMethod.Get, "/api/compose/blk?states=lid:Ajar")
        ).Status
      );
    }
  }

  // Fails when the reason is dropped from the machine answer: readOnlyReason is null.
  [Fact]
  public async Task A_sheet_with_a_reason_answers_it_with_read_only() {
    using BoxServer app = BoxServer.Start(
      Project(true, "the code computes the boxes from the pile"),
      0,
      null
    );
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    var machine = (await Send(c, HttpMethod.Get, "/api/machine/blk")).Body;
    Assert.True((bool)machine["readOnly"]!);
    Assert.Equal(
      "the code computes the boxes from the pile",
      (string?)machine["readOnlyReason"]
    );
  }

  [Fact]
  public async Task A_block_with_no_layout_answers_read_only_and_refuses_ops() {
    using BoxServer app = BoxServer.Start(Project(false), 0, null);
    {
      using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
      Assert.True(
        (bool)
          (await Send(c, HttpMethod.Get, "/api/machine/blk")).Body["readOnly"]!
      );
      Assert.Equal(
        400,
        (
          await Send(
            c,
            HttpMethod.Post,
            "/api/op/blk",
            """{"op": "unpin", "args": {"cell": [0,0,0]}}"""
          )
        ).Status
      );
      Assert.Equal(
        400,
        (await Send(c, HttpMethod.Post, "/api/save/blk")).Status
      );
    }
  }

  [Fact]
  public async Task The_ui_folder_is_served_at_the_root() {
    BoxProject project = Project();
    string ui = Path.Combine(root, "ui");
    Directory.CreateDirectory(ui);
    File.WriteAllText(Path.Combine(ui, "index.html"), "<p>page</p>");
    using BoxServer app = BoxServer.Start(project, 0, ui);
    {
      using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
      Assert.Equal("<p>page</p>", await c.GetStringAsync("/"));
    }
  }

  // Fails when an op leaves no draft, when Open ignores the draft, or when Save leaves it behind.
  [Fact]
  public void An_unsaved_edit_survives_a_new_server_and_save_clears_its_draft() {
    BoxSession first = Project().Open("blk")!;
    first.Apply(
      "setFace",
      JObject.Parse(
        $$$"""{"uid": "{{{first.Doc.Cells[0].Boxes[0].Uid}}}", "face": "y2", "value": 12}"""
      )
    );
    Assert.True(File.Exists(first.DraftPath));

    BoxSession second = Project().Open("blk")!;
    Assert.True(second.Dirty);
    Assert.Equal(LayoutDoc.Snapshot(first.Doc), LayoutDoc.Snapshot(second.Doc));

    second.Save();
    Assert.False(File.Exists(second.DraftPath));
    Assert.False(Project().Open("blk")!.Dirty);
  }

  [Fact]
  public void Serve_refuses_an_option_it_does_not_take_and_a_bad_port() {
    Assert.StartsWith(
      "serve does not take --angle",
      Assert
        .Throws<UsageException>(() => ServeCommand.Run(["--angle", "1"]))
        .Message
    );
    Assert.Throws<UsageException>(() => ServeCommand.Run(["--port", "x"]));
    Assert.Throws<UsageException>(() => ServeCommand.Run(["--port"]));
  }

  private static JObject Face(BoxSession s, string face, int value) =>
    JObject.Parse(
      $$$"""{"uid": "{{{s.Doc.Cells[0].Boxes[0].Uid}}}", "face": "{{{face}}}", "value": {{{value}}}}"""
    );

  // Fails when revert goes anywhere but the saved layout, is not one undo step, or leaves the draft.
  [Fact]
  public void Revert_returns_to_the_saved_layout_as_one_undo_step_and_drops_the_draft() {
    BoxSession s = Project().Open("blk")!;
    s.Apply("setFace", Face(s, "y2", 12));
    s.Save();
    string saved = LayoutDoc.Snapshot(s.Doc);
    s.Apply("setFace", Face(s, "y2", 8));
    s.Apply("setFace", Face(s, "x2", 9));
    Assert.True(s.Dirty);
    s.Apply("revert", []);
    Assert.Equal(saved, LayoutDoc.Snapshot(s.Doc));
    Assert.False(s.Dirty);
    Assert.False(File.Exists(s.DraftPath));
    s.Apply("undo", []);
    Assert.True(s.Dirty);
    Assert.Equal(9, s.Doc.Cells[0].Boxes[0].Box[3]);
  }

  // Fails when a revert of a block never saved goes anywhere but the boxes the file was opened with.
  [Fact]
  public void Revert_with_nothing_saved_returns_to_the_file_as_opened() {
    BoxSession s = Project().Open("blk")!;
    string opened = LayoutDoc.Snapshot(s.Doc);
    s.Apply("setFace", Face(s, "y2", 12));
    s.Apply("revert", []);
    Assert.Equal(opened, LayoutDoc.Snapshot(s.Doc));
    Assert.False(s.Doc.Cells[0].Pinned);
  }

  // Fails when UnsavedCells lists every pinned cell, or draftSince moves with each op or outlives the draft.
  [Fact]
  public void Unsaved_cells_and_the_draft_time_follow_the_edits_and_the_save() {
    BoxSession s = Project().Open("blk")!;
    Assert.Empty(s.UnsavedCells);
    Assert.Null(s.DraftSince);
    s.Apply("setFace", Face(s, "y2", 12));
    Assert.Equal(
      [
        [0, 0, 0],
      ],
      s.UnsavedCells
    );
    DateTime first = s.DraftSince!.Value;
    System.Threading.Thread.Sleep(30);
    s.Apply("setFace", Face(s, "y2", 11));
    Assert.Equal(first, s.DraftSince);
    s.Save();
    s.Apply("setFace", Face(s, "y2", 10));
    Assert.Equal(
      [
        [0, 0, 0],
      ],
      s.UnsavedCells
    );
    s.Save();
    Assert.Empty(s.UnsavedCells);
    Assert.Null(s.DraftSince);
    JObject machine = BoxJson.Machine(s);
    Assert.Empty(machine["unsavedCells"]!);
    Assert.Null((string?)machine["draftSince"]);
  }

  // Fails when generated reads the cell's current boxes, or an unedited cell carries it.
  [Fact]
  public void The_document_carries_the_opened_boxes_of_an_edited_cell_as_generated() {
    BoxSession s = Project().Open("blk")!;
    double[] was = [.. s.Doc.Cells[0].Boxes[0].Box];
    s.Apply("setFace", Face(s, "y2", 12));
    JObject doc = BoxJson.Document(s);
    Assert.Equal(
      was,
      doc["cells"]![0]!["generated"]![0]!["box"]!.Select(v => (double)v)
    );
    Assert.Equal(JTokenType.Null, doc["cells"]![1]!["generated"]!.Type);
  }

  // Fails when the layout file is not watched, or the reopened session reads the old text.
  [Fact]
  public void A_clean_session_reopens_when_its_layout_file_changes() {
    BoxProject p = Project();
    BoxSession s = p.Open("blk")!;
    BoxSession other = Project().Open("blk")!;
    other.Apply("setFace", Face(other, "y2", 9));
    other.Save();
    BoxSession again = p.Open("blk")!;
    Assert.NotSame(s, again);
    Assert.Equal(LayoutDoc.Snapshot(other.Doc), LayoutDoc.Snapshot(again.Doc));
    Assert.Same(again, p.Open("blk"));
  }

  // Fails when the golden is not watched, so a rebuilt blocktype keeps showing the old tree.
  [Fact]
  public void A_clean_session_reopens_when_its_golden_changes() {
    BoxProject p = Project();
    BoxSession s = p.Open("blk")!;
    File.AppendAllText(Path.Combine(root, "mods", "m", "g.json"), "\n");
    Assert.NotSame(s, p.Open("blk"));
  }

  // Fails when a dirty session is reopened and loses its edits, or its Save is not guarded.
  [Fact]
  public void A_dirty_session_keeps_its_edits_when_the_layout_file_changes() {
    BoxProject p = Project();
    BoxSession s = p.Open("blk")!;
    BoxSession other = Project().Open("blk")!;
    other.Apply("setFace", Face(other, "y2", 9));
    other.Save();
    s.Apply("setFace", Face(s, "x2", 7));
    Assert.Same(s, p.Open("blk"));
    Assert.Throws<BoxOpException>(() => s.Save());
  }

  // A row of three: the principal between no key and one, the middle cell with none, the end cell with an inner letter
  // and a box list the box writer would rewrite.
  private const string Faced = """
    {
      "schema": 1,
      "stages": [{"name": "one", "elements": ["Base"]}],
      "cells": [
        {"at": [0, 0, 0], "attachFaces": "sn"},
        {"at": [1, 0, 0]},
        {"at": [2, 0, 0], "attachFaces": "w", "collision": []}
      ]
    }
    """;

  private BoxProject FacedProject() {
    BoxProject project = Project();
    File.WriteAllText(LayoutPath, Faced);
    return project;
  }

  private static async Task<(int Status, JToken Body)> Toggle(
    HttpClient c,
    int x,
    string face
  ) =>
    await Send(
      c,
      HttpMethod.Post,
      "/api/op/blk",
      $$$"""{"op": "toggleAttach", "args": {"cell": [{{{x}}}, 0, 0], "face": "{{{face}}}"}}"""
    );

  private static string?[] Letters(JToken document) =>
    [.. document["cells"]!.Select(c => (string?)c["attachFaces"])];

  // Fails when the file's letters are not read, or a face another cell stands against is offered.
  [Fact]
  public async Task A_cell_carries_its_letters_and_its_outer_faces() {
    using BoxServer app = BoxServer.Start(FacedProject(), 0, null);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    var boxes = await Send(c, HttpMethod.Get, "/api/boxes/blk");
    Assert.Equal(["sn", null, "w"], Letters(boxes.Body));
    Assert.Equal(
      ["nswud", "nsud", "nesud"],
      boxes.Body["cells"]!.Select(x => (string)x["outerFaces"]!)
    );
  }

  // Fails when the letters are not written, a faces edit rewrites a box list or pins the cell, the draft or the undo
  // drops them, or a cell left without a letter keeps the key.
  [Fact]
  public async Task A_face_toggle_writes_the_key_and_nothing_else() {
    using BoxServer app = BoxServer.Start(FacedProject(), 0, null);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    var on = await Toggle(c, 1, "u");
    Assert.Equal(200, on.Status);
    Assert.Equal(["sn", "u", "w"], Letters(on.Body["document"]!));
    Assert.False((bool)on.Body["document"]!["cells"]![1]!["pinned"]!);
    var both = await Toggle(c, 1, "n");
    Assert.Equal(["sn", "nu", "w"], Letters(both.Body["document"]!));
    Assert.Equal(
      ["sn", "nu", "w"],
      Project().Open("blk")!.Doc.Cells.Select(x => x.AttachFaces)
    );
    Assert.Equal(200, (await Send(c, HttpMethod.Post, "/api/save/blk")).Status);
    Assert.Equal(
      Faced.Replace(
        "{\"at\": [1, 0, 0]}",
        "{\"at\": [1, 0, 0], \"attachFaces\": \"nu\"}"
      ),
      File.ReadAllText(LayoutPath)
    );
    var undone = await Send(
      c,
      HttpMethod.Post,
      "/api/op/blk",
      """{"op": "undo"}"""
    );
    Assert.Equal(["sn", "u", "w"], Letters(undone.Body["document"]!));
    await Toggle(c, 1, "u");
    Assert.Equal(200, (await Send(c, HttpMethod.Post, "/api/save/blk")).Status);
    Assert.Equal(Faced, File.ReadAllText(LayoutPath));
  }

  // Fails when an inner face is turned on, or one already in the file survives a change of the cell's letters.
  [Fact]
  public async Task A_face_between_two_cells_is_not_taken() {
    using BoxServer app = BoxServer.Start(FacedProject(), 0, null);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    var inner = await Toggle(c, 0, "e");
    Assert.Equal(400, inner.Status);
    Assert.Contains("another cell", (string)inner.Body["error"]!);
    var bad = await Toggle(c, 0, "q");
    Assert.Equal(400, bad.Status);
    Assert.Contains("one of neswud", (string)bad.Body["error"]!);
    Assert.Equal(400, (await Toggle(c, 7, "u")).Status);
    var outer = await Toggle(c, 2, "u");
    Assert.Equal(["sn", null, "u"], Letters(outer.Body["document"]!));
    Assert.Equal(200, (await Send(c, HttpMethod.Post, "/api/save/blk")).Status);
    Assert.Equal(
      Faced.Replace("\"attachFaces\": \"w\"", "\"attachFaces\": \"u\""),
      File.ReadAllText(LayoutPath)
    );
  }

  // Fails when a cell saved for its boxes loses its letters, or unpin takes back the faces with the boxes.
  [Fact]
  public async Task A_box_edit_and_a_face_toggle_save_together() {
    using BoxServer app = BoxServer.Start(FacedProject(), 0, null);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    await Send(
      c,
      HttpMethod.Post,
      "/api/op/blk",
      """{"op": "addBox", "args": {"cell": [1, 0, 0], "kind": "selection", "box": [0, 0, 0, 8, 8, 8]}}"""
    );
    await Toggle(c, 1, "u");
    var unpinned = await Send(
      c,
      HttpMethod.Post,
      "/api/op/blk",
      """{"op": "unpin", "args": {"cell": [1, 0, 0]}}"""
    );
    Assert.Equal(["sn", "u", "w"], Letters(unpinned.Body["document"]!));
    await Send(
      c,
      HttpMethod.Post,
      "/api/op/blk",
      """{"op": "addBox", "args": {"cell": [0, 0, 0], "kind": "selection", "box": [0, 0, 0, 8, 8, 8]}}"""
    );
    await Toggle(c, 0, "u");
    Assert.Equal(200, (await Send(c, HttpMethod.Post, "/api/save/blk")).Status);
    JToken cell = JObject.Parse(File.ReadAllText(LayoutPath))["cells"]![0]!;
    Assert.Equal("nsu", (string)cell["attachFaces"]!);
    Assert.NotNull(cell["selection"]);
  }
}
