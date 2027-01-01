using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using ExpandedLib.Shapes.Core;
using ExpandedLib.Shapes.Ops.Boxes;
using ExpandedLib.Shapes.Serve;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Tests;

public class BoxMeshTests : IDisposable {
  private readonly string root = Path.Combine(
    Path.GetTempPath(),
    "boxmesh-" + Guid.NewGuid().ToString("N")
  );

  private static string Boxes =>
    Path.Combine(
      FixturePath.ToolRoot,
      "ExlibShapes.Ops.Tests",
      "fixtures",
      "boxes"
    );

  private const string Shape = """
    {"textures": {"brick": "iiex:block/brick"},
     "elements": [
      {"name": "Stage0", "from": [0,0,0], "to": [0,0,0], "children": [
        {"name": "Slab", "from": [0,0,0], "to": [16,4,8], "faces": {"up": {"texture": "#mainmaterial", "uv": [0,0,16,8]}}}]},
      {"name": "Stage1", "from": [0,0,0], "to": [0,0,0], "children": [
        {"name": "Ring", "from": [0,4,0], "to": [16,8,16], "faces": {"up": {"texture": "#brick"}}}]},
      {"name": "Stage3", "from": [0,0,0], "to": [0,0,0], "children": [
        {"name": "IronTapBrick", "from": [0,0,0], "to": [4,4,4], "faces": {"up": {"texture": "#brick"}}}]}]}
    """;

  public void Dispose() {
    try {
      Directory.Delete(root, true);
    } catch (IOException) { }
  }

  private const string DoorShape = """
    {"textures": {"brick": "iiex:block/brick"},
     "elements": [
      {"name": "Stage0", "from": [0,0,0], "to": [0,0,0], "children": [
        {"name": "Slab", "from": [0,0,0], "to": [16,4,8], "faces": {"up": {"texture": "#mainmaterial", "uv": [0,0,16,8]}}}]},
      {"name": "Stage3", "from": [0,0,0], "to": [0,0,0], "children": [
        {"name": "IronTapBrick", "from": [0,4,0], "to": [4,8,4], "faces": {"up": {"texture": "#brick"}}}]}],
     "animations": [
      {"name": "open", "code": "open", "quantityframes": 30, "onAnimationEnd": "Hold", "keyframes": [
        {"frame": 0, "elements": {"IronTapBrick": {"offsetY": 0}}},
        {"frame": 29, "elements": {"IronTapBrick": {"offsetY": 7}}}]},
      {"name": "closed", "code": "closed", "quantityframes": 30, "onAnimationEnd": "Hold", "keyframes": [
        {"frame": 0, "elements": {"IronTapBrick": {"offsetY": 0}}}]}]}
    """;

  private static string MovedShape(params string[] clips) {
    JObject shape = JObject.Parse(DoorShape);
    shape["animations"] = new JArray(
      clips.Select(c => {
        string[] part = c.Split(':');
        JObject Frame(int at, int y) =>
          new() {
            ["frame"] = at,
            ["elements"] = new JObject {
              [part[1]] = new JObject { ["offsetY"] = y },
            },
          };
        return new JObject {
          ["name"] = part[0],
          ["code"] = part[0],
          ["quantityframes"] = 30,
          ["onAnimationEnd"] = "Hold",
          ["keyframes"] = new JArray(Frame(0, 0), Frame(29, 7)),
        };
      })
    );
    return shape.ToString();
  }

