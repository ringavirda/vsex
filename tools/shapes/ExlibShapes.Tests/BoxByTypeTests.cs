using System;
using System.IO;
using System.Linq;
using ExpandedLib.Shapes.Ops.Boxes;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Tests;

/// <summary>Blocks whose layout and construction are held by type: the floor flask's two depths and the cast anvil's two
/// faces, their goldens and layout files copied into a temporary tree.</summary>
public class BoxByTypeTests : IDisposable {
  private static readonly (
    string Code,
    string Golden,
    string Type,
    string Layout
  )[] Types =
  [
    ("floorflask-floor", "floorflask", "*-floor-*", "floorflask-floor"),
    ("floorflask-pit", "floorflask", "*-pit-*", "floorflask-pit"),
    ("castanvil-bare", "castanvil", "*-bare", "castanvil-bare"),
    ("castanvil", "castanvil", "*", "castanvil"),
  ];

  private readonly string root = Path.Combine(
    Path.GetTempPath(),
    "boxbytype-" + Guid.NewGuid().ToString("N")
  );

  public void Dispose() {
    try {
      Directory.Delete(root, true);
    } catch (IOException) { }
  }

  private string Mod => Path.Combine(root, "mods", "iiex");

  private string LayoutOf(string name) =>
    Path.Combine(Mod, "assets", "iiex", "layouts", "casting", name + ".json");

  private string GoldenOf(string name) =>
    Path.Combine(
      Mod,
      "tests",
      "goldens",
      "iiex",
      "blocktypes",
      "casting",
      name + ".json"
    );

  private static void Copy(string from, string to) {
    Directory.CreateDirectory(to);
    foreach (string dir in Directory.EnumerateDirectories(from))
      Copy(dir, Path.Combine(to, Path.GetFileName(dir)));
    foreach (string file in Directory.EnumerateFiles(from))
      File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
  }

  private BoxProject Project() {
    Copy(FixturePath.Of("bytype/mods"), Path.Combine(root, "mods"));
    string sheets = Path.Combine(Mod, "tests", "boxsheets");
    Directory.CreateDirectory(sheets);
    foreach (var (code, golden, type, _) in Types)
      File.WriteAllText(
        Path.Combine(sheets, code + ".json"),
        $$"""{"code": "{{code}}", "golden": "mods/iiex/tests/goldens/iiex/blocktypes/casting/{{golden}}.json", "finishedStage": 0, "type": "{{type}}", "readOnly": null, "drawn": [[]], "samples": []}"""
      );
    return new BoxProject(root);
  }

  // Fails when the construction of a type is not read from entityBehaviorsByType: the flask's layouts name stage 'sand',
  // which only those rows hold, and opening stops with "not a stage of the definition".
  [Fact]
  public void Both_depths_of_the_floor_flask_open_and_save_their_files_unchanged() {
    BoxProject project = Project();
    foreach (string code in new[] { "floorflask-floor", "floorflask-pit" }) {
      string before = File.ReadAllText(LayoutOf(code));
      BoxSession s = project.Open(code)!;
      Assert.Equal(LayoutOf(code), s.LayoutPath);
      Assert.Equal(["sand"], s.Doc.Stages);
      Assert.Equal((LayoutOf(code), 0), s.Save());
      Assert.Equal(before, File.ReadAllText(LayoutOf(code)));
    }
    Assert.Equal(4, project.Open("floorflask-floor")!.Doc.Cells.Count);
    Assert.Equal(12, project.Open("floorflask-pit")!.Doc.Cells.Count);
  }

  // Fails when a type opens the other type's file or the golden's shared attributes: the anvil's two files differ in the
  // body's height.
  [Fact]
  public void Both_faces_of_the_cast_anvil_open_and_save_their_files_unchanged() {
    BoxProject project = Project();
    foreach (string code in new[] { "castanvil-bare", "castanvil" }) {
      string before = File.ReadAllText(LayoutOf(code));
      BoxSession s = project.Open(code)!;
      Assert.Equal(LayoutOf(code), s.LayoutPath);
      Assert.Empty(s.SharedWith);
      Assert.Equal((LayoutOf(code), 0), s.Save());
      Assert.Equal(before, File.ReadAllText(LayoutOf(code)));
    }
    Assert.Equal(
      11,
      project.Open("castanvil-bare")!.Doc.Cells[0].Boxes[0].Box[4]
    );
    Assert.Equal(12, project.Open("castanvil")!.Doc.Cells[0].Boxes[0].Box[4]);
  }

