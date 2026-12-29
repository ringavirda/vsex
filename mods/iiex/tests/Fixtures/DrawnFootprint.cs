using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

/// <summary>A megablock shape's drawn volume at rest, measured against the cells its footprint
/// reserves. Coordinates are voxels in the shape's frame, the principal cell at 0..16.</summary>
internal static class DrawnFootprint {
  /// <summary>Drawn volume, in cubic voxels, a reserved cell or slab must hold: a 2x2x2 cube, so
  /// that no reserved cell is empty or all but empty.</summary>
  internal const float MinDrawnVolume = 8f;

  /// <summary>
  /// The reserved cells of <paramref name="fillers"/> (a <c>fillerOffsets</c> array) holding under
  /// <see cref="MinDrawnVolume"/> of the shape at <paramref name="path"/>, each as "(x,y,z) holds v";
  /// empty when every cell holds enough. A slab counts only its collision box.
  /// </summary>
  internal static List<string> Underfilled(string path, JArray fillers) {
    List<Drawn> drawn = DrawnElements(path);

    var empty = new List<string>();
    foreach (JToken cell in fillers) {
      (float[] min, float[] max) = ReservedBox(cell);
      float volume = drawn.Sum(d => d.VolumeIn(min, max));
      if (volume < MinDrawnVolume)
        empty.Add($"({cell["x"]},{cell["y"]},{cell["z"]}) holds {volume:0.#}");
    }
    return empty;
  }

  /// <summary>
  /// The cells around a shape holding <see cref="MinDrawnVolume"/> or more of it that its footprint does
  /// not declare, each as "(x,y,z) holds v"; empty when every drawn cell is declared.
  /// </summary>
  /// <param name="path">The shape file, the principal cell at 0..16.</param>
  /// <param name="declared">The offsets of every declared cell, the principal's (0,0,0) included.</param>
  /// <param name="ignoredGroups">Top-level groups left out: parts the shape draws only on demand.</param>
  internal static List<string> Unclaimed(
    string path,
    IEnumerable<(int X, int Y, int Z)> declared,
    params string[] ignoredGroups
  ) => Unclaimed(DrawnElements(path, ignoredGroups), declared, MinDrawnVolume);

  /// <summary>The cells holding any of the elements that draw <paramref name="texture"/> and not declared, as
  /// <see cref="Unclaimed(string, IEnumerable{ValueTuple{int, int, int}}, string[])"/> writes them.</summary>
  /// <param name="path">The shape file, the principal cell at 0..16.</param>
  /// <param name="texture">A face's texture as the shape writes it, <c>#</c> included.</param>
  /// <param name="declared">The offsets of every declared cell, the principal's (0,0,0) included.</param>
  /// <param name="ignoredGroups">Top-level groups left out.</param>
  internal static List<string> UnclaimedOf(
    string path,
    string texture,
    IEnumerable<(int X, int Y, int Z)> declared,
    params string[] ignoredGroups
  ) =>
    Unclaimed(
      DrawnElements(path, ignoredGroups, texture),
      declared,
      FaceVolume
    );

  // Under this, in cubic voxels, a box only touches a cell's face.
  private const float FaceVolume = 0.01f;

  private static List<string> Unclaimed(
    List<Drawn> drawn,
    IEnumerable<(int X, int Y, int Z)> declared,
    float least
  ) {
    HashSet<(int, int, int)> known = [.. declared];
    var volumes = new Dictionary<(int, int, int), float>();
    foreach (Drawn d in drawn)
      foreach ((int X, int Y, int Z) cell in d.Cells()) {
        float[] min = [cell.X * 16f, cell.Y * 16f, cell.Z * 16f];
        float v = d.VolumeIn(min, [min[0] + 16f, min[1] + 16f, min[2] + 16f]);
        volumes[cell] = volumes.GetValueOrDefault(cell) + v;
      }
    return
    [
      .. volumes
        .Where(c => !known.Contains(c.Key) && c.Value >= least)
        .OrderBy(c => c.Key)
        .Select(c =>
          $"({c.Key.Item1},{c.Key.Item2},{c.Key.Item3}) holds {c.Value:0.#}"
        ),
    ];
  }