  private MeshSource Source(
    out BoxProject project,
    bool door = false,
    string? shape = null
  ) {
    string iiex = Path.Combine(root, "mods", "iiex");
    string tests = Path.Combine(iiex, "tests");
    Directory.CreateDirectory(Path.Combine(tests, "boxsheets"));
    string golden = "goldens/iiex/blocktypes/furnace";
    Directory.CreateDirectory(Path.Combine(tests, golden));
    File.Copy(
      Path.Combine(Boxes, "mods/iiex/tests/boxsheets/cupolahearth.json"),
      Path.Combine(tests, "boxsheets", "cupolahearth.json")
    );
    File.Copy(
      Path.Combine(Boxes, "mods/iiex/tests", golden, "cupolahearth.json"),
      Path.Combine(tests, golden, "cupolahearth.json")
    );
    string assets = Path.Combine(iiex, "assets", "iiex");
    Directory.CreateDirectory(Path.Combine(assets, "shapes", "furnace"));
    File.WriteAllText(
      Path.Combine(assets, "shapes", "furnace", "cupolahearth.json"),
      shape ?? (door ? DoorShape : Shape)
    );
    if (door) {
      string path = Path.Combine(tests, golden, "cupolahearth.json");
      JObject g = JObject.Parse(File.ReadAllText(path));
      ((JArray)g["attributes"]!["controls"]!).Add(
        JObject.Parse(
          """{"id": "tunneldoor", "kind": "door", "alsoIds": [], "stage": 3}"""
        )
      );
      g["attributes"]!["clipActions"] = JArray.Parse(
        """[{"clip": "open", "pose": "play", "state": "open", "when": 1.0}, {"clip": "closed", "pose": "play", "state": "open", "when": 0.0}]"""
      );
      File.WriteAllText(path, g.ToString());
    }
    Directory.CreateDirectory(Path.Combine(assets, "textures", "block"));
    File.Copy(
      Path.Combine(
        FixturePath.Of("textures/repo"),
        "mods/demo/assets/demo/textures/block/thing.png"
      ),
      Path.Combine(assets, "textures", "block", "brick.png")
    );
    project = new BoxProject(root);
    string game = Path.Combine(FixturePath.Of("textures/repo"), "game");
    return new MeshSource(root, TextureRoots.From(game, root), game);
  }

  private static async Task<JToken> Get(HttpClient c, string url) =>
    JToken.Parse(await c.GetStringAsync(url));

  [Fact]
  public async Task Stage_zero_serves_only_the_stage_zero_elements() {
    MeshSource mesh = Source(out BoxProject project);
    using BoxServer app = BoxServer.Start(project, 0, null, mesh);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    JToken at0 = await Get(c, "/api/mesh/cupolahearth?stage=0");
    Assert.Equal(
      ["Stage0/Slab"],
      at0["quads"]!.Select(q => (string)q["path"]!).Distinct()
    );
    JToken at1 = await Get(c, "/api/mesh/cupolahearth?stage=1");
    Assert.Equal(
      ["Stage0/Slab", "Stage1/Ring"],
      at1["quads"]!.Select(q => (string)q["path"]!).Distinct().Order()
    );
    var bad = await c.GetAsync("/api/mesh/cupolahearth?stage=99");
    Assert.Equal(400, (int)bad.StatusCode);
  }

  private static string[] Paths(JToken mesh) =>
    [.. mesh["quads"]!.Select(q => (string)q["path"]!).Distinct().Order()];

  // Fails when the old prefix filter is restored: Hidden then drops the tap's quads.
  [Fact]
  public async Task A_control_set_hidden_draws_the_same_quads_as_shown() {
    MeshSource mesh = Source(out BoxProject project);
    using BoxServer app = BoxServer.Start(project, 0, null, mesh);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    JToken shown = await Get(c, "/api/mesh/cupolahearth?stage=3");
    Assert.Contains("Stage3/IronTapBrick", Paths(shown));
    JToken hidden = await Get(
      c,
      "/api/mesh/cupolahearth?stage=3&states=irontap:Hidden"
    );
    Assert.Equal(Paths(shown), Paths(hidden));
    Assert.Equal(shown["quads"]!.Count(), hidden["quads"]!.Count());
    Assert.Null(hidden["noElements"]);
  }

