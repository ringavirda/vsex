using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Crafting;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.BlockStructures.Crafting.BenchDrawing;

namespace IronIndustryExpanded.Tests;

/// <summary>The jaw faces close onto a held piece's mesh: the piece stands against the fixed face where that face
/// is, and the moving face's top edge meets the piece's surface.</summary>
[Collection(SharedIiex.Name)]
public class WorkbenchViceJawTests(SharedIiex shared) {
  private static Triangle Tri(float[] a, float[] b, float[] c) =>
    new(
      new Vec3f(a[0] / 16f, a[1] / 16f, a[2] / 16f),
      new Vec3f(b[0] / 16f, b[1] / 16f, b[2] / 16f),
      new Vec3f(c[0] / 16f, c[1] / 16f, c[2] / 16f)
    );

  private static List<Triangle> Box(float[] lo, float[] hi) {
    float[][] v =
    [
      .. Enumerable
        .Range(0, 8)
        .Select(i =>
          new[]
          {
            (i & 4) == 0 ? lo[0] : hi[0],
            (i & 2) == 0 ? lo[1] : hi[1],
            (i & 1) == 0 ? lo[2] : hi[2],
          }
        ),
    ];
    int[][] quads =
    [
      [0, 1, 3, 2],
      [4, 5, 7, 6],
      [0, 1, 5, 4],
      [2, 3, 7, 6],
      [0, 2, 6, 4],
      [1, 3, 7, 5],
    ];
    return
    [
      .. quads.SelectMany(q =>
        new[] { Tri(v[q[0]], v[q[1]], v[q[2]]), Tri(v[q[0]], v[q[2]], v[q[3]]) }
      ),
    ];
  }

  // Cubes of 0.2 voxels at the eight corners of a box from the origin, in voxels.
  private static List<Triangle> Corners(float x, float y, float z) {
    const float s = 0.2f;
    return
    [
      .. new[] { 0f, x - s }.SelectMany(cx =>
        new[] { 0f, y - s }.SelectMany(cy =>
          new[] { 0f, z - s }.SelectMany(cz =>
            Box([cx, cy, cz], [cx + s, cy + s, cz + s])
          )
        )
      ),
    ];
  }

  // A round bar along x, 16 voxels long and 5 across, in 48 sides.
  private static List<Triangle> Bar() {
    const int sides = 48;
    const float radius = 2.5f;
    float[] Ring(int k, float x) =>
      [
        x,
        radius + (radius * MathF.Cos(2f * MathF.PI * k / sides)),
        radius + (radius * MathF.Sin(2f * MathF.PI * k / sides)),
      ];
    var mesh = new List<Triangle>();
    for (int k = 0; k < sides; k++) {
      mesh.Add(Tri(Ring(k, 0f), Ring(k + 1, 0f), Ring(k, 16f)));
      mesh.Add(Tri(Ring(k + 1, 0f), Ring(k + 1, 16f), Ring(k, 16f)));
      mesh.Add(Tri(Ring(k, 0f), Ring(k + 1, 0f), [0f, radius, radius]));
      mesh.Add(Tri(Ring(k, 16f), Ring(k + 1, 16f), [16f, radius, radius]));
    }
    return mesh;
  }

  private static List<Triangle> Piece(string kind) =>
    kind == "round" ? Bar() : Box([0f, 0f, 0f], [16f, 4.01f, 16f]);

  private static (Vec3f Min, Vec3f Max) Bounds(IEnumerable<Triangle> mesh) {
    Vec3f[] corners = [.. mesh.SelectMany(t => new[] { t.A, t.B, t.C })];
    return (
      new Vec3f(
        corners.Min(c => c.X),
        corners.Min(c => c.Y),
        corners.Min(c => c.Z)
      ),
      new Vec3f(
        corners.Max(c => c.X),
        corners.Max(c => c.Y),
        corners.Max(c => c.Z)
      )
    );
  }

  private static (float X, float Y, float Z) Voxels(float[] m, Vec3f v) {
    (float x, float y, float z) = WorkbenchDrawingTests.Apply(m, v.X, v.Y, v.Z);
    return (16f * x, 16f * y, 16f * z);
  }

  // The z of every surface of the mesh along the ray through (x, y) parallel to z, in voxels.
  private static IEnumerable<float> Hits(
    List<(
      (float X, float Y, float Z) A,
      (float X, float Y, float Z) B,
      (float X, float Y, float Z) C
    )> placed,
    float x,
    float y
  ) {
    foreach (var (a, b, c) in placed) {
      float area = ((b.X - a.X) * (c.Y - a.Y)) - ((c.X - a.X) * (b.Y - a.Y));
      if (MathF.Abs(area) < 1e-6f)
        continue;
      float u = (((b.X - x) * (c.Y - y)) - ((c.X - x) * (b.Y - y))) / area;
      float v = (((c.X - x) * (a.Y - y)) - ((a.X - x) * (c.Y - y))) / area;
      float w = 1f - u - v;
      const float eps = -1e-4f;
      if (u >= eps && v >= eps && w >= eps)
        yield return (u * a.Z) + (v * b.Z) + (w * c.Z);
    }
  }