  /// <summary>
  /// The volume, in cubic voxels, the shape at <paramref name="path"/> fills at rest: the sum of its boxes, overlaps
  /// counted twice, or with a turned element a sample on a grid of <paramref name="step"/> voxels, overlaps counted
  /// once, within a few percent.
  /// </summary>
  internal static float UnionVolume(string path, float step = 0.1f) {
    var boxes =
      new List<(
        float[] Min,
        float[] Max,
        float[] Size,
        float[] Inverse,
        bool Turned
      )>();
    foreach ((JToken element, float[] transform) in Placed(path)) {
      float[] size = Size(element);
      if (size.Any(s => s <= 0f))
        continue;
      var corners = new List<float[]>();
      foreach (float x in new[] { 0f, size[0] })
        foreach (float y in new[] { 0f, size[1] })
          foreach (float z in new[] { 0f, size[2] })
            corners.Add(Mat4f.MulWithVec4(transform, x, y, z, 1f));
      float[] min =
      [
        .. Enumerable.Range(0, 3).Select(i => corners.Min(c => c[i])),
      ];
      float[] max =
      [
        .. Enumerable.Range(0, 3).Select(i => corners.Max(c => c[i])),
      ];
      float boxVolume = Enumerable
        .Range(0, 3)
        .Aggregate(1f, (v, i) => v * (max[i] - min[i]));
      float volume = size[0] * size[1] * size[2];
      bool turned =
        System.Math.Abs(boxVolume - volume) >= 1e-3f + 1e-4f * volume;
      boxes.Add(
        (min, max, size, Mat4f.Invert(Mat4f.Create(), transform), turned)
      );
    }
    if (!boxes.Any(b => b.Turned))
      return boxes.Sum(b => b.Size[0] * b.Size[1] * b.Size[2]);

    float[] lo =
    [
      .. Enumerable.Range(0, 3).Select(i => boxes.Min(b => b.Min[i])),
    ];
    float[] hi =
    [
      .. Enumerable.Range(0, 3).Select(i => boxes.Max(b => b.Max[i])),
    ];
    int[] n =
    [
      .. Enumerable
        .Range(0, 3)
        .Select(i => (int)System.Math.Ceiling((hi[i] - lo[i]) / step)),
    ];
    var filled = new bool[n[0], n[1], n[2]];
    foreach (var b in boxes) {
      int[] from =
      [
        .. Enumerable
          .Range(0, 3)
          .Select(i =>
            System.Math.Max(
              0,
              (int)System.Math.Floor((b.Min[i] - lo[i]) / step)
            )
          ),
      ];
      int[] to =
      [
        .. Enumerable
          .Range(0, 3)
          .Select(i =>
            System.Math.Min(
              n[i],
              (int)System.Math.Ceiling((b.Max[i] - lo[i]) / step)
            )
          ),
      ];
      for (int x = from[0]; x < to[0]; x++)
        for (int y = from[1]; y < to[1]; y++)
          for (int z = from[2]; z < to[2]; z++) {
            float[] p = Mat4f.MulWithVec4(
              b.Inverse,
              lo[0] + (x + 0.5f) * step,
              lo[1] + (y + 0.5f) * step,
              lo[2] + (z + 0.5f) * step,
              1f
            );
            if (
              p[0] >= 0f
              && p[0] <= b.Size[0]
              && p[1] >= 0f
              && p[1] <= b.Size[1]
              && p[2] >= 0f
              && p[2] <= b.Size[2]
            )
              filled[x, y, z] = true;
          }
    }
    int count = 0;
    foreach (bool f in filled)
      if (f)
        count++;
    return count * step * step * step;
  }

