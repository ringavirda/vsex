using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The other hand's shape and layout of each drawing in <see cref="Pairs"/> are the drawing reflected
/// across a plane of the principal cell, x = 8 or z = 8: every element's corners and every face's texels, at rest
/// and at each keyframe of each clip, every cell and box of the layout, a moving part's included, and everything a
/// reflection leaves alone as it stands. The drawings in <see cref="ShapesAlone"/> have no layout, and the casing
/// kinds in <see cref="Twins"/> need no second file, being each other's reflection in x = 8 as drawn.</summary>
public class MirroredShapeGuards {
  private const double Tolerance = 1e-3;

  private static readonly string[] ElementKeys =
  [
    "name",
    "from",
    "to",
    "rotationOrigin",
    "rotationX",
    "rotationY",
    "rotationZ",
    "faces",
    "children",
  ];

  // The face's corners as CubeMeshUtil.CubeVertices lists them, and the uv corner CubeUvCoords gives each.
  private static readonly Dictionary<string, int[][]> Corners = new() {
    ["north"] =
    [
      [0, 0, 0],
      [0, 1, 0],
      [1, 1, 0],
      [1, 0, 0],
    ],
    ["east"] =
    [
      [1, 0, 0],
      [1, 1, 0],
      [1, 1, 1],
      [1, 0, 1],
    ],
    ["south"] =
    [
      [1, 0, 1],
      [1, 1, 1],
      [0, 1, 1],
      [0, 0, 1],
    ],
    ["west"] =
    [
      [0, 0, 1],
      [0, 1, 1],
      [0, 1, 0],
      [0, 0, 0],
    ],
    ["up"] =
    [
      [1, 1, 1],
      [1, 1, 0],
      [0, 1, 0],
      [0, 1, 1],
    ],
    ["down"] =
    [
      [0, 0, 1],
      [0, 0, 0],
      [1, 0, 0],
      [1, 0, 1],
    ],
  };

  private static readonly int[][] Uvs =
  [
    [1, 0],
    [1, 1],
    [0, 1],
    [0, 0],
  ];

  private const int X = 0;
  private const int Z = 2;

  private static readonly double[,] Identity =
  {
    { 1, 0, 0 },
    { 0, 1, 0 },
    { 0, 0, 1 },
  };

  /// <summary>Each drawing, the file of its other hand and the axis the mirror plane is normal to.</summary>
  public static TheoryData<string, string, int> Pairs =>
    new()
    {
      { "mpenergy/breastwheel", "mpenergy/breastwheel-mirror", Z },
      { "mpenergy/breastwheellarge", "mpenergy/breastwheellarge-mirror", Z },
      { "furnace/twintubblower", "furnace/twintubblowermirror", X },
      { "forming/lathe", "forming/lathemirror", X },
      { "forming/shaper", "forming/shapermirror", X },
      { "forming/nailcutter", "forming/nailcuttermirror", X },
      { "forming/shear", "forming/shearmirror", X },
      { "furnace/puddlinghearth", "furnace/puddlinghearthmirror", X },
      { "furnace/puddlingfirebox", "furnace/puddlingfireboxmirror", X },
      { "furnace/puddlingroof", "furnace/puddlingroofmirror", X },
    };

  /// <summary>As <see cref="Pairs"/>, for drawings that are shapes only.</summary>
  public static TheoryData<string, string, int> ShapesAlone =>
    new()
    {
      { "furnace/casingoff", "furnace/casingoffmirror", X },
      { "furnace/casingventoff", "furnace/casingventoffmirror", X },
      { "furnace/casingtopoff", "furnace/casingtopoffmirror", X },
      { "furnace/casingendtop", "furnace/casingendtopmirror", X },
      { "furnace/casingrodonly", "furnace/casingrodonlymirror", X },
    };

  /// <summary>The shape each casing kind is drawn with and the one whose boxes are its reflection in x = 8, which
  /// is the same file for a kind that is its own.</summary>
  public static TheoryData<string, string> Twins =>
    new()
    {
      { "casing", "casing" },
      { "casingvent", "casingvent" },
      { "casingtop", "casingtop" },
      { "casingtopnorod", "casingtopnorod" },
      { "casingend", "casingend" },
      { "casingcornere", "casingcornerw" },
      { "casingcornertope", "casingcornertopw" },
    };