  private static (float[] From, float[] Size) Face(string name) {
    var elements = (JArray)
      JObject.Parse(File.ReadAllText(WorkbenchBuildTests.ShapePath()))[
        "elements"
      ]!;
    (_, float[] from, float[] size) = WorkbenchBuildTests.Find(
      elements,
      name,
      [0f, 0f, 0f]
    );
    return (from, size);
  }

  // The moving face's lower and upper edge on its front, turned with the leg by the angle, in voxels.
  private static ((float Y, float Z) Low, (float Y, float Z) High) MovingFace(
    float degrees
  ) {
    var elements = (JArray)
      JObject.Parse(File.ReadAllText(WorkbenchBuildTests.ShapePath()))[
        "elements"
      ]!;
    float[] pivot = WorkbenchBuildTests.Vec(
      WorkbenchBuildTests
        .Find(elements, "ViceLegMoving", [0f, 0f, 0f])
        .Element!["rotationOrigin"]
    );
    (float[] from, float[] size) = Face("ViceFaceMoving");
    float s = MathF.Sin(degrees * MathF.PI / 180f);
    float c = MathF.Cos(degrees * MathF.PI / 180f);
    (float Y, float Z) Turn(float y, float z) =>
      (
        pivot[1] + ((y - pivot[1]) * c) - ((z - pivot[2]) * s),
        pivot[2] + ((y - pivot[1]) * s) + ((z - pivot[2]) * c)
      );
    return (Turn(from[1], from[2]), Turn(from[1] + size[1], from[2]));
  }

  private static List<(
    (float X, float Y, float Z) A,
    (float X, float Y, float Z) B,
    (float X, float Y, float Z) C
  )> Place(List<Triangle> mesh, float[] m) =>
    [.. mesh.Select(t => (Voxels(m, t.A), Voxels(m, t.B), Voxels(m, t.C)))];

  /// <summary>How a held piece stands in the jaws, in voxels. Depth is how far below the fixed face's top edge that
  /// face bears on it, within 0.25 of its front. Height is the piece's. Room is how far short of the moving face's top
  /// edge the piece stays anywhere up that face, negative where it stands out past the edge; the leg's tilt, which puts
  /// the face's lower part inside a flat piece, is not counted.</summary>
  private static (float Depth, float Height, float Room) Grip(
    List<Triangle> mesh,
    float[] m,
    float degrees
  ) {
    var placed = Place(mesh, m);
    float[] heights =
    [
      .. placed.SelectMany(t => new[] { t.A.Y, t.B.Y, t.C.Y }),
    ];
    (float[] from, float[] size) = Face("ViceFaceFixed");
    float front = from[2] + size[2];
    float depth = 0f;
    for (float y = from[1]; depth == 0f && y <= from[1] + size[1]; y += 0.02f)
      for (float x = from[0]; x <= from[0] + size[0]; x += 0.04f)
        if (Hits(placed, x, y).Any(z => z <= front + 0.25f)) {
          depth = from[1] + size[1] - y;
          break;
        }

    var (low, high) = MovingFace(degrees);
    (float[] movingFrom, float[] movingSize) = Face("ViceFaceMoving");
    float top = heights.Max();
    float edge =
      low.Z
      + (
        (MathF.Min(high.Y, top - 1e-3f) - low.Y)
        / (high.Y - low.Y)
        * (high.Z - low.Z)
      );
    float room = float.MaxValue;
    for (float y = low.Y; y <= high.Y; y += 0.04f)
      for (
        float x = movingFrom[0];
        x <= movingFrom[0] + movingSize[0];
        x += 0.04f
      )
        foreach (float z in Hits(placed, x, y))
          room = MathF.Min(room, edge - z);
    return (depth, heights.Max() - heights.Min(), room);
  }

