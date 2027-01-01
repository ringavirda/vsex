using System;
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

/// <summary>The boxes of a machine with refits: what stands with each on it, and what an edit of one may change.</summary>
public sealed class BoxRefitTests : IDisposable {
  private const string Golden = """
    {"attributes": {"layout": "m:blk"},
     "entityBehaviors": [{"name": "ExRightClickConstructable", "properties": {
       "stages": [{"name": "one"}, {"name": "two"}],
       "refits": [
         {"name": "m:flue", "slot": "smoke", "stages": [{"name": "mouth"}, {"name": "hood"}]},
         {"name": "m:pipe", "slot": "smoke", "stages": [{"name": "on"}]},
         {"name": "m:cap", "slot": "top", "need": "m:flue", "stages": [{"name": "on"}]},
         {"name": "m:foot", "slot": "base", "stages": [{"name": "on"}]}]}}]}
    """;

  private const string Layout = """
    {"schema": 1,
     "controls": [],
     "stages": [
       {"name": "one", "elements": ["Base"]},
       {"name": "two", "elements": ["Roof"]},
       {"name": "m:flue/mouth", "elements": ["RoofCut"], "removes": ["Roof"]},
       {"name": "m:flue/hood", "elements": ["Hood"]},
       {"name": "m:pipe/on", "elements": ["Pipe"]},
       {"name": "m:cap/on", "elements": ["Cap"]},
       {"name": "m:foot/on", "elements": ["Foot"]}],
     "cells": [
       {"at": [0, 0, 0],
        "collision": [
          {"box": [0, 0, 0, 16, 8, 16]},
          {"box": [0, 8, 0, 16, 16, 16], "until": "m:flue/mouth"},
          {"box": [0, 8, 0, 4, 16, 16], "stage": "m:flue/hood"},
          {"box": [0, 9, 0, 2, 16, 16], "stage": "m:pipe/on"},
          {"box": [0, 0, 0, 1, 1, 1], "stage": "m:foot/on"}],
        "selection": []},
       {"at": [1, 0, 0], "collision": [{"box": [0, 0, 0, 16, 4, 16]}, {"box": [0, 4, 0, 8, 8, 16]}]}
     ]}
    """;

  private readonly string root = Path.Combine(
    Path.GetTempPath(),
    "boxrefit-" + Guid.NewGuid().ToString("N")
  );

  private string LayoutPath =>
    Path.Combine(root, "mods", "m", "assets", "m", "layouts", "blk.json");

  public BoxRefitTests() {
    string sheets = Path.Combine(root, "mods", "m", "tests", "boxsheets");
    Directory.CreateDirectory(sheets);
    Directory.CreateDirectory(Path.GetDirectoryName(LayoutPath)!);
    File.WriteAllText(
      Path.Combine(sheets, "blk.json"),
      """{"code": "blk", "golden": "mods/m/g.json", "finishedStage": 1, "readOnly": null, "drawn": [["Base/*"], ["Base/*", "Roof/*"]], "samples": []}"""
    );
    File.WriteAllText(Path.Combine(root, "mods", "m", "g.json"), Golden);
    File.WriteAllText(LayoutPath, Layout);
  }

  public void Dispose() => Directory.Delete(root, true);

  private BoxSession Open() => new BoxProject(root).Open("blk")!;

  private static Built On(BoxSession s, params string[] last) =>
    Built.Of(s.Refits, s.Sheet.FinishedStage, 1, last);

  private static string[] Standing(BoxSession s, Built built) =>
    [
      .. Compose
        .AtStage(s.Doc.Cells[0], built)
        .Boxes.Select(b => string.Join(",", b.Box)),
    ];

  private const string Floor = "0,0,0,16,8,16";
  private const string Top = "0,8,0,16,16,16";
  private const string Hood = "0,8,0,4,16,16";
  private const string Pipe = "0,9,0,2,16,16";
  private const string Foot = "0,0,0,1,1,1";

  [Fact]
  public void Each_refit_stands_with_its_own_boxes_and_takes_off_what_it_replaces() {
    BoxSession s = Open();
    Assert.Equal([Floor, Top], Standing(s, On(s)));
    Assert.Equal([Floor], Standing(s, On(s, "m:flue/mouth")));
    Assert.Equal([Floor, Hood], Standing(s, On(s, "m:flue/hood")));
    Assert.Equal([Floor, Top, Pipe], Standing(s, On(s, "m:pipe/on")));
    Assert.Equal(
      [Floor, Hood, Foot],
      Standing(s, On(s, "m:flue/hood", "m:foot/on"))
    );
  }