  private static (JObject Drawn, JObject Mirror) Read(
    string folder,
    string name,
    string opposite
  ) {
    string at = Path.Combine(RepoPaths.Assets("iiex"), folder);
    return (
      JObject.Parse(File.ReadAllText(Path.Combine(at, name + ".json"))),
      JObject.Parse(File.ReadAllText(Path.Combine(at, opposite + ".json")))
    );
  }

  [Theory]
  [MemberData(nameof(Pairs))]
  [MemberData(nameof(ShapesAlone))]
  public void The_mirrored_shape_is_the_drawing_reflected(
    string name,
    string opposite,
    int axis
  ) {
    var (drawn, mirror) = Read("shapes", name, opposite);
    var faults = new List<string>();
    if (
      !JToken.DeepEquals(
        Without(Without(drawn, "elements"), "animations"),
        Without(Without(mirror, "elements"), "animations")
      )
    )
      faults.Add("the document's keys beside elements and animations differ");

    Premise.NotEmpty(drawn["elements"]!, $"elements of {name}");
    Compare(drawn, mirror, new JObject(), new JObject(), axis, "rest", faults);

    JArray clips = (JArray?)drawn["animations"] ?? [];
    JArray mirrored = (JArray?)mirror["animations"] ?? [];
    Assert.Equal(clips.Count, mirrored.Count);
    foreach (var (clip, other) in clips.Zip(mirrored)) {
      if (
        !JToken.DeepEquals(
          Without(clip, "keyframes"),
          Without(other, "keyframes")
        )
      )
        faults.Add($"clip {clip["code"]} differs");
      JArray frames = (JArray)clip["keyframes"]!;
      JArray others = (JArray)other["keyframes"]!;
      Assert.Equal(frames.Count, others.Count);
      foreach (var (frame, pair) in frames.Zip(others)) {
        string at = $"{clip["code"]} {frame["frame"]}";
        if (
          !JToken.DeepEquals(
            Without(frame, "elements"),
            Without(pair, "elements")
          )
        )
          faults.Add($"{at}: the keyframe differs");
        var poses = (JObject)frame["elements"]!;
        var reflected = (JObject)pair["elements"]!;
        faults.AddRange(UnlikePoses(poses, reflected, at));
        Compare(drawn, mirror, poses, reflected, axis, at, faults);
      }
    }

    Assert.True(faults.Count == 0, Report(faults));
  }

  [Theory]
  [MemberData(nameof(Pairs))]
  public void The_mirrored_layout_is_the_drawing_reflected(
    string name,
    string opposite,
    int axis
  ) {
    var (drawn, mirror) = Read("layouts", name, opposite);
    var faults = Unreflected(drawn, mirror, axis);
    Assert.True(faults.Count == 0, Report(faults));
  }

  [Theory]
  [MemberData(nameof(Twins))]
  public void The_twin_casing_is_the_drawing_reflected_in_its_boxes(
    string name,
    string opposite
  ) {
    var (drawn, twin) = Read("shapes/furnace", name, opposite);
    double[][][] boxes =
    [
      .. Drawn((JArray)drawn["elements"]!, Identity, [0, 0, 0])
        .Select(box => box.Select(c => Across(c, X)).ToArray()),
    ];
    double[][][] others =
    [
      .. Drawn((JArray)twin["elements"]!, Identity, [0, 0, 0]),
    ];

    Premise.NotEmpty(boxes, $"boxes of {name}");
    Assert.Equal(boxes.Length, others.Length);
    Assert.True(
      SameSet(boxes, others, (a, b) => SameSet(a, b, Near)),
      $"{opposite} is not {name} reflected"
    );
  }

