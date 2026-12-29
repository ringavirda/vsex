using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Crafting.Workbench;

/// <summary>Measures what a piece laid on the bench top draws, from its shape, on either side.</summary>
internal static class BenchPiece {
  /// <summary>Loads the shape at an asset path; replaced where the api serves no assets.</summary>
  internal static System.Func<ICoreAPI, AssetLocation, Shape?> Load = Read;

  private static Shape? Read(ICoreAPI api, AssetLocation path) =>
    Shape.TryGet(api, path);

  // The cuboids of each shape read so far, per api; dropped whenever Load is replaced. Read on the server and
  // client threads alike.
  private static readonly object Gate = new();
  private static System.Func<ICoreAPI, AssetLocation, Shape?>? _readWith;
  private static ConditionalWeakTable<
    ICoreAPI,
    Dictionary<string, List<float[][]>>
  > _read = new();

  /// <summary>The bounds of every element of a stack's shape that has volume, rotation composed down the element
  /// tree; a group of no size draws nothing and is left out.</summary>
  /// <param name="api">The api whose assets hold the shape.</param>
  /// <param name="stack">The stack laid; a block or an item with a shape.</param>
  /// <returns>The lowest and highest corner in blocks, the shape's own frame; null when the stack has no shape the
  /// assets load or the shape draws nothing.</returns>
  public static (Vec3f Min, Vec3f Max)? Bounds(ICoreAPI api, ItemStack stack) {
    if (Cuboids(api, stack) is not { Count: > 0 } cuboids)
      return null;
    float[][] corners = [.. cuboids.SelectMany(c => c)];
    return (
      new Vec3f(
        corners.Min(c => c[0]) / 16f,
        corners.Min(c => c[1]) / 16f,
        corners.Min(c => c[2]) / 16f
      ),
      new Vec3f(
        corners.Max(c => c[0]) / 16f,
        corners.Max(c => c[1]) / 16f,
        corners.Max(c => c[2]) / 16f
      )
    );
  }

  /// <summary>The triangles of every element of a stack's shape that has volume, rotation composed down the element
  /// tree: twelve to a cuboid.</summary>
  /// <param name="api">The api whose assets hold the shape.</param>
  /// <param name="stack">The stack laid; a block or an item with a shape.</param>
  /// <returns>The triangles in blocks, the shape's own frame; null when the stack has no shape the assets load or
  /// the shape draws nothing.</returns>
  public static List<BenchDrawing.Triangle>? Mesh(ICoreAPI api, ItemStack stack) {
    if (Cuboids(api, stack) is not { Count: > 0 } cuboids)
      return null;
    var mesh = new List<BenchDrawing.Triangle>(cuboids.Count * 12);
    foreach (float[][] c in cuboids)
      foreach (int[] quad in Quads) {
        Vec3f a = Corner(c[quad[0]]);
        Vec3f b = Corner(c[quad[1]]);
        Vec3f d = Corner(c[quad[2]]);
        Vec3f e = Corner(c[quad[3]]);
        mesh.Add(new BenchDrawing.Triangle(a, b, d));
        mesh.Add(new BenchDrawing.Triangle(a, d, e));
      }
    return mesh;
  }

  // Corner index is (x * 4) + (y * 2) + z of the cuboid's low (0) or high (1) side.
  private static readonly int[][] Quads =
  [
    [0, 1, 3, 2],
    [4, 5, 7, 6],
    [0, 1, 5, 4],
    [2, 3, 7, 6],
    [0, 2, 6, 4],
    [1, 3, 7, 5],
  ];

  private static Vec3f Corner(float[] c) =>
    new(c[0] / 16f, c[1] / 16f, c[2] / 16f);

  private static List<float[][]>? Cuboids(ICoreAPI api, ItemStack stack) {
    CompositeShape? composite =
      stack.Class == EnumItemClass.Block
        ? stack.Block?.ShapeInventory ?? stack.Block?.Shape
        : stack.Item?.Shape;
    AssetLocation? path = composite?.Base;
    if (path == null)
      return null;
    AssetLocation file = path.Clone()
      .WithPathPrefixOnce("shapes/")
      .WithPathAppendixOnce(".json");
    string[]? selective = composite!.SelectiveElements;
    string key = file + "|" + string.Join(",", selective ?? []);
    var load = Load;
    lock (Gate) {
      if (_readWith != load) {
        _read = new();
        _readWith = load;
      }
      if (_read.GetOrCreateValue(api).TryGetValue(key, out var known))
        return known;
    }
    if (load(api, file) is not { Elements: { } elements })
      return null;

    var cuboids = new List<float[][]>();
    foreach (ShapeElement element in elements)
      Walk(element, Mat4f.Create(), selective, cuboids);
    lock (Gate)
      if (_readWith == load)
        _read.GetOrCreateValue(api)[key] = cuboids;
    return cuboids;
  }

  private static void Walk(
    ShapeElement element,
    float[] parent,
    string[]? selective,
    List<float[][]> cuboids
  ) {
    if (!SelectiveMatch(element.Name, selective, out string[]? children))
      return;
    float[] from = Point(element.From);
    float[] to = Point(element.To);
    float[] origin = Point(element.RotationOrigin);
    float[] m = Mat4f.Create();
    Mat4f.Translate(m, m, origin[0], origin[1], origin[2]);
    Mat4f.RotateX(m, m, (float)element.RotationX * GameMath.DEG2RAD);
    Mat4f.RotateY(m, m, (float)element.RotationY * GameMath.DEG2RAD);
    Mat4f.RotateZ(m, m, (float)element.RotationZ * GameMath.DEG2RAD);
    Mat4f.Translate(
      m,
      m,
      from[0] - origin[0],
      from[1] - origin[1],
      from[2] - origin[2]
    );
    float[] transform = Mat4f.Mul(Mat4f.Create(), parent, m);

    float[] size = [to[0] - from[0], to[1] - from[1], to[2] - from[2]];
    if (size.Any(side => side != 0f)) {
      var corners = new List<float[]>(8);
      foreach (float x in new[] { 0f, size[0] })
        foreach (float y in new[] { 0f, size[1] })
          foreach (float z in new[] { 0f, size[2] })
            corners.Add(Mat4f.MulWithVec4(transform, x, y, z, 1f));
      cuboids.Add([.. corners]);
    }
    foreach (ShapeElement child in element.Children ?? [])
      Walk(child, transform, children, cuboids);
  }

  // The game's selective tesselation: an exact name keeps the element and none of its children, "X/*" or "*"
  // keeps the subtree, "X/child" keeps X and recurses with the child list.
  private static bool SelectiveMatch(
    string name,
    string[]? selective,
    out string[]? children
  ) {
    children = null;
    if (selective == null)
      return true;
    foreach (string entry in selective) {
      if (entry.Length == 0)
        continue;
      if (entry == name) {
        children = [];
        return true;
      }
      if (
        entry == "*"
        || entry == name + "/*"
        || (entry[^1] == '*' && name.StartsWith(entry[..^1]))
      ) {
        children = ["*"];
        return true;
      }
      if (entry.IndexOf('/') != name.Length || !entry.StartsWith(name))
        continue;
      children =
      [
        .. selective
          .Where(e => e.IndexOf('/') == name.Length && e.StartsWith(name))
          .Select(e => e[(name.Length + 1)..]),
      ];
      return true;
    }
    return false;
  }

  private static float[] Point(double[]? point) =>
    point == null
      ? [0f, 0f, 0f]
      : [(float)point[0], (float)point[1], (float)point[2]];
}
