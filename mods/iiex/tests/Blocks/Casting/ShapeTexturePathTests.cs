using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every texture a shipped iiex shape names is an asset code, read from the shape files on disk: no file path
/// from a shape editor, and no domain-less code that only the game's assets hold.</summary>
public class ShapeTexturePathTests {
  private static string Shapes =>
    Path.Combine(RepoPaths.Assets("iiex"), "shapes");

  // Fails when a shape's texture map holds an editor path such as //wsl.localhost/... or a domain-less code found
  // only under the game's textures (mutant: one editor path put back into furnace/firebox.json).
  [Fact]
  public void Shipped_shape_textures_are_asset_codes() {
    var failures = new List<string>();
    foreach (
      string file in Directory
        .EnumerateFiles(Shapes, "*.json", SearchOption.AllDirectories)
        .Order()
    )
      foreach (
        JProperty texture in (
          JObject.Parse(File.ReadAllText(file))["textures"] as JObject
          ?? new JObject()
        ).Properties()
      ) {
        string path = (string?)texture.Value ?? "";
        string shape = Path.GetRelativePath(Shapes, file);
        if (path.Contains("//") || path.Contains("wsl.localhost"))
          failures.Add($"{shape} '{texture.Name}': {path} is a file path");
        else if (!path.Contains(':') && OnlyInGame(path))
          failures.Add(
            $"{shape} '{texture.Name}': {path} resolves under game, not iiex"
          );
      }
    Assert.True(failures.Count == 0, string.Join("\n", failures));
  }

  private static bool OnlyInGame(string path) {
    string relative = Path.Combine("textures", path + ".png");
    string game = Path.Combine(VsAssemblyResolver.InstallPath ?? "", "assets");
    return !File.Exists(Path.Combine(RepoPaths.Assets("iiex"), relative))
      && new[] { "survival", "game" }.Any(origin =>
        File.Exists(Path.Combine(game, origin, relative))
      );
  }
}