  /// <summary>A filler's reserved box in voxels: its collision box when it has one, else the cell.</summary>
  private static (float[] Min, float[] Max) ReservedBox(JToken cell) {
    float[] origin =
    [
      (int)cell["x"]! * 16f,
      (int)cell["y"]! * 16f,
      (int)cell["z"]! * 16f,
    ];
    JToken? box = cell["collisionBox"];
    float[] lo =
      box == null
        ? [0f, 0f, 0f]
        : [(float)box["x1"]!, (float)box["y1"]!, (float)box["z1"]!];
    float[] hi =
      box == null
        ? [1f, 1f, 1f]
        : [(float)box["x2"]!, (float)box["y2"]!, (float)box["z2"]!];
    return (
      [.. Enumerable.Range(0, 3).Select(i => origin[i] + lo[i] * 16f)],
      [.. Enumerable.Range(0, 3).Select(i => origin[i] + hi[i] * 16f)]
    );
  }

  /// <summary>One element placed in the shape's frame at rest: its bounding box, and, when it is turned
  /// off the axes, points sampled through its box on a half-voxel grid, each weighted by the volume it
  /// stands for.</summary>
  private sealed record Drawn(
    float[] Min,
    float[] Max,
    List<(float[] Point, float Volume)>? Samples
  ) {
    /// <summary>The volume of the element inside the box <paramref name="min"/>..<paramref name="max"/>:
    /// the exact intersection for an element on the axes, the sampled share otherwise.</summary>
    internal float VolumeIn(float[] min, float[] max) =>
      Samples == null
        ? Enumerable
          .Range(0, 3)
          .Aggregate(
            1f,
            (v, i) =>
              v
              * System.Math.Max(
                0f,
                System.Math.Min(Max[i], max[i])
                  - System.Math.Max(Min[i], min[i])
              )
          )
        : Samples
          .Where(s =>
            Enumerable
              .Range(0, 3)
              .All(i => s.Point[i] >= min[i] && s.Point[i] < max[i])
          )
          .Sum(s => s.Volume);

    /// <summary>The 16-voxel cells the element may touch.</summary>
    internal IEnumerable<(int X, int Y, int Z)> Cells() =>
      Samples == null
        ? from x in CellRange(Min[0], Max[0])
          from y in CellRange(Min[1], Max[1])
          from z in CellRange(Min[2], Max[2])
          select (x, y, z)
        : Samples
          .Select(s =>
            (
              (int)System.Math.Floor(s.Point[0] / 16f),
              (int)System.Math.Floor(s.Point[1] / 16f),
              (int)System.Math.Floor(s.Point[2] / 16f)
            )
          )
          .Distinct();

    private static IEnumerable<int> CellRange(float lo, float hi) =>
      Enumerable.Range(
        (int)System.Math.Floor(lo / 16f),
        System.Math.Max(
          1,
          (int)System.Math.Ceiling(hi / 16f) - (int)System.Math.Floor(lo / 16f)
        )
      );
  }