  // Fails when Open is not reported: the page then cannot say the shape has no open pose.
  [Fact]
  public async Task A_control_set_open_draws_shown_and_is_listed_as_without_an_open_pose() {
    MeshSource mesh = Source(out BoxProject project);
    using BoxServer app = BoxServer.Start(project, 0, null, mesh);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    JToken open = await Get(
      c,
      "/api/mesh/cupolahearth?stage=3&states=irontap:Open"
    );
    Assert.Contains("Stage3/IronTapBrick", Paths(open));
    Assert.Equal(["irontap"], open["noOpenPose"]!.Select(v => (string)v!));
    JToken none = await Get(c, "/api/mesh/cupolahearth?stage=3");
    Assert.Empty(none["noOpenPose"]!);
  }

  private static double[] Ys(JToken mesh, string path) =>
    [
      .. mesh["quads"]!
        .Where(q => (string)q["path"]! == path)
        .SelectMany(q => q["points"]!.Select(p => (double)p[1]!)),
    ];

  // Fails when the open pose is left out of the mesh: the brick's quads stay where Shown puts them.
  [Fact]
  public async Task A_door_control_set_open_draws_its_clips_last_frame_and_shown_does_not() {
    MeshSource mesh = Source(out BoxProject project, door: true);
    using BoxServer app = BoxServer.Start(project, 0, null, mesh);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    const string url = "/api/mesh/cupolahearth?stage=3&states=tunneldoor:";
    JToken shown = await Get(c, url + "Shown");
    JToken open = await Get(c, url + "Open");
    Assert.Equal(0.5, Ys(shown, "Stage3/IronTapBrick").Min(), 5);
    Assert.Equal(0.5 + 7.0 / 16, Ys(open, "Stage3/IronTapBrick").Min(), 5);
    Assert.Equal(Ys(shown, "Stage0/Slab"), Ys(open, "Stage0/Slab"));
    Assert.Empty(open["noOpenPose"]!);
  }

  // Fails when a door with no clip is not listed: the id is dropped from noOpenPose or the lone-door rule picks any clip.
  [Fact]
  public async Task A_door_with_no_open_clip_is_listed_as_without_an_open_pose() {
    MeshSource mesh = Source(out BoxProject project, door: true);
    string golden = Path.Combine(
      root,
      "mods/iiex/tests/goldens/iiex/blocktypes/furnace/cupolahearth.json"
    );
    JObject g = JObject.Parse(File.ReadAllText(golden));
    ((JArray)g["attributes"]!["controls"]!).Add(
      JObject.Parse(
        """{"id": "hatch", "kind": "door", "alsoIds": [], "stage": 3}"""
      )
    );
    foreach (JToken a in (JArray)g["attributes"]!["clipActions"]!)
      a["state"] = "tunneldoor";
    File.WriteAllText(golden, g.ToString());
    using BoxServer app = BoxServer.Start(project, 0, null, mesh);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    JToken open = await Get(
      c,
      "/api/mesh/cupolahearth?stage=3&states=hatch:Open,tunneldoor:Open"
    );
    Assert.Equal(["hatch"], open["noOpenPose"]!.Select(v => (string)v!));
  }

  // Fails when no clip is taken by the element it moves, when a clip not named to end in "open" or one that moves
  // another control's element is taken, or when one of two that fit is picked.
  [Theory]
  [InlineData(new[] { "cleanopen:IronTapBrick", "westopen:Slab" }, true)]
  [InlineData(new[] { "stoke:IronTapBrick", "westopen:Slab" }, false)]
  [InlineData(
    new[] { "cleanopen:IronTapBrick", "frontopen:IronTapBrick" },
    false
  )]
  public void A_door_with_no_clip_of_its_name_opens_by_the_one_that_moves_it(
    string[] clips,
    bool posed
  ) {
    MeshSource mesh = Source(out _, shape: MovedShape(clips));
    Sheet sheet = Sheet.Read(
      Path.Combine(root, "mods/iiex/tests/boxsheets/cupolahearth.json")
    );
    ControlInfo[] controls =
    [
      new(
        "stopping",
        "door",
        3,
        null,
        false,
        Elements: ["Stage3/IronTapBrick"]
      ),
      new("doorW", "door", 3, null, false, Elements: ["Stage0/Slab"]),
    ];
    JObject open = mesh.Mesh(
      sheet,
      3,
      new Dictionary<string, ControlState> { ["stopping"] = ControlState.Open },
      controls
    );
    Assert.Equal(
      posed ? 0.5 + 7.0 / 16 : 0.5,
      Ys(open, "Stage3/IronTapBrick").Min(),
      5
    );
    Assert.Equal(
      posed ? [] : ["stopping"],
      open["noOpenPose"]!.Select(v => (string)v!)
    );
  }

