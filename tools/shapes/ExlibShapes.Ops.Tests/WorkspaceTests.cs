using System;
using System.IO;
using System.Linq;
using ExpandedLib.Shapes.Core;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests;

public class WorkspaceTests : IDisposable {
  private readonly string w = Path.Combine(
    Path.GetTempPath(),
    "shapetool-ws-" + Guid.NewGuid().ToString("N")
  );

  public void Dispose() {
    try {
      Directory.Delete(w, true);
    } catch (IOException) { }
  }

  private string Put(string rel, string text) {
    string path = Path.Combine(w, rel);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, text);
    return path;
  }

  [Fact]
  public void RootOf_is_the_nearest_ancestor_that_holds_mods() {
    Directory.CreateDirectory(Path.Combine(w, "tree", "mods"));
    string drawing = Put("tree/drafts/lathe/x.json", "{}");
    Assert.Equal(Path.Combine(w, "tree"), BlockDrawings.RootOf(drawing));
  }

  [Fact]
  public void RootOf_is_the_nearest_ancestor_that_holds_git() {
    Put("tree/.git", "gitdir: elsewhere");
    string drawing = Put("tree/drafts/x.json", "{}");
    Assert.Equal(Path.Combine(w, "tree"), BlockDrawings.RootOf(drawing));
  }

  [Fact]
  public void RootOf_is_the_drawings_folder_with_no_tree_above_it() {
    string drawing = Put("drafts/x.json", "{}");
    Assert.Equal(Path.Combine(w, "drafts"), BlockDrawings.RootOf(drawing));
  }

  [Fact]
  public void Find_lists_drawings_anywhere_under_the_root() {
    Directory.CreateDirectory(Path.Combine(w, "mods"));
    string drawing = Put("drafts/x.json", "{}");
    string sketch = Put("elsewhere/x-sketch.json", "{}");
    string shipped = Put("mods/m/assets/m/shapes/x/x.json", "{}");
    var found = BlockDrawings.Find(drawing, BlockDrawings.RootOf(drawing));
    Assert.Contains(found, d => d.Kind == "sketch" && d.Path == sketch);
    Assert.Contains(found, d => d.Kind == "shipped" && d.Path == shipped);
  }

  [Theory]
  [InlineData(".game")]
  [InlineData(".dotnet")]
  [InlineData(".compat")]
  [InlineData(".exmod")]
  public void Find_skips_the_installs_and_the_tools_state(string folder) {
    string drawing = Put("drafts/x.json", "{}");
    Put(folder + "/copy/x.json", "{}");
    Assert.Equal([drawing], BlockDrawings.Find(drawing, w).Select(d => d.Path));
  }

  [Fact]
  public void LoadSettings_finds_shapetool_json_above_the_start_folder() {
    Put(
      "tree/shapetool.json",
      """{"steps": {}, "textures": {}, "roles": {}, "stations": {}, "lint": "structural"}"""
    );
    string start = Path.Combine(w, "tree", "a", "b");
    Directory.CreateDirectory(start);
    Assert.Equal(
      "structural",
      Ops.Workspace.LoadSettings(null, start).LintProfile
    );
  }

  [Fact]
  public void The_iiex_settings_load_with_the_keys_no_generator_reads() {
    string path = IiexSettings();
    string[] keys =
    [
      "gateDepth",
      "tap",
      "tap2",
      "tapDepth",
      "pieceZ",
      "closedTap",
      "closedTapDepth",
      "copeBars",
    ];
    var stations = (JObject)JObject.Parse(File.ReadAllText(path))["stations"]!;
    Assert.All(
      keys,
      k => Assert.Contains(stations.Properties(), s => s.Value[k] != null)
    );
    Assert.Equal(
      stations.Properties().Select(s => s.Name),
      Settings.ReadFile(path).Stations.Keys
    );
  }

  private static string IiexSettings() {
    for (
      DirectoryInfo? dir = new(AppContext.BaseDirectory);
      dir != null;
      dir = dir.Parent
    )
      if (File.Exists(Path.Combine(dir.FullName, "exmod.json")))
        return Path.Combine(dir.FullName, "mods", "iiex", "shapetool.json");
    throw new DirectoryNotFoundException("no exmod.json above the test binary");
  }
}