  // The corners of every element that shows a face.
  private static IEnumerable<double[][]> Drawn(
    JArray elements,
    double[,] turn,
    double[] origin
  ) {
    foreach (JObject element in elements.Cast<JObject>()) {
      var (r, o) = Frame(element, null, turn, origin);
      if (element["faces"] is JObject { Count: > 0 })
        yield return [.. Box(element, r, o)];
      foreach (var box in Drawn((JArray?)element["children"] ?? [], r, o))
        yield return box;
    }
  }

  /// <summary>What keeps <paramref name="mirror"/> from being the layout <paramref name="drawn"/> reflected: keys beside
  /// <c>cells</c> that differ, a cell with a reach, and a cell whose place or boxes are not the drawn one's
  /// reflected in the plane normal to <paramref name="axis"/>. Cells pair by their order.</summary>
  /// <param name="drawn">A layout with at least one cell.</param>
  /// <param name="mirror">A layout with as many cells.</param>
  /// <param name="axis">0 for x, 2 for z.</param>
  /// <returns>One line for each fault; empty when the mirror is the reflection.</returns>
  public static List<string> Unreflected(
    JObject drawn,
    JObject mirror,
    int axis
  ) {
    var faults = new List<string>();
    var expected = Without(drawn, "cells");
    foreach (var (_, part) in (JObject?)expected["moving"] ?? [])
      foreach (var (_, boxes) in (JObject?)part!["boxes"] ?? [])
        foreach (JToken box in boxes!)
          Reflect(box, axis);
    if (!Same(expected, Without(mirror, "cells")))
      faults.Add("the schema, controls, stages or moving parts differ");
    JArray cells = (JArray)drawn["cells"]!;
    Premise.NotEmpty(cells, "cells of the drawn layout");
    JArray others = (JArray)mirror["cells"]!;
    Assert.Equal(cells.Count, others.Count);
    foreach (var (cell, other) in cells.Zip(others)) {
      var reflected = (JObject)cell.DeepClone();
      reflected["at"]![axis] = -(int)reflected["at"]![axis]!;
      foreach (string list in new[] { "collision", "selection", "particle" })
        foreach (JToken box in reflected[list] ?? new JArray())
          Reflect(box["box"]!, axis);
      foreach (JToken control in reflected["controls"] ?? new JArray())
        Reflect(control["box"]!["box"]!, axis);
      foreach (JToken door in reflected["doors"] ?? new JArray())
        foreach (string state in new[] { "shut", "open", "opening" })
          foreach (JToken box in door[state] ?? new JArray())
            Reflect(box, axis);
      // A reach is positioned too, and is not reflected here.
      if (cell["reach"] != null)
        faults.Add($"cell {cell["at"]} has a reach");
      if (!Same(reflected, other))
        faults.Add($"cell {cell["at"]} differs");
    }

    return faults;
  }

  // Fails when Unreflected passes an unmirrored box or door, a reach or a differing key, or faults a true reflection.
  [Fact]
  [PlantedDefect(typeof(MirroredShapeGuards), nameof(Unreflected))]
  public void A_layout_that_is_no_reflection_is_named() {
    var drawn = JObject.Parse(
      """
      { "stages": 1, "cells": [
        { "at": [0, 0, 2], "selection": [ { "box": [0, 0, 0, 16, 16, 4] } ] },
        { "at": [0, 0, 0], "reach": [] },
        { "at": [0, 1, 0], "doors": [ { "control": "hatch", "shut": [ [0, 0, 0, 16, 16, 4] ] } ] }
      ] }
      """
    );
    var reflection = (JObject)drawn.DeepClone();
    reflection["cells"]![0]!["at"]![2] = -2;
    reflection["cells"]![0]!["selection"]![0]!["box"] = new JArray(
      0,
      0,
      12,
      16,
      16,
      16
    );
    reflection["cells"]![2]!["doors"]![0]!["shut"]![0] = new JArray(
      0,
      0,
      12,
      16,
      16,
      16
    );
    Assert.EndsWith(
      "has a reach",
      Assert.Single(Unreflected(drawn, reflection, Z))
    );

    var copy = (JObject)drawn.DeepClone();
    copy["stages"] = 2;
    Assert.Collection(
      Unreflected(drawn, copy, Z),
      f =>
        Assert.Equal("the schema, controls, stages or moving parts differ", f),
      f => Assert.EndsWith("differs", f),
      f => Assert.EndsWith("has a reach", f),
      f => Assert.EndsWith("differs", f)
    );
  }