  [Fact]
  public void A_quad_sits_where_the_cores_world_box_puts_it_after_the_rotation() {
    MeshSource mesh = Source(out _);
    Sheet sheet = Sheet.Read(
      Path.Combine(root, "mods/iiex/tests/boxsheets/cupolahearth.json")
    );
    JObject doc = mesh.Mesh(sheet, 0);
    JToken up = doc["quads"]![0]!;
    double[][] pts =
    [
      .. up["points"]!.Select(p => p.Select(v => (double)v).ToArray()),
    ];
    Assert.Equal(0.5, pts.Min(p => p[0]), 5);
    Assert.Equal(1.0, pts.Max(p => p[0]), 5);
    Assert.Equal(0.0, pts.Min(p => p[2]), 5);
    Assert.Equal(1.0, pts.Max(p => p[2]), 5);
    Assert.All(pts, p => Assert.Equal(0.25, p[1], 5));

    Mat4d model =
      Mat4d.Translate(8, 8, 8)
      * Mat4d.RotateByXyz(0, 270, 0)
      * Mat4d.Translate(-8, -8, -8);
    Box expected = WorldBox.Of(model, new Vec3(16, 4, 8));
    Assert.Equal(expected.Lo.X / 16, pts.Min(p => p[0]), 5);
    Assert.Equal(expected.Hi.Z / 16, pts.Max(p => p[2]), 5);
    Assert.Equal([0.0, 0.0, 1.0, 0.5], up["uv"]!.Select(v => (double)v));
  }

  [Fact]
  public async Task Game_and_mod_texture_keys_both_resolve_and_the_block_textures_lie_over_the_shape() {
    MeshSource mesh = Source(out BoxProject project);
    using BoxServer app = BoxServer.Start(project, 0, null, mesh);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    JToken at1 = await Get(c, "/api/mesh/cupolahearth?stage=1");
    string[] keys =
    [
      .. at1["quads"]!.Select(q => (string)q["texture"]!).Distinct().Order(),
    ];
    Assert.Equal(
      ["game:block/metal/sheet-plain/iron5", "iiex:block/brick"],
      keys
    );
    foreach (string key in keys) {
      using HttpResponseMessage r = await c.GetAsync(
        "/api/tex/" + Uri.EscapeDataString(key)
      );
      Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
      byte[] png = await r.Content.ReadAsByteArrayAsync();
      Assert.Equal([0x89, 0x50, 0x4E, 0x47], png[..4]);
    }
    Assert.Equal(
      System.Net.HttpStatusCode.NotFound,
      (await c.GetAsync("/api/tex/mainmaterial")).StatusCode
    );
    Assert.Equal(
      System.Net.HttpStatusCode.NotFound,
      (
        await c.GetAsync(
          "/api/tex/" + Uri.EscapeDataString("../../../../etc/passwd")
        )
      ).StatusCode
    );
  }