  [Theory]
  [InlineData("holds one refit", 1, "m:flue/hood", "m:pipe/on")]
  [InlineData("holds one refit", 1, "m:flue/hood", "m:flue/mouth")]
  [InlineData("needs m:flue complete", 1, "m:flue/mouth", "m:cap/on")]
  [InlineData("needs m:flue complete", 1, "m:cap/on")]
  [InlineData("goes on at stage 1", 0, "m:foot/on")]
  [InlineData("no refit stage", 1, "m:flue/none")]
  public void A_state_the_game_cannot_stand_in_is_refused(
    string why,
    int stage,
    params string[] last
  ) {
    BoxSession s = Open();
    var e = Assert.Throws<BoxOpException>(() =>
      Built.Of(s.Refits, 1, stage, last)
    );
    Assert.Contains(why, e.Message);
  }

  [Fact]
  public void The_machine_is_drawn_with_what_a_refit_adds_and_without_what_it_removes() {
    BoxSession s = Open();
    (string[] add, string[] drop) = On(s, "m:flue/hood", "m:cap/on").Drawn();
    Assert.Equal(["RoofCut/*", "Hood/*", "Cap/*"], add);
    Assert.Equal(["Roof"], drop);
  }

  [Fact]
  public void An_edit_of_a_refit_is_saved_to_its_boxes_and_nowhere_else() {
    BoxSession s = Open();
    string hood = s.Doc.Cells[0].Boxes.Single(b => b.Stage == 3).Uid;
    s.Apply(
      "setBox",
      new JObject { ["uid"] = hood, ["box"] = new JArray(1, 8, 0, 4, 16, 16) },
      "m:flue/hood"
    );
    s.Apply(
      "addBox",
      new JObject {
        ["cell"] = new JArray(0, 0, 0),
        ["kind"] = "collision",
        ["box"] = new JArray(12, 8, 0, 16, 16, 16),
      },
      "m:flue/mouth"
    );
    s.Save();

    JObject was = JObject.Parse(Layout),
      now = JObject.Parse(File.ReadAllText(LayoutPath));
    var list = (JArray)now["cells"]![0]!["collision"]!;
    Assert.Equal("m:flue/mouth", (string?)list[^1]["stage"]);
    Assert.Equal(12, (int)list[^1]["box"]![0]!);
    list.Last!.Remove();
    Assert.Equal(1, (int)list[2]["box"]![0]!);
    list[2]["box"]![0] = 0;
    Assert.Equal(
      was["cells"]![0]!["collision"]!.Select(Plain),
      list.Select(Plain)
    );
    Assert.True(JToken.DeepEquals(was["cells"]![1], now["cells"]![1]));
  }

  private static string Plain(JToken b) =>
    $"{string.Join(",", b["box"]!.Select(v => (int)v))} {b["stage"]} {b["until"]}";

  [Theory]
  [InlineData(0)]
  [InlineData(4)]
  public void An_edit_of_a_refit_refuses_a_box_that_is_not_its_own(int stage) {
    BoxSession s = Open();
    string uid = s.Doc.Cells[0].Boxes.First(b => b.Stage == stage).Uid;
    BoxDoc before = s.Doc;
    var e = Assert.Throws<BoxOpException>(() =>
      s.Apply("deleteBox", new JObject { ["uid"] = uid }, "m:flue/hood")
    );
    Assert.Contains("no part of m:flue", e.Message);
    Assert.Same(before, s.Doc);
    Assert.False(s.CanUndo);
  }

  // Fails when OfRefit takes the name of a base stage for a refit's.
  [Fact]
  public void An_edit_of_a_stage_no_refit_has_is_refused() {
    BoxSession s = Open();
    var e = Assert.Throws<BoxOpException>(() =>
      s.Apply("addBox", Add(0, "body", 0, 0, 0, 1, 1, 1), "two")
    );
    Assert.Contains("no refit stage two", e.Message);
  }