  private static string Report(List<string> faults) =>
    $"{faults.Count} faults:\n" + string.Join("\n", faults.Take(20));

  private static void Reflect(JToken box, int axis) {
    double near = (double)box[axis]!;
    box[axis] = 16 - (double)box[axis + 3]!;
    box[axis + 3] = 16 - near;
  }

  // DeepEquals with numbers compared by value within the tolerance, however they are written.
  private static bool Same(JToken a, JToken b) =>
    (a, b) switch {
      (JObject x, JObject y) => x.Count == y.Count
        && x.Properties().All(p => y[p.Name] is { } v && Same(p.Value, v)),
      (JArray x, JArray y) => x.Count == y.Count
        && x.Zip(y).All(p => Same(p.First, p.Second)),
      _ when a.Type is JTokenType.Integer or JTokenType.Float
          && b.Type is JTokenType.Integer or JTokenType.Float => Math.Abs(
        (double)a - (double)b
      ) < Tolerance,
      _ => JToken.DeepEquals(a, b),
    };

  private static JObject Without(JToken token, string key) {
    var copy = (JObject)token.DeepClone();
    copy.Remove(key);
    return copy;
  }

  /// <summary>What keeps the keys of <paramref name="reflected"/> from being those of <paramref name="poses"/> on the
  /// other hand: other elements posed, other keys, a stretch or a shortest-distance turn that is not equal on both,
  /// and a key that is not compared. The values of rotations and offsets are left to the geometry.</summary>
  /// <param name="poses">A keyframe's poses by element name.</param>
  /// <param name="reflected">The other hand's poses at the same keyframe.</param>
  /// <param name="at">The clip and frame, put before each fault.</param>
  /// <returns>One line for each fault; empty when the keys agree.</returns>
  public static List<string> UnlikePoses(
    JObject poses,
    JObject reflected,
    string at
  ) {
    var faults = new List<string>();
    if (
      !poses
        .Properties()
        .Select(p => p.Name)
        .SequenceEqual(reflected.Properties().Select(p => p.Name))
    ) {
      faults.Add($"{at}: the posed elements differ");
      return faults;
    }
    foreach (var (element, token) in poses) {
      var pose = (JObject)token!;
      var other = (JObject)reflected[element]!;
      if (
        !pose.Properties()
          .Select(p => p.Name)
          .SequenceEqual(other.Properties().Select(p => p.Name))
      )
        faults.Add($"{at} {element}: the pose's keys differ");
      foreach (var (key, value) in pose) {
        if (key.StartsWith("rotShortestDistance")) {
          if (!JToken.DeepEquals(value, other[key]))
            faults.Add($"{at} {element}: {key} differs");
        } else if (key.StartsWith("stretch")) {
          if (other[key] is not { } pair || !Same(value!, pair))
            faults.Add($"{at} {element}: {key} differs");
        } else if (!key.StartsWith("rotation") && !key.StartsWith("offset"))
          faults.Add($"{at} {element}: {key} is not compared");
      }
    }

    return faults;
  }

  // Fails when UnlikePoses passes a stretch that differs, or faults an equal one written another way.
  [Fact]
  [PlantedDefect(typeof(MirroredShapeGuards), nameof(UnlikePoses))]
  public void A_pose_stretched_otherwise_on_the_other_hand_is_named() {
    var drawn = JObject.Parse(
      """
      { "Plate": { "offsetX": 1, "stretchX": 1, "stretchY": 1, "stretchZ": 0.75 } }
      """
    );
    var reflection = JObject.Parse(
      """
      { "Plate": { "offsetX": -1, "stretchX": 1.0, "stretchY": 1, "stretchZ": 0.75 } }
      """
    );
    Assert.Empty(UnlikePoses(drawn, reflection, "cycle 0"));

    reflection["Plate"]!["stretchZ"] = 0.5;
    Assert.Equal(
      "cycle 0 Plate: stretchZ differs",
      Assert.Single(UnlikePoses(drawn, reflection, "cycle 0"))
    );
  }

