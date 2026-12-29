using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;
using CoreMat = ExpandedLib.Shapes.Core.Mat4d;

namespace ExpandedLib.Shapes.Tests;

/// <summary>Checks Core's reader and engine against the game's own classes on every shape of the
/// shipped shapes of iiex and the wiki drawings: the same element trees, the same enabled faces and textures, and world
/// matrices within <see cref="Tolerance"/>. The only project with the game dll, so the only place
/// the game's <see cref="ShapeElement.GetLocalTransformMatrix"/> can be the reference.</summary>
public class CoreOracleTests(ITestOutputHelper output) {
  private const double Tolerance = 1e-5;

  private static List<string> ShapeFiles(string root, bool shapesOnly) =>
    [
      .. Directory
        .EnumerateFiles(root, "*.json", SearchOption.AllDirectories)
        .Where(f => !shapesOnly || f.Replace('\\', '/').Contains("/shapes/")),
    ];

  /// <summary>True when <paramref name="json"/> is a top-level object carrying an
  /// <c>elements</c> array. Throws <see cref="JsonException"/> when the text does not parse.</summary>
  internal static bool IsShapeJson(string json) =>
    JToken.Parse(json) is JObject o && o["elements"] is JArray;

  [Fact]
  public void A_stage_list_is_not_a_shape_and_a_minimal_shape_is() {
    Assert.False(IsShapeJson("""{"stages": [{"name": "a"}]}"""));
    Assert.False(IsShapeJson("""[{"elements": []}]"""));
    Assert.True(
      IsShapeJson(
        """{"elements": [{"name": "a", "from": [0,0,0], "to": [1,1,1]}]}"""
      )
    );
  }

  /// <summary>Gives each element of <paramref name="elements"/> that lacks <c>from</c> or
  /// <c>to</c> a zero one, as Core reads it, and returns their paths under
  /// <paramref name="where"/>. The game throws on such an element.</summary>
  private static List<string> FillBare(ShapeElement[] elements, string where) {
    var bare = new List<string>();
    foreach (ShapeElement e in elements) {
      string at = $"{where}/{e.Name}";
      if (e.From == null || e.To == null)
        bare.Add(at);
      e.From ??= [0, 0, 0];
      e.To ??= [0, 0, 0];
      bare.AddRange(FillBare(e.Children ?? [], at));
    }
    return bare;
  }

  /// <summary>Compares one shape file, adding one line naming it to <paramref name="mismatches"/>
  /// when the two disagree or either throws. An element without <c>from</c> or <c>to</c> is such
  /// a line in a <paramref name="shipped"/> shape; in a wiki drawing it is compared as zero
  /// and named in <paramref name="drafts"/>.</summary>
  private static void CompareFile(
    string file,
    Shape game,
    bool shipped,
    List<string> mismatches,
    List<string> drafts
  ) {
    try {
      List<string> bare = FillBare(game.Elements, "");
      if (bare.Count > 0) {
        string line =
          $"{file}: {bare[0]} has no from or to (+{bare.Count - 1} more)";
        if (shipped) {
          mismatches.Add(line);
          return;
        }
        drafts.Add(line);
      }
      var found = new List<string>();
      Compare(
        game.Elements,
        Core.Reader.ReadFile(file).Elements,
        Mat4f.Create(),
        CoreMat.Identity,
        "",
        found
      );
      if (found.Count > 0)
        mismatches.Add($"{file}: {found[0]} (+{found.Count - 1} more)");
    } catch (Exception e) {
      mismatches.Add($"{file}: {e.GetType().Name}: {e.Message}");
    }
  }

  [Fact]
  public void A_bare_element_fails_a_shipped_shape_and_is_noted_in_a_drawing() {
    string file = Path.GetTempFileName();
    File.WriteAllText(
      file,
      """{"elements": [{"name": "g", "children": [{"name": "a", "from": [0,0,0], "to": [1,1,1]}]}]}"""
    );
    Shape Read() =>
      JsonConvert.DeserializeObject<Shape>(File.ReadAllText(file))!;
    var mismatches = new List<string>();
    var drafts = new List<string>();

    CompareFile(file, Read(), shipped: true, mismatches, drafts);
    Assert.Equal([$"{file}: /g has no from or to (+0 more)"], mismatches);
    Assert.Empty(drafts);

    mismatches.Clear();
    CompareFile(file, Read(), shipped: false, mismatches, drafts);
    Assert.Empty(mismatches);
    Assert.Equal([$"{file}: /g has no from or to (+0 more)"], drafts);
    File.Delete(file);
  }