  /// <summary>
  /// Every element's box placed in the shape's frame at rest. Overlapping elements count once each.
  /// Elements under a group named in <paramref name="ignoredGroups"/> are left out, and with a
  /// <paramref name="texture"/> given every element with no face of it.
  /// </summary>
  private static List<Drawn> DrawnElements(
    string path,
    string[]? ignoredGroups = null,
    string? texture = null
  ) {
    var drawn = new List<Drawn>();
    foreach ((JToken element, float[] transform) in Placed(path)) {
      if (
        ignoredGroups != null
        && element
          .AncestorsAndSelf()
          .OfType<JObject>()
          .Any(e => ignoredGroups.Contains((string?)e["name"]))
      )
        continue;
      if (
        texture != null
        && element["faces"]?.Any(f => (string?)f.First!["texture"] == texture)
          != true
      )
        continue;
      float[] size = Size(element);
      if (size.Any(s => s <= 0f))
        continue;
      var corners = new List<float[]>();
      foreach (float x in new[] { 0f, size[0] })
        foreach (float y in new[] { 0f, size[1] })
          foreach (float z in new[] { 0f, size[2] })
            corners.Add(Mat4f.MulWithVec4(transform, x, y, z, 1f));
      float[] min =
      [
        .. Enumerable.Range(0, 3).Select(i => corners.Min(c => c[i])),
      ];
      float[] max =
      [
        .. Enumerable.Range(0, 3).Select(i => corners.Max(c => c[i])),
      ];
      float boxVolume = Enumerable
        .Range(0, 3)
        .Aggregate(1f, (v, i) => v * (max[i] - min[i]));
      float volume = size[0] * size[1] * size[2];
      if (System.Math.Abs(boxVolume - volume) < 1e-3f + 1e-4f * volume) {
        drawn.Add(new Drawn(min, max, null));
        continue;
      }
      int[] n =
      [
        .. size.Select(s =>
          System.Math.Max(1, (int)System.Math.Ceiling(s / 0.5f))
        ),
      ];
      float weight = size[0] / n[0] * (size[1] / n[1]) * (size[2] / n[2]);
      var samples = new List<(float[], float)>();
      for (int i = 0; i < n[0]; i++)
        for (int j = 0; j < n[1]; j++)
          for (int k = 0; k < n[2]; k++)
            samples.Add(
              (
                Mat4f.MulWithVec4(
                  transform,
                  (i + 0.5f) * size[0] / n[0],
                  (j + 0.5f) * size[1] / n[1],
                  (k + 0.5f) * size[2] / n[2],
                  1f
                ),
                weight
              )
            );
      drawn.Add(new Drawn(min, max, samples));
    }
    return drawn;
  }

  /// <summary>The drawn box, in the shape's frame at rest, of every element with volume: the bare groups of
  /// a shape place no part of it.</summary>
  internal static (float[] Min, float[] Max) SolidBox(string path) {
    var corners = new List<float[]>();
    foreach ((JToken element, float[] transform) in Placed(path)) {
      float[] size = Size(element);
      if (size.Any(s => s <= 0f))
        continue;
      foreach (float x in new[] { 0f, size[0] })
        foreach (float y in new[] { 0f, size[1] })
          foreach (float z in new[] { 0f, size[2] })
            corners.Add(Mat4f.MulWithVec4(transform, x, y, z, 1f));
    }
    return (
      [.. Enumerable.Range(0, 3).Select(i => corners.Min(c => c[i]))],
      [.. Enumerable.Range(0, 3).Select(i => corners.Max(c => c[i]))]
    );
  }

  /// <summary>The drawn box, in the shape's frame at rest, of the element named
  /// <paramref name="name"/> and its children.</summary>
  internal static (float[] Min, float[] Max) SubtreeBox(
    string path,
    string name
  ) {
    List<(JToken Element, float[] Transform)> placed = Placed(path);
    JToken root = placed
      .Single(p => (string?)p.Element["name"] == name)
      .Element;
    var corners = new List<float[]>();
    foreach ((JToken element, float[] transform) in placed) {
      if (element != root && !element.Ancestors().Contains(root))
        continue;
      float[] size = Size(element);
      foreach (float x in new[] { 0f, size[0] })
        foreach (float y in new[] { 0f, size[1] })
          foreach (float z in new[] { 0f, size[2] })
            corners.Add(Mat4f.MulWithVec4(transform, x, y, z, 1f));
    }
    return (
      [.. Enumerable.Range(0, 3).Select(i => corners.Min(c => c[i]))],
      [.. Enumerable.Range(0, 3).Select(i => corners.Max(c => c[i]))]
    );
  }