  [Fact]
  public void A_refit_box_in_a_cell_with_no_selection_list_leaves_the_base_its_selection() {
    BoxSession s = Open();
    s.Apply(
      "addBox",
      new JObject {
        ["cell"] = new JArray(1, 0, 0),
        ["kind"] = "collision",
        ["box"] = new JArray(8, 4, 0, 16, 8, 16),
      },
      "m:flue/hood"
    );
    DocBox selection = s
      .Doc.Cells[1]
      .Boxes.Single(b => b.Kind == BoxKind.Selection);
    Assert.Equal((0, (int?)null), (selection.Stage, selection.Until));
    Assert.Equal([0, 0, 0, 16, 8, 16], selection.Box);
    Assert.Equal(3, s.Doc.Cells[1].Boxes[^1].Stage);
  }

  private static JObject Until(DocBox b, int? until) =>
    new() { ["uid"] = b.Uid, ["until"] = until };

  // Fails when OfRefit compares a base box with its until, and when SetUntil leaves the until as it was.
  [Fact]
  public void A_base_box_is_set_gone_from_a_stage_of_the_refit_edited() {
    BoxSession s = Open();
    s.Apply("setUntil", Until(s.Doc.Cells[0].Boxes[0], 3), "m:flue/hood");
    Assert.Equal([Floor], Standing(s, On(s, "m:flue/mouth")));
    Assert.Equal([Hood], Standing(s, On(s, "m:flue/hood")));
    s.Save();
    Assert.Equal(
      "m:flue/hood",
      (string?)
        JObject.Parse(File.ReadAllText(LayoutPath))["cells"]![0]!["collision"]![
          0
        ]!["until"]
    );
    s.Apply("setUntil", Until(s.Doc.Cells[0].Boxes[0], null), "m:flue/hood");
    Assert.Equal([Floor, Hood], Standing(s, On(s, "m:flue/hood")));
  }

  // Fails when OwnUntil answers true for either side: the floor takes a stage of another refit, or the box gone from
  // the flue's is taken over by the pipe.
  [Theory]
  [InlineData(0, 4, "m:flue/hood")]
  [InlineData(1, 4, "m:pipe/on")]
  public void An_edit_of_a_refit_sets_no_box_gone_from_another(
    int box,
    int until,
    string refit
  ) {
    BoxSession s = Open();
    Assert.Throws<BoxOpException>(() =>
      s.Apply("setUntil", Until(s.Doc.Cells[0].Boxes[box], until), refit)
    );
    Assert.False(s.CanUndo);
  }

  // Fails when either bound of SetUntil is dropped.
  [Theory]
  [InlineData(3)]
  [InlineData(7)]
  public void A_box_is_gone_only_from_a_stage_after_its_own(int until) {
    BoxSession s = Open();
    DocBox hood = s.Doc.Cells[0].Boxes.Single(b => b.Stage == 3);
    var e = Assert.Throws<BoxOpException>(() =>
      s.Apply("setUntil", Until(hood, until))
    );
    Assert.Contains("cannot be gone", e.Message);
  }

  private static JObject Add(int cell, string kind, params int[] box) =>
    new() {
      ["cell"] = new JArray(cell, 0, 0),
      ["kind"] = kind,
      ["box"] = new JArray(box),
    };

  // Fails when OfRefit compares the reset cell without pinning it, or takes any reset.
  [Fact]
  public void A_reset_of_a_cell_takes_back_the_edits_of_the_refit_alone() {
    BoxSession s = Open();
    DocBox[] was = [.. s.Doc.Cells[1].Boxes];
    s.Apply("addBox", Add(1, "body", 8, 4, 0, 16, 8, 16), "m:flue/hood");
    Assert.True(s.Doc.Cells[1].Pinned);
    var cell = new JObject { ["cell"] = new JArray(1, 0, 0) };
    s.Apply("unpin", cell, "m:flue/hood");
    Assert.Equal(was, s.Doc.Cells[1].Boxes);
    Assert.False(s.Doc.Cells[1].Pinned);
    Assert.False(s.Dirty);

    s.Apply("addBox", Add(1, "body", 8, 4, 0, 16, 8, 16));
    BoxDoc edited = s.Doc;
    var e = Assert.Throws<BoxOpException>(() =>
      s.Apply("unpin", cell, "m:flue/hood")
    );
    Assert.Contains("no part of m:flue", e.Message);
    Assert.Same(edited, s.Doc);
  }