  private static void Compare(
    JObject drawn,
    JObject mirror,
    JObject poses,
    JObject reflected,
    int axis,
    string at,
    List<string> faults
  ) {
    void Walk(
      JArray elements,
      JArray others,
      double[,] turn,
      double[] origin,
      double[,] otherTurn,
      double[] otherOrigin,
      string path
    ) {
      if (elements.Count != others.Count) {
        faults.Add(
          $"{at} {path}: {elements.Count} elements, {others.Count} mirrored"
        );
        return;
      }
      foreach (var (first, second) in elements.Zip(others)) {
        var element = (JObject)first;
        var other = (JObject)second;
        string name = (string)element["name"]!;
        string here = $"{path}/{name}";
        if (name != (string?)other["name"]) {
          faults.Add($"{at} {here}: mirrored as {other["name"]}");
          continue;
        }
        foreach (
          string key in element
            .Properties()
            .Concat(other.Properties())
            .Select(property => property.Name)
            .Distinct()
        )
          if (!ElementKeys.Contains(key))
            faults.Add($"{at} {here}: {key} is not compared");
        var (r, o) = Frame(element, (JObject?)poses[name], turn, origin);
        var (s, p) = Frame(
          other,
          (JObject?)reflected[name],
          otherTurn,
          otherOrigin
        );

        double[][] box = [.. Box(element, r, o).Select(c => Across(c, axis))];
        double[][] otherBox = [.. Box(other, s, p)];
        if (!SameSet(box, otherBox, Near))
          faults.Add($"{at} {here}: the box differs");
        CompareFaces(element, other, r, o, s, p, axis, $"{at} {here}", faults);

        Walk(
          (JArray?)element["children"] ?? [],
          (JArray?)other["children"] ?? [],
          r,
          o,
          s,
          p,
          here
        );
      }
    }

    Walk(
      (JArray)drawn["elements"]!,
      (JArray)mirror["elements"]!,
      Identity,
      [0, 0, 0],
      Identity,
      [0, 0, 0],
      ""
    );
  }

  private static void CompareFaces(
    JObject element,
    JObject other,
    double[,] turn,
    double[] origin,
    double[,] otherTurn,
    double[] otherOrigin,
    int axis,
    string at,
    List<string> faults
  ) {
    var faces = (JObject?)element["faces"] ?? [];
    var others = (JObject?)other["faces"] ?? [];
    if (faces.Count != others.Count)
      faults.Add($"{at}: {faces.Count} faces, {others.Count} mirrored");
    foreach (var (name, token) in faces) {
      string swapped = (axis, name) switch {
        (Z, "north") => "south",
        (Z, "south") => "north",
        (X, "east") => "west",
        (X, "west") => "east",
        _ => name,
      };
      var face = (JObject)token!;
      if (
        others[swapped] is not JObject pair
        || !JToken.DeepEquals(Without(face, "uv"), Without(pair, "uv"))
      ) {
        faults.Add($"{at}: the {name} face differs");
        continue;
      }
      var quad = Quad(element, name, face, turn, origin);
      var mirrored = Quad(other, swapped, pair, otherTurn, otherOrigin);
      if (
        !SameSet(
          [.. quad.Select(c => (At: Across(c.At, axis), c.U, c.V))],
          mirrored,
          (c, d) =>
            Near(c.At, d.At)
            && Math.Abs(c.U - d.U) < Tolerance
            && Math.Abs(c.V - d.V) < Tolerance
        )
      )
        faults.Add($"{at}: the {name} face's corners or texels differ");
    }
  }

  private static bool SameSet<T>(
    IReadOnlyCollection<T> a,
    IReadOnlyCollection<T> b,
    Func<T, T, bool> same
  ) => a.All(x => b.Any(y => same(x, y))) && b.All(y => a.Any(x => same(x, y)));