  // Fails when the default constructor takes the texture root from a server install: game: keys then miss.
  [Fact]
  public void The_default_constructor_finds_game_textures_past_a_server_install() {
    string games = Path.Combine(root, "games");
    string server = Path.Combine(games, "1.22-server");
    string client = Path.Combine(games, "1.22");
    foreach (string dir in new[] { server, client }) {
      Directory.CreateDirectory(dir);
      File.WriteAllText(Path.Combine(dir, "VintagestoryAPI.dll"), "");
    }
    string textures = Path.Combine(client, "assets/survival/textures/block");
    Directory.CreateDirectory(textures);
    File.Copy(
      Path.Combine(
        FixturePath.Of("textures/repo"),
        "mods/demo/assets/demo/textures/block/thing.png"
      ),
      Path.Combine(textures, "plain.png")
    );
    var mesh = new MeshSource(root, server);
    Assert.Equal(
      Path.Combine(textures, "plain.png"),
      mesh.TexturePath("game:block/plain")
    );
  }

  private const string RefitShape = """
    {"textures": {"brick": "iiex:block/brick"},
     "elements": [
      {"name": "Stage0", "from": [0,0,0], "to": [0,0,0], "children": [
        {"name": "Slab", "from": [0,0,0], "to": [16,4,8], "faces": {"up": {"texture": "#brick"}}}]},
      {"name": "RollFlat", "from": [0,0,0], "to": [0,0,0], "children": [
        {"name": "Roll", "from": [0,4,0], "to": [16,6,2], "faces": {"up": {"texture": "#brick"}}}]},
      {"name": "RollGrooved", "from": [0,0,0], "to": [0,0,0], "children": [
        {"name": "Roll", "from": [0,4,4], "to": [16,6,6], "faces": {"up": {"texture": "#brick"}}}]},
      {"name": "PulleyMain", "from": [0,0,0], "to": [0,0,0], "children": [
        {"name": "Pulley", "from": [0,8,0], "to": [4,12,4], "faces": {"up": {"texture": "#brick"}}}]},
      {"name": "Belt", "from": [0,0,0], "to": [0,0,0], "children": [
        {"name": "Strap", "from": [4,8,0], "to": [8,9,4], "faces": {"up": {"texture": "#brick"}}}]}]}
    """;

  private const string Refits = """
    [{"slot": "rolls", "choices": [
       {"name": "flat", "elements": ["RollFlat/*"]},
       {"name": "grooved", "elements": ["RollGrooved/*"]}]},
     {"slot": "drive", "choices": [
       {"name": "pulleyed", "elements": ["PulleyMain/*"]},
       {"name": "belted", "elements": ["PulleyMain/*", "Belt/*"]}]}]
    """;

  /// <summary>The cupola hearth source with two refit slots: rolls (flat, grooved) and drive (pulleyed, and belted,
  /// which adds a belt to pulleyed's pulley); the finished stage draws the flat roll and the belted drive.</summary>
  private MeshSource RefitSource(out BoxProject project) {
    MeshSource mesh = Source(out project);
    File.WriteAllText(
      Path.Combine(
        root,
        "mods/iiex/assets/iiex/shapes/furnace/cupolahearth.json"
      ),
      RefitShape
    );
    string sheet = Path.Combine(
      root,
      "mods/iiex/tests/boxsheets/cupolahearth.json"
    );
    JObject o = JObject.Parse(File.ReadAllText(sheet));
    o["refits"] = JArray.Parse(Refits);
    var finished = (JArray)o["drawn"]![(int)o["finishedStage"]!]!;
    foreach (string e in new[] { "RollFlat/*", "PulleyMain/*", "Belt/*" })
      finished.Add(e);
    File.WriteAllText(sheet, o.ToString());
    return mesh;
  }

  // Fails when a chosen part is not added (grooved missing at 11), or is added below the finished stage (grooved at 3).
  [Fact]
  public async Task A_fitted_choice_draws_its_own_parts_at_the_finished_stage_only() {
    MeshSource mesh = RefitSource(out BoxProject project);
    using BoxServer app = BoxServer.Start(project, 0, null, mesh);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    string[] at11 = Paths(
      await Get(c, "/api/mesh/cupolahearth?stage=11&fitted=rolls:grooved")
    );
    Assert.Contains("RollGrooved/Roll", at11);
    Assert.DoesNotContain("RollFlat/Roll", at11);
    string[] at3 = Paths(
      await Get(c, "/api/mesh/cupolahearth?stage=3&fitted=rolls:grooved")
    );
    Assert.DoesNotContain("RollGrooved/Roll", at3);
  }