  /// <summary>The drawn box, in the shape's frame at rest, bounding the elements named
  /// <paramref name="names"/>, each on its own without its children.</summary>
  internal static (float[] Min, float[] Max) ElementsBox(
    string path,
    params string[] names
  ) {
    var corners = new List<float[]>();
    foreach ((JToken element, float[] transform) in Placed(path)) {
      if (!names.Contains((string?)element["name"]))
        continue;
      float[] size = Size(element);
      foreach (float x in new[] { 0f, size[0] })
        foreach (float y in new[] { 0f, size[1] })
          foreach (float z in new[] { 0f, size[2] })
            corners.Add(Mat4f.MulWithVec4(transform, x, y, z, 1f));
    }
    return (
      [.. Enumerable.Range(0, 3).Select(i => corners.Min(c => c[i]))],
      [.. Enumerable.Range(0, 3).Select(i => corners.Max(c => c[i]))]
    );
  }

  /// <summary>The drawn box, in the shape's frame at rest, bounding the elements named
  /// <paramref name="names"/> inside the top-level group <paramref name="group"/>, each on its own
  /// without its children.</summary>
  internal static (float[] Min, float[] Max) GroupElementsBox(
    string path,
    string group,
    params string[] names
  ) {
    var corners = new List<float[]>();
    foreach ((JToken element, float[] transform) in Placed(path)) {
      if (
        !names.Contains((string?)element["name"])
        || !element
          .Ancestors()
          .OfType<JObject>()
          .Any(a => (string?)a["name"] == group)
      )
        continue;
      float[] size = Size(element);
      foreach (float x in new[] { 0f, size[0] })
        foreach (float y in new[] { 0f, size[1] })
          foreach (float z in new[] { 0f, size[2] })
            corners.Add(Mat4f.MulWithVec4(transform, x, y, z, 1f));
    }
    return (
      [.. Enumerable.Range(0, 3).Select(i => corners.Min(c => c[i]))],
      [.. Enumerable.Range(0, 3).Select(i => corners.Max(c => c[i]))]
    );
  }

  /// <summary>Every element of the shape with the transform that places its box corner at its
  /// <c>from</c>, composed down the tree as <see cref="ShapeExtents"/> composes it.</summary>
  private static List<(JToken Element, float[] Transform)> Placed(string path) {
    var placed = new List<(JToken, float[])>();
    foreach (JToken el in JObject.Parse(File.ReadAllText(path))["elements"]!)
      Walk(el, Mat4f.Create(), placed);
    return placed;
  }

  private static void Walk(
    JToken element,
    float[] parent,
    List<(JToken, float[])> placed
  ) {
    float[] from = Point(element["from"]);
    float[] origin = Point(element["rotationOrigin"]);
    float[] m = Mat4f.Create();
    Mat4f.Translate(m, m, origin[0], origin[1], origin[2]);
    Mat4f.RotateX(m, m, Degrees(element["rotationX"]) * GameMath.DEG2RAD);
    Mat4f.RotateY(m, m, Degrees(element["rotationY"]) * GameMath.DEG2RAD);
    Mat4f.RotateZ(m, m, Degrees(element["rotationZ"]) * GameMath.DEG2RAD);
    Mat4f.Translate(
      m,
      m,
      from[0] - origin[0],
      from[1] - origin[1],
      from[2] - origin[2]
    );
    float[] transform = Mat4f.Mul(Mat4f.Create(), parent, m);

    placed.Add((element, transform));
    foreach (JToken child in element["children"] ?? new JArray())
      Walk(child, transform, placed);
  }

  private static float[] Size(JToken element) {
    float[] from = Point(element["from"]);
    float[] to = Point(element["to"]);
    return [to[0] - from[0], to[1] - from[1], to[2] - from[2]];
  }

  private static float[] Point(JToken? point) =>
    point == null
      ? [0f, 0f, 0f]
      : [.. Enumerable.Range(0, 3).Select(i => (float)point[i]!)];

  private static float Degrees(JToken? node) => node == null ? 0f : (float)node;
}