  private static string[] ParticlesOf(JToken cell) =>
    [.. (cell["particle"] ?? new JArray()).Select(Plain)];

  // Fails when Sync gives a particle box no stage or no until, when OfRefit stands the switch of a box it did not add
  // from the refit's stage, and when it refuses the op that drops such a switch.
  [Fact]
  public void A_particle_switch_stands_and_goes_with_the_box_it_copies() {
    BoxSession s = Open();
    string hood = s.Doc.Cells[0].Boxes.Single(b => b.Stage == 3).Uid;
    JObject Does(bool particles) =>
      new() {
        ["uid"] = hood,
        ["collides"] = true,
        ["selects"] = false,
        ["particles"] = particles,
      };
    s.Apply("setDoes", Does(false), "m:flue/hood");
    JObject added = Add(0, "collision", 12, 8, 0, 16, 16, 16);
    added["particles"] = true;
    s.Apply("addBox", added, "m:flue/hood");
    s.Save();
    Assert.Equal(
      [
        "0,0,0,16,8,16  ",
        "0,8,0,16,16,16  m:flue/mouth",
        "0,9,0,2,16,16 m:pipe/on ",
        "0,0,0,1,1,1 m:foot/on ",
        "12,8,0,16,16,16 m:flue/hood ",
      ],
      ParticlesOf(JObject.Parse(File.ReadAllText(LayoutPath))["cells"]![0]!)
    );

    s.Apply("setDoes", Does(true), "m:flue/hood");
    s.Save();
    Assert.Empty(
      ParticlesOf(JObject.Parse(File.ReadAllText(LayoutPath))["cells"]![0]!)
    );
  }

  // Fails when SetRole drops its test of the stage or of the until.
  [Theory]
  [InlineData(0, false)]
  [InlineData(1, true)]
  [InlineData(2, true)]
  public void Only_a_box_of_every_stage_becomes_a_door_leaf(
    int box,
    bool refused
  ) {
    BoxSession s = Open();
    var args = new JObject {
      ["uid"] = s.Doc.Cells[0].Boxes[box].Uid,
      ["kind"] = "door",
      ["control"] = "lid",
      ["leaf"] = "shut",
    };
    if (refused)
      Assert.Contains(
        "stands at every stage",
        Assert.Throws<BoxOpException>(() => s.Apply("setRole", args)).Message
      );
    else {
      s.Apply("setRole", args);
      Assert.Equal(BoxKind.Door, s.Doc.Cells[0].Boxes[box].Kind);
    }
  }

  // Fails when OfRefit drops its test of the added door leaves.
  [Fact]
  public void An_edit_of_a_refit_adds_no_door_leaf() {
    BoxSession s = Open();
    JObject leaf = Add(0, "door", 0, 0, 0, 16, 16, 2);
    leaf["control"] = "lid";
    leaf["leaf"] = "shut";
    var e = Assert.Throws<BoxOpException>(() =>
      s.Apply("addBox", leaf, "m:flue/hood")
    );
    Assert.Contains("stands at every stage", e.Message);
    Assert.False(s.CanUndo);
    s.Apply("addBox", leaf);
    Assert.Equal(BoxKind.Door, s.Doc.Cells[0].Boxes[^1].Kind);
  }

  private BoxSession OpenWithControls() {
    JObject layout = JObject.Parse(Layout);
    layout["controls"] = JArray.Parse(
      """
      [{"id": "plug", "kind": "control"},
       {"id": "top", "kind": "part", "stage": "m:flue/hood", "elements": ["Hood"]}]
      """
    );
    layout["cells"]![0]!["controls"] = JArray.Parse(
      """
      [{"id": "plug", "box": {"box": [0, 0, 0, 16, 8, 16]}},
       {"id": "top", "box": {"box": [0, 8, 0, 4, 16, 16], "stage": "m:flue/hood"}}]
      """
    );
    File.WriteAllText(LayoutPath, layout.ToString());
    return Open();
  }