  // Fails when a slot's other parts are not left out: none then still draws the flat roll the stage draws.
  [Fact]
  public async Task A_slot_fitted_none_draws_none_of_its_parts() {
    MeshSource mesh = RefitSource(out BoxProject project);
    using BoxServer app = BoxServer.Start(project, 0, null, mesh);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    Assert.Contains(
      "RollFlat/Roll",
      Paths(await Get(c, "/api/mesh/cupolahearth?stage=11"))
    );
    string[] none = Paths(
      await Get(c, "/api/mesh/cupolahearth?stage=11&fitted=rolls:none")
    );
    Assert.DoesNotContain("RollFlat/Roll", none);
    Assert.DoesNotContain("RollGrooved/Roll", none);
    Assert.Contains("Stage0/Slab", none);
  }

  // Fails when all is not taken as every choice: the slot then draws nothing.
  [Fact]
  public async Task A_slot_fitted_all_draws_every_part_at_once() {
    MeshSource mesh = RefitSource(out BoxProject project);
    using BoxServer app = BoxServer.Start(project, 0, null, mesh);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    string[] all = Paths(
      await Get(c, "/api/mesh/cupolahearth?stage=11&fitted=rolls:all")
    );
    Assert.Contains("RollFlat/Roll", all);
    Assert.Contains("RollGrooved/Roll", all);
  }

  // Fails when a path the chosen part shares with a dropped one is dropped: pulleyed then loses its pulley to belted.
  [Fact]
  public async Task A_choice_keeps_a_path_another_choice_of_its_slot_shares() {
    MeshSource mesh = RefitSource(out BoxProject project);
    using BoxServer app = BoxServer.Start(project, 0, null, mesh);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    string[] pulleyed = Paths(
      await Get(c, "/api/mesh/cupolahearth?stage=11&fitted=drive:pulleyed")
    );
    Assert.Contains("PulleyMain/Pulley", pulleyed);
    Assert.DoesNotContain("Belt/Strap", pulleyed);
  }

  // Each answer fails under its own guard: a slot the sheet has not, a choice the slot has not, a pair without its
  // colon.
  [Theory]
  [InlineData("nope:flat")]
  [InlineData("rolls:square")]
  [InlineData("rolls")]
  public async Task A_fitted_the_sheet_cannot_draw_is_a_bad_request(
    string fitted
  ) {
    MeshSource mesh = RefitSource(out BoxProject project);
    using BoxServer app = BoxServer.Start(project, 0, null, mesh);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    using HttpResponseMessage r = await c.GetAsync(
      "/api/mesh/cupolahearth?stage=11&fitted=" + fitted
    );
    Assert.Equal(400, (int)r.StatusCode);
  }

  // Fails when drawn picks the choice with fewer patterns: the drive then reads pulleyed where the stage draws the belt.
  [Fact]
  public async Task The_machine_lists_each_slot_with_its_choices_and_the_one_drawn() {
    MeshSource mesh = RefitSource(out BoxProject project);
    using BoxServer app = BoxServer.Start(project, 0, null, mesh);
    using var c = new HttpClient { BaseAddress = new Uri(app.Url) };
    JToken refits = (await Get(c, "/api/machine/cupolahearth"))["refits"]!;
    Assert.Equal(
      ["rolls:flat,grooved:flat", "drive:pulleyed,belted:belted"],
      refits.Select(r =>
        $"{r["slot"]}:{string.Join(",", r["choices"]!.Select(v => (string)v!))}:{r["drawn"]}"
      )
    );
  }
}
