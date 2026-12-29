using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A face a shape leaves out is covered by another part: at rest and at the end pose of every clip, with
/// rotated parts turned about their origins.</summary>
public class FaceCoverGuards {
  // Voxels.
  private const float Probe = 0.02f;
  private const float Edge = 1e-3f;
  private const float MinArea = 1f;

  private static readonly string[] Shapes =
  [
    "forming/shaper",
    "forming/drillingpress",
    "item/cast-shaper-table",
  ];

  // Face keys by axis, low side then high side, as the shape format names them.
  private static readonly string[][] Keys =
  [
    ["west", "east"],
    ["down", "up"],
    ["north", "south"],
  ];

  internal sealed record Part(
    string Name,
    float[] Lo,
    float[] Hi,
    float[] Place,
    float[] Back,
    JToken Faces
  );

  private static float[] Floats(JToken? array, float fill = 0f) =>
    array is JArray a ? [.. a.Select(v => (float)v)] : [fill, fill, fill];

  private static float Of(JToken element, string key) =>
    (float?)element[key] ?? 0f;

  /// <summary>The parts of a shape with faces, posed by the clip.</summary>
  /// <param name="keep">Takes an element's path from the top of the tree, names joined with <c>/</c>; null keeps
  /// every element. A dropped element still places its children.</param>
  internal static List<Part> Pose(
    JObject shape,
    Dictionary<string, (float[] Offset, float[] Turn)> clip,
    Func<string, bool>? keep = null
  ) {
    var parts = new List<Part>();
    Walk((JArray)shape["elements"]!, Mat4f.Create(), [0f, 0f, 0f], "");
    return parts;

    void Walk(JArray elements, float[] parent, float[] within, string above) {
      foreach (JToken element in elements) {
        string name = (string)element["name"]!;
        string path = above.Length == 0 ? name : above + "/" + name;
        float[] from = Floats(element["from"]);
        float[] to = Floats(element["to"]);
        float[] origin = Floats(element["rotationOrigin"]);
        (float[] offset, float[] turn) = clip.GetValueOrDefault(
          name,
          ([0f, 0f, 0f], [0f, 0f, 0f])
        );
        float[] at =
        [
          .. Enumerable.Range(0, 3).Select(i => origin[i] + within[i]),
        ];
        float[] place = (float[])parent.Clone();
        Mat4f.Translate(place, place, offset[0], offset[1], offset[2]);
        Mat4f.Translate(place, place, at[0], at[1], at[2]);
        Mat4f.RotateX(
          place,
          place,
          (Of(element, "rotationX") + turn[0]) * GameMath.DEG2RAD
        );
        Mat4f.RotateY(
          place,
          place,
          (Of(element, "rotationY") + turn[1]) * GameMath.DEG2RAD
        );
        Mat4f.RotateZ(
          place,
          place,
          (Of(element, "rotationZ") + turn[2]) * GameMath.DEG2RAD
        );
        Mat4f.Translate(place, place, -at[0], -at[1], -at[2]);
        if (
          element["faces"] is JObject { HasValues: true } faces
          && (keep == null || keep(path))
        )
          parts.Add(
            new Part(
              name,
              [.. Enumerable.Range(0, 3).Select(i => from[i] + within[i])],
              [.. Enumerable.Range(0, 3).Select(i => to[i] + within[i])],
              place,
              Mat4f.Invert(Mat4f.Create(), place),
              faces
            )
          );
        if (element["children"] is JArray children)
          Walk(
            children,
            place,
            [.. Enumerable.Range(0, 3).Select(i => from[i] + within[i])],
            path
          );
      }
    }
  }

  internal static bool Inside(Part part, float[] world) {
    float[] local = Mat4f.MulWithVec4(
      part.Back,
      world[0],
      world[1],
      world[2],
      1f
    );
    for (int i = 0; i < 3; i++)
      if (local[i] < part.Lo[i] - Edge || local[i] > part.Hi[i] + Edge)
        return false;
    return true;
  }