  // Fails when an added box takes no control, takes the base box's, or is given one its kind or its stage has none of.
  [Theory]
  [InlineData(0, "body", "m:flue/hood", BoxKind.Body, "top")]
  [InlineData(0, "selection", "m:flue/hood", BoxKind.Control, "top")]
  [InlineData(0, "collision", "m:flue/hood", BoxKind.Collision, null)]
  [InlineData(0, "body", "m:flue/mouth", BoxKind.Body, null)]
  [InlineData(0, "body", "m:pipe/on", BoxKind.Body, null)]
  [InlineData(1, "body", "m:flue/hood", BoxKind.Body, null)]
  [InlineData(0, "body", null, BoxKind.Body, null)]
  public void An_added_box_belongs_to_the_control_of_the_refits_boxes_in_its_cell(
    int cell,
    string kind,
    string? refit,
    BoxKind becomes,
    string? control
  ) {
    BoxSession s = OpenWithControls();
    s.Apply("addBox", Add(cell, kind, 12, 8, 0, 16, 16, 16), refit);
    DocBox added = s.Doc.Cells[cell].Boxes[^1];
    Assert.Equal((becomes, control), (added.Kind, added.Control));
  }

  // Fails when the first of two controls is taken, or a named one is replaced.
  [Fact]
  public void An_added_box_keeps_the_control_it_names_and_takes_none_of_two() {
    BoxSession s = OpenWithControls();
    JObject named = Add(0, "body", 12, 8, 0, 16, 16, 16);
    named["control"] = "plug";
    s.Apply("addBox", named, "m:flue/hood");
    Assert.Equal("plug", s.Doc.Cells[0].Boxes[^1].Control);
    s.Apply("addBox", Add(0, "body", 13, 8, 0, 16, 16, 16), "m:flue/hood");
    Assert.Null(s.Doc.Cells[0].Boxes[^1].Control);
  }

  // Fails when a path added by one stage is still drawn after a later one takes it off, or stays off once added again.
  [Fact]
  public void A_later_stage_takes_off_what_an_earlier_one_of_the_refit_added() {
    var refit = new MachineRefit(
      "m:flue",
      "smoke",
      null,
      [
        new RefitStage("m:flue/a", 1, ["Roof/Cut", "Roof/Rim"], []),
        new RefitStage("m:flue/b", 2, ["Hood"], ["Roof/Cut"]),
        new RefitStage("m:flue/c", 3, ["Roof/Cut"], []),
      ]
    );
    (string[] add, string[] drop) = Built
      .Of([refit], 0, 0, ["m:flue/b"])
      .Drawn();
    Assert.Equal(["Roof/Rim/*", "Hood/*"], add);
    Assert.Equal(["Roof/Cut"], drop);
    (add, drop) = Built.Of([refit], 0, 0, ["m:flue/c"]).Drawn();
    Assert.Equal(["Roof/Rim/*", "Hood/*", "Roof/Cut/*"], add);
    Assert.Empty(drop);
  }

  // Fails when the op route drops the body's refit, or seeds while one is edited.
  [Fact]
  public async Task The_op_route_edits_the_refit_the_body_names() {
    using BoxServer app = BoxServer.Start(new BoxProject(root), 0, null);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    async Task<(int Status, JToken Body)> Op(JObject body) {
      using var content = new StringContent(body.ToString(), Encoding.UTF8);
      using HttpResponseMessage r = await c.PostAsync("/api/op/blk", content);
      return (
        (int)r.StatusCode,
        JToken.Parse(await r.Content.ReadAsStringAsync())
      );
    }
    var add = new JObject {
      ["op"] = "addBox",
      ["args"] = Add(0, "body", 12, 8, 0, 16, 16, 16),
      ["refit"] = "m:flue/hood",
    };
    var (status, body) = await Op(add);
    Assert.Equal(200, status);
    Assert.Equal(
      3,
      (int)body["document"]!["cells"]![0]!["boxes"]!.Last!["stage"]!
    );

    var remove = new JObject {
      ["op"] = "deleteBox",
      ["args"] = new JObject { ["uid"] = "0,0,0/0" },
      ["refit"] = "m:flue/hood",
    };
    (status, body) = await Op(remove);
    Assert.Equal(400, status);
    Assert.Contains("no part of m:flue", (string)body["error"]!);
    (status, body) = await Op(
      new JObject { ["op"] = "coarseSeed", ["refit"] = "m:flue/hood" }
    );
    Assert.Equal(400, status);
    Assert.Contains("not a refit", (string)body["error"]!);
    remove.Remove("refit");
    Assert.Equal(200, (await Op(remove)).Status);
  }
}