  /// <summary>How far each jaw face is from a piece held at a matrix and a leg angle, in voxels, read from the shipped
  /// shape: the fixed face's front plane against the piece's nearest surface anywhere in the face, and the moving
  /// face's top edge against the piece's farthest surface at that edge's height. Positive is a gap, negative a
  /// cut into the piece.</summary>
  internal static (float Fixed, float Moving) Gaps(
    List<Triangle> mesh,
    float[] m,
    float degrees
  ) {
    (float[] movingFrom, float[] movingSize) = Face("ViceFaceMoving");
    (float[] fixedFrom, float[] fixedSize) = Face("ViceFaceFixed");

    var placed = Place(mesh, m);
    float top = placed.Max(t =>
      MathF.Max(t.Item1.Y, MathF.Max(t.Item2.Y, t.Item3.Y))
    );

    float frontZ = fixedFrom[2] + fixedSize[2];
    float nearest = float.MaxValue;
    for (float x = fixedFrom[0]; x <= fixedFrom[0] + fixedSize[0]; x += 0.04f)
      for (float y = fixedFrom[1]; y <= fixedFrom[1] + fixedSize[1]; y += 0.04f)
        foreach (float z in Hits(placed, x, y))
          nearest = MathF.Min(nearest, z);

    var ((y0, z0), (y1, z1)) = MovingFace(degrees);
    float height = MathF.Min(y1, top - 1e-3f);
    float face = z0 + ((height - y0) / (y1 - y0) * (z1 - z0));
    float back = float.MinValue;
    for (
      float x = movingFrom[0];
      x <= movingFrom[0] + movingSize[0];
      x += 0.04f
    )
      foreach (float z in Hits(placed, x, height))
        back = MathF.Max(back, z);

    return (nearest - frontZ, face - back);
  }

  private static (float Fixed, float Moving) Closed(List<Triangle> mesh) {
    (Vec3f min, Vec3f max) = Bounds(mesh);
    float[] pose = Clamp(min, max, 0f);
    return Gaps(mesh, pose, JawAngle(mesh, pose));
  }

  // Fails when the moving leg is solved from the bounds at the faces' mid height: the round bar, narrower at the
  // faces' height than its bounds, then stands 0.4 voxel off at the face's top edge, and the flat blank 0.22.
  [Theory]
  [InlineData("round")]
  [InlineData("flat")]
  public void The_moving_faces_top_edge_meets_the_piece(string kind) {
    (_, float moving) = Closed(Piece(kind));

    Assert.InRange(moving, -0.01f, 0.05f);
  }

  // Fails when a piece with nothing within the faces' reach (0.2 voxel cubes at the corners of a 16 by 16 by 2 box,
  // short of the faces' 0.52) is not closed on by its depth across the jaws.
  [Fact]
  public void A_piece_out_of_the_faces_reach_is_closed_on_by_its_depth() {
    List<Triangle> mesh = Corners(16f, 16f, 2f);
    (Vec3f min, Vec3f max) = Bounds(mesh);

    Assert.Equal(JawAngle(2f), JawAngle(mesh, Clamp(min, max, 0f)), 3);
  }

  // Fails when the angle runs past the clip's last frame for a piece thicker than the vice opens.
  [Fact]
  public void A_piece_too_thick_for_the_vice_stands_at_the_clips_last_frame() {
    List<Triangle> mesh = Box([0f, 0f, 0f], [16f, 12f, 16f]);
    (Vec3f min, Vec3f max) = Bounds(mesh);

    Assert.Equal(ViceMaxAngle, JawAngle(mesh, Clamp(min, max, 0f)), 2);
  }

  // Fails when a pose holds a blank or part off a jaw face, above the jaws, or cut into one: the cast shaft at origin
  // height 18.625 is borne on 0.47 voxel of the face.
  [Fact]
  public void Every_vice_piece_is_held_between_the_jaws() {
    BenchShapes.Install();
    var wrong = new List<string>();
    int rows = 0;
    (float[] _, float[] face) = Face("ViceFaceFixed");
    foreach (
      ResolvedJob route in ViceRoutes
        .All(shared.World.World)
        .Where(r => ViceRoutes.PlaceOf(r) == AtVice)
    )
      foreach (bool done in new[] { false, true }) {
        ItemStack stack = (
          done ? route.Output.ResolvedItemStack! : route.Piece.ResolvedItemStack!
        ).Clone();
        List<Triangle> mesh = BenchPiece.Mesh(shared.World.Api, stack)!;
        float[] pose = ViceRoutes.Hold(route, done, 0f)!;
        float angle = JawAngle(mesh, pose);
        (float fixedGap, float moving) = Gaps(mesh, pose, angle);
        (float depth, float height, float room) = Grip(mesh, pose, angle);
        rows++;
        // A finished part shares its blank's pose, so it may stand 0.125 voxel into or off the fixed face.
        if (
          fixedGap < (done ? -0.13f : -0.01f)
          || fixedGap > (done ? 0.2f : 0.05f)
          || moving is < -0.01f or > 0.05f
          || room < -0.2f
          || depth < MathF.Min(face[1] / 2f, height) - 0.02f
        )
          wrong.Add(
            $"{stack.Collectible.Code.Path}: fixed {fixedGap:0.000}, moving {moving:0.000}, "
              + $"depth {depth:0.00}, height {height:0.0}, room {room:0.000}"
          );
      }

    Assert.True(rows > 0);
    Assert.True(wrong.Count == 0, string.Join(" ;; ", wrong));
  }
}