  /// <summary>The faces a shape leaves out with nothing in front of them.</summary>
  /// <param name="shape">The parsed shape file.</param>
  /// <param name="clip">Offset and turn in degrees of each named element, empty for rest.</param>
  /// <returns>One <c>Element face</c> line per bare face of one voxel square or more.</returns>
  public static List<string> Uncovered(
    JObject shape,
    Dictionary<string, (float[] Offset, float[] Turn)> clip
  ) {
    List<Part> parts = Premise
      .NotEmpty(Pose(shape, clip), "parts with faces")
      .ToList();
    var bare = new List<string>();
    foreach (Part part in parts)
      for (int axis = 0; axis < 3; axis++)
        for (int side = 0; side < 2; side++) {
          if (part.Faces[Keys[axis][side]] is not null)
            continue;
          int u = (axis + 1) % 3;
          int v = (axis + 2) % 3;
          float width = part.Hi[u] - part.Lo[u];
          float height = part.Hi[v] - part.Lo[v];
          if (width * height < MinArea)
            continue;
          var samples = new List<float[]>();
          int cols = Math.Max(2, (int)Math.Ceiling(width / 2f) + 1);
          int rows = Math.Max(2, (int)Math.Ceiling(height / 2f) + 1);
          for (int c = 0; c < cols; c++)
            for (int r = 0; r < rows; r++) {
              float[] local = new float[3];
              local[axis] =
                side == 0 ? part.Lo[axis] - Probe : part.Hi[axis] + Probe;
              local[u] = part.Lo[u] + width * (0.02f + 0.96f * c / (cols - 1));
              local[v] = part.Lo[v] + height * (0.02f + 0.96f * r / (rows - 1));
              samples.Add([
                .. Mat4f
              .MulWithVec4(part.Place, local[0], local[1], local[2], 1f)
              .Take(3),
          ]);
            }
          if (
            samples.Any(s =>
              !parts.Any(other =>
                !ReferenceEquals(other, part) && Inside(other, s)
              )
            )
          )
            bare.Add($"{part.Name} {Keys[axis][side]}");
        }
    return bare;
  }

  private static Dictionary<string, (float[] Offset, float[] Turn)> EndOf(
    JToken animation
  ) {
    var end = new Dictionary<string, (float[], float[])>();
    foreach (
      JToken key in animation["keyframes"]!.OrderBy(k => (int)k["frame"]!)
    )
      foreach (JProperty named in key["elements"]!.OfType<JProperty>())
        end[named.Name] = (
          [
            Of(named.Value, "offsetX"),
          Of(named.Value, "offsetY"),
          Of(named.Value, "offsetZ"),
        ],
          [
            Of(named.Value, "rotationX"),
          Of(named.Value, "rotationY"),
          Of(named.Value, "rotationZ"),
        ]
        );
    return end;
  }

  private static JObject Load(string shape) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes", shape + ".json")
      )
    );

  // Fails when a bare face goes unreported (mutant: Uncovered returns an empty list).
  [Fact]
  [PlantedDefect(typeof(FaceCoverGuards), nameof(Uncovered))]
  public void A_face_left_out_with_nothing_in_front_is_reported() {
    JObject Cube(string name, int x, string[] keys) =>
      new() {
        ["name"] = name,
        ["from"] = new JArray(x, 0, 0),
        ["to"] = new JArray(x + 4, 4, 4),
        ["faces"] = new JObject(
          keys.Select(k => new JProperty(k, new JObject()))
        ),
      };
    string[] all = [.. Keys.SelectMany(k => k)];
    string[] noNorth = [.. all.Where(k => k != "north")];
    JObject alone = new() { ["elements"] = new JArray(Cube("A", 0, noNorth)) };
    JObject shut = new() {
      ["elements"] = new JArray(
        Cube("A", 0, noNorth),
        new JObject {
          ["name"] = "B",
          ["from"] = new JArray(-1, -1, -2),
          ["to"] = new JArray(5, 5, 0),
          ["faces"] = new JObject(
            all.Select(k => new JProperty(k, new JObject()))
          ),
        }
      ),
    };

    Assert.Equal(["A north"], Uncovered(alone, []));
    Assert.DoesNotContain("A north", Uncovered(shut, []));
  }

  // Fails when a face is left out with nothing in front of it at rest (mutant: the north face of AsideTableBack in
  // shapes/forming/shaper.json removed).
  [Theory]
  [InlineData("forming/shaper")]
  [InlineData("forming/drillingpress")]
  [InlineData("item/cast-shaper-table")]
  public void A_face_left_out_is_covered_at_rest(string shape) {
    List<string> bare = Uncovered(Load(shape), []);

    Assert.Empty(bare);
  }

  // Fails when a clip's end pose opens a face left out at rest, a turned part included (mutant: the first clip's
  // rotation scaled by 90 in the test's end pose).
  [Theory]
  [InlineData("forming/shaper")]
  [InlineData("forming/drillingpress")]
  public void A_face_left_out_is_covered_at_each_clips_end(string shape) {
    JObject drawn = Load(shape);
    List<string> atRest = Uncovered(drawn, []);
    var opened = new List<string>();
    foreach (JToken animation in (JArray)drawn["animations"]!) {
      if (animation["keyframes"] is not JArray { Count: > 0 })
        continue;
      opened.AddRange(
        Uncovered(drawn, EndOf(animation))
          .Except(atRest)
          .Select(f => $"{animation["code"]}: {f}")
      );
    }

    Assert.Empty(opened);
  }
}