  private static double[] Across(double[] point, int axis) =>
    [.. point.Select((v, i) => i == axis ? 16 - v : v)];

  private static bool Near(double[] a, double[] b) =>
    a.Zip(b).All(p => Math.Abs(p.First - p.Second) < Tolerance);

  private static double[] Size(JObject element) =>
    [
      .. Enumerable
        .Range(0, 3)
        .Select(i => (double)element["to"]![i]! - (double)element["from"]![i]!),
    ];

  private static double[] Place(
    double[,] turn,
    double[] origin,
    double[] local
  ) =>
    [
      .. Enumerable
        .Range(0, 3)
        .Select(i =>
          origin[i] + Enumerable.Range(0, 3).Sum(k => turn[i, k] * local[k])
        ),
    ];

  private static IEnumerable<double[]> Box(
    JObject element,
    double[,] turn,
    double[] origin
  ) {
    double[] size = Size(element);
    for (int i = 0; i < 8; i++)
      yield return Place(
        turn,
        origin,
        [(i & 1) * size[0], (i >> 1 & 1) * size[1], (i >> 2 & 1) * size[2]]
      );
  }

  private static List<(double[] At, double U, double V)> Quad(
    JObject element,
    string name,
    JObject face,
    double[,] turn,
    double[] origin
  ) {
    double[] size = Size(element);
    double[] uv = [.. face["uv"]!.Select(v => (double)v)];
    int quarter = (int)((double?)face["rotation"] ?? 0) / 90;
    return
    [
      .. Corners[name]
        .Select(
          (corner, j) =>
          {
            int[] t = Uvs[(quarter + j) % 4];
            return (
              Place(turn, origin, [.. corner.Select((c, i) => c * size[i])]),
              uv[0] + (uv[2] - uv[0]) * t[0],
              uv[3] + (uv[1] - uv[3]) * t[1]
            );
          }
        ),
    ];
  }

  /// <summary>The frame of an element's own <c>from</c> corner: its parent's, moved by the pose's offset and
  /// turned about the element's origin on x, y and z.</summary>
  private static (double[,] Turn, double[] Origin) Frame(
    JObject element,
    JObject? pose,
    double[,] parent,
    double[] at
  ) {
    double[] pivot =
    [
      .. Enumerable
        .Range(0, 3)
        .Select(i => (double?)element["rotationOrigin"]?[i] ?? 0),
    ];
    double[,] turn = Identity;
    for (int axis = 0; axis < 3; axis++) {
      string key = "rotation" + "XYZ"[axis];
      double degrees =
        ((double?)element[key] ?? 0) + ((double?)pose?[key] ?? 0);
      turn = Multiply(turn, About(axis, degrees));
    }
    double[] local =
    [
      .. Enumerable
        .Range(0, 3)
        .Select(i => (double)element["from"]![i]! - pivot[i]),
    ];
    double[] moved = Place(turn, pivot, local);
    for (int i = 0; i < 3; i++)
      moved[i] += (double?)pose?["offset" + "XYZ"[i]] ?? 0;
    return (Multiply(parent, turn), Place(parent, at, moved));
  }

  private static double[,] About(int axis, double degrees) {
    double c = Math.Cos(degrees * Math.PI / 180);
    double s = Math.Sin(degrees * Math.PI / 180);
    return axis switch {
      0 => new[,]
      {
        { 1, 0, 0 },
        { 0, c, -s },
        { 0, s, c },
      },
      1 => new[,]
      {
        { c, 0, s },
        { 0, 1, 0 },
        { -s, 0, c },
      },
      _ => new[,]
      {
        { c, -s, 0 },
        { s, c, 0 },
        { 0, 0, 1 },
      },
    };
  }

  private static double[,] Multiply(double[,] a, double[,] b) {
    var product = new double[3, 3];
    for (int i = 0; i < 3; i++)
      for (int j = 0; j < 3; j++)
        for (int k = 0; k < 3; k++)
          product[i, j] += a[i, k] * b[k, j];
    return product;
  }
}