  [Fact]
  public void A_file_that_throws_is_named() {
    string file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    var mismatches = new List<string>();

    CompareFile(
      file,
      new Shape { Elements = [] },
      shipped: true,
      mismatches,
      []
    );

    Assert.StartsWith(
      $"{file}: FileNotFoundException",
      Assert.Single(mismatches)
    );
  }

  [Fact]
  public void Core_agrees_with_the_game_on_every_shape() {
    List<string> shipped = ShapeFiles(FixturePath.Tree("mods/iiex"), true);
    List<string> drawn = ShapeFiles(FixturePath.Tree("wiki/drawings"), false);
    Assert.NotEmpty(shipped);
    Assert.NotEmpty(drawn);
    int compared = 0;
    int skipped = 0;
    var mismatches = new List<string>();
    var drafts = new List<string>();
    foreach (string file in shipped.Concat(drawn)) {
      Shape? game;
      try {
        string text = File.ReadAllText(file);
        if (!IsShapeJson(text)) {
          skipped++;
          continue;
        }
        game = JsonConvert.DeserializeObject<Shape>(text);
      } catch (JsonException) {
        skipped++;
        continue;
      }
      if (game?.Elements == null)
        continue;
      compared++;
      CompareFile(file, game, shipped.Contains(file), mismatches, drafts);
    }
    output.WriteLine(
      $"shapes compared {compared}, skipped {skipped}, mismatches {mismatches.Count}"
    );
    foreach (string d in drafts)
      output.WriteLine(d);
    foreach (string m in mismatches.Take(20))
      output.WriteLine(m);
    Assert.True(compared > 1000, $"only {compared} shapes compared");
    Assert.Empty(mismatches);
  }

  private static void Compare(
    ShapeElement[] game,
    List<Core.Element> core,
    float[] gameParent,
    CoreMat coreParent,
    string where,
    List<string> found
  ) {
    if (game.Length != core.Count) {
      found.Add($"{where}: {game.Length} elements, core {core.Count}");
      return;
    }
    for (int i = 0; i < game.Length; i++) {
      ShapeElement g = game[i];
      Core.Element c = core[i];
      string at = $"{where}/{g.Name}";
      if (g.Name != c.Name)
        found.Add($"{at}: core name {c.Name}");
      if (!Same(g.From, c.From) || !Same(g.To, c.To))
        found.Add($"{at}: from/to differ");
      if (g.RotationOrigin == null != (c.RotationOrigin == null))
        found.Add($"{at}: rotationOrigin presence differs");
      if (Faces(g) != Faces(c))
        found.Add($"{at}: faces {Faces(g)} against {Faces(c)}");

      float[] gm = Mat4f.Create();
      Mat4f.Mul(gm, gameParent, g.GetLocalTransformMatrix(0));
      CoreMat cm = coreParent * Core.Engine.Local(c);
      double worst = 0;
      for (int r = 0; r < 4; r++)
        for (int col = 0; col < 4; col++)
          worst = Math.Max(
            worst,
            Math.Abs(gm[col * 4 + r] - cm[r, col] / (col == 3 && r < 3 ? 16 : 1))
          );
      if (worst > Tolerance)
        found.Add($"{at}: world matrix off by {worst:G3}");

      Compare(g.Children ?? [], c.Children, gm, cm, at, found);
    }
  }

  private static bool Same(double[]? a, double[]? b) =>
    (a ?? [0, 0, 0]).Zip(b ?? [0, 0, 0]).All(p => p.First == p.Second);

  private static string Faces(ShapeElement g) =>
    string.Join(
      ",",
      (g.FacesResolved ?? [])
        .Select((f, i) => f == null ? null : $"{i}:{f.Texture}")
        .Where(s => s != null)
    );

  private static string Faces(Core.Element c) {
    string[] order = ["north", "east", "south", "west", "up", "down"];
    return string.Join(
      ",",
      Core.Engine.FaceQuads(c, "", CoreMat.Identity)
        .Select(q => (Array.IndexOf(order, q.Face), q.Texture))
        .OrderBy(p => p.Item1)
        .Select(p => $"{p.Item1}:{p.Texture}")
    );
  }
}
