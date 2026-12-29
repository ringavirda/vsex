using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every casting filling keeps its sand inside the frame of its flask's base filling; a core, which stands
/// in a print past the face, is left out.</summary>
public class CastingFillingFrameTests {
  // Voxels; the pattern fillings sag up to 0.2 under the frame, the fillings fixed here were off by 1 or more.
  private const float Tolerance = 0.25f;

  private static string Casting() =>
    Path.Combine(RepoPaths.Assets("iiex"), "shapes", "casting");

  // Elements turned about any axis, and their children, are left out: their box is not the placed one.
  private static (float[] Lo, float[] Hi) Bounds(string file) {
    float[] lo = [float.MaxValue, float.MaxValue, float.MaxValue];
    float[] hi = [float.MinValue, float.MinValue, float.MinValue];
    Walk(
      (JArray)JObject.Parse(File.ReadAllText(file))["elements"]!,
      [0f, 0f, 0f],
      false
    );
    return (lo, hi);

    void Walk(JArray level, float[] origin, bool turned) {
      foreach (JObject element in level.Cast<JObject>()) {
        if (Regex.IsMatch((string)element["name"]!, "^Core[0-9]+$"))
          continue;
        float[] from = Point(element["from"]);
        float[] to = Point(element["to"]);
        float[] placed = [.. origin.Select((o, i) => o + from[i])];
        bool turnedHere =
          turned
          || new[] { "rotationX", "rotationY", "rotationZ" }.Any(a =>
            (float?)element[a] is not (null or 0f)
          );
        if (
          !turnedHere
          && element["faces"] is JObject { HasValues: true }
          && !from.SequenceEqual(to)
        )
          for (int i = 0; i < 3; i++) {
            lo[i] = System.Math.Min(lo[i], placed[i]);
            hi[i] = System.Math.Max(hi[i], origin[i] + to[i]);
          }
        if (element["children"] is JArray children)
          Walk(children, placed, turnedHere);
      }
    }
  }

  private static float[] Point(JToken? token) =>
    token is JArray a ? [.. a.Select(v => (float)v)] : [0f, 0f, 0f];

  public static TheoryData<string> Fillings() {
    var data = new TheoryData<string>();
    foreach (
      string file in Directory
        .GetFiles(Casting(), "*-filling-*.json")
        .Select(Path.GetFileName)
        .Order()!
    )
      data.Add(file!);
    return data;
  }

  // Fails when a filling's solid elements, each child placed relative to its parent, leave its flask's base frame by
  // more than the pattern's own sag: a child shifted along with its parent sinks the sand below the flask.
  [Theory]
  [MemberData(nameof(Fillings))]
  public void Filling_lies_inside_its_flasks_frame(string name) {
    string flask = Regex.Match(name, "^[a-z]+flask").Value;
    (float[] frameLo, float[] frameHi) = Bounds(
      Path.Combine(Casting(), $"{flask}-filling-base.json")
    );
    (float[] lo, float[] hi) = Bounds(Path.Combine(Casting(), name));

    for (int i = 0; i < 3; i++) {
      Assert.True(
        lo[i] >= frameLo[i] - Tolerance && hi[i] <= frameHi[i] + Tolerance,
        $"{name} axis {i} runs {lo[i]} to {hi[i]}, outside the frame {frameLo[i]} to {frameHi[i]}"
      );
    }
  }
}