  // Fails when a save of a by-type block writes the other type's file, or the golden.
  [Fact]
  public void An_edit_of_one_anvil_face_saves_its_file_alone() {
    BoxProject project = Project();
    string other = File.ReadAllText(LayoutOf("castanvil"));
    string golden = File.ReadAllText(GoldenOf("castanvil"));
    string before = File.ReadAllText(LayoutOf("castanvil-bare"));
    BoxSession s = project.Open("castanvil-bare")!;
    s.Apply(
      "setFace",
      JObject.Parse("""{"uid": "0,0,0/0", "face": "y2", "value": 10}""")
    );
    Assert.Equal(LayoutOf("castanvil-bare"), s.Save().Path);
    Assert.NotEqual(before, File.ReadAllText(LayoutOf("castanvil-bare")));
    Assert.Equal(other, File.ReadAllText(LayoutOf("castanvil")));
    Assert.Equal(golden, File.ReadAllText(GoldenOf("castanvil")));
  }

  // Fails when the picture reads the stages of entityBehaviors alone (the block has none, so its drawn elements are
  // lost) or one row for both depths: the pit alone gets a second stage drawing Cap.
  [Fact]
  public void The_built_shape_of_each_depth_draws_its_own_rim() {
    Project();
    Edit(
      GoldenOf("floorflask"),
      json =>
        (
          (JArray)
            json["entityBehaviorsByType"]!["*-pit-*"]![1]!["properties"]![
              "stages"
            ]!
        ).Add(JObject.Parse("""{"name": "cap"}"""))
    );
    Edit(
      LayoutOf("floorflask-pit"),
      json =>
        ((JArray)json["stages"]!).Add(
          JObject.Parse("""{"name": "cap", "elements": ["Cap"]}""")
        )
    );
    Edit(
      Path.Combine(
        Mod,
        "assets",
        "iiex",
        "shapes",
        "casting",
        "sandcastingpitflask.json"
      ),
      json =>
        ((JArray)json["elements"]!).Add(
          JObject.Parse(
            """{"name": "Cap", "from": [0, 5, 0], "to": [16, 6, 1]}"""
          )
        )
    );
    BlockIndex index = BlockIndex.Build([root]);
    ResolvedBlock floor = index.Resolve("iiex:casting-floorflask-floor-n")!;
    ResolvedBlock pit = index.Resolve("iiex:casting-floorflask-pit-n")!;
    Assert.Equal(
      ["Bed/*", "Rim/*", "RimLow/*"],
      floor.Selective.Order(StringComparer.Ordinal)
    );
    Assert.Equal(
      ["Bed/*", "Cap/*", "Rim/*", "RimDeep/*", "RimLow/*"],
      pit.Selective.Order(StringComparer.Ordinal)
    );
  }

  private static void Edit(string path, Action<JObject> change) {
    JObject json = JObject.Parse(File.ReadAllText(path));
    change(json);
    File.WriteAllText(path, json.ToString());
  }

  // Fails when the elements of a type's stage are not checked against that type's shape: the pit's layout names RimDeep,
  // which the floor's shape lacks.
  [Fact]
  public void A_stage_element_the_types_shape_lacks_is_refused() {
    Project();
    string shape = Path.Combine(
      Mod,
      "assets",
      "iiex",
      "shapes",
      "casting",
      "sandcastingpitflask.json"
    );
    File.WriteAllText(
      shape,
      File.ReadAllText(shape)
        .Replace("\"RimDeep\"", "\"RimDeepGone\"")
        .Replace("\"RimDeepW1\"", "\"RimDeepGoneW1\"")
    );
    BlockIndex index = BlockIndex.Build([root]);
    var e = Assert.ThrowsAny<Exception>(() =>
      index.Resolve("iiex:casting-floorflask-pit-n")
    );
    Assert.Contains("RimDeep", e.Message);
    Assert.NotNull(index.Resolve("iiex:casting-floorflask-floor-n"));
  }
}
