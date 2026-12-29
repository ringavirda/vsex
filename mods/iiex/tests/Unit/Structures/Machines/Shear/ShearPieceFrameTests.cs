using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Forming;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using IronIndustryExpanded.BlockStructures.Forming.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The piece in the shear's nest against the shear's frame: every job's piece, laid by
/// <see cref="ShearPieceMesh.Lay"/> at <see cref="ShearPieceLayout.Seat"/>, in a copy of the shear's shape that holds what the
/// game draws with the blades fitted, so <c>exmod render</c> can draw it offline.</summary>
public class ShearPieceFrameTests {
  private static string OutDir =>
    Environment.GetEnvironmentVariable("EXMOD_SHEARPIECE_OUT")
    ?? Path.Combine(AppContext.BaseDirectory, "shearpiece-renders");

  private sealed record Case(
    string Name,
    JObject Mesh,
    JObject Shape,
    int CutsLeft,
    float Kept
  );

  private sealed record Laid(double[] Min, double[] Max, JObject Wrapper);

  // Item inputs are the rolled products, drawn from the element of the shape their definition selects.
  private static readonly Dictionary<
    string,
    (string Shape, string Element)
  > ItemMeshes = new() {
    ["iiex:merchantbar"] = ("iiex:forming/bloom", "MerchantBar"),
    ["iiex:platebar"] = ("iiex:forming/bloom", "PlateBar"),
    ["iiex:squarebar"] = ("iiex:forming/pile", "SquareBar"),
    ["iiex:smallsquare"] = ("iiex:forming/pile", "SmallSquare"),
  };

  private static IEnumerable<Case> Cases() {
    foreach (StrokeJob job in ShearStationTests.Cuts()) {
      string input = job.Input;
      int count = job.Count;
      if (input.StartsWith("iiex:stock-")) {
        StockForm form = StockFormRegistry.Shared.All[
          input["iiex:stock-".Length..]
        ];
        for (int cropped = 0; cropped < count; cropped++) {
          var piece = new WorkPiece(
            form,
            job.Stage!.Value,
            0f,
            job.Family,
            cropped
          );
          JObject mesh = MillPieceRenderShotTests.MeshElements(
            piece,
            out JObject shape
          );
          yield return new Case(
            $"{input}@{job.Stage!.Value}-cut{cropped}of{count}",
            mesh,
            shape,
            count - cropped,
            StockMesh.LengthKept(piece, count)
          );
        }
      } else {
        (string shapeCode, string element) = ItemMeshes[input];
        JObject shape = MillPieceRenderShotTests.LoadShape(shapeCode);
        JObject mesh = (JObject)
          MillPieceRenderShotTests
            .FindElement((JArray)shape["elements"]!, element)!
            .DeepClone();
        yield return new Case(input, mesh, shape, count, 1f);
      }
    }
  }

  // The shape the game draws with the blades fitted: the base, the cutter and the shafts stage's elements.
  private static JObject FittedShear() {
    JObject shape = MillPieceRenderShotTests.LoadShape("iiex:forming/shear");
    var kept = new JArray();
    foreach (JObject root in ((JArray)shape["elements"]!).OfType<JObject>()) {
      string name = (string)root["name"]!;
      if (name is "Base" or "CutterGroup")
        kept.Add(root);
      else if (Pruned(root, "") is { } shafts)
        kept.Add(shafts);
    }
    shape["elements"] = kept;
    shape.Remove("animations");
    return shape;
  }

  private static readonly string[] ShaftElements = DefinitionStages.Elements(
    BlockShear.Definitions("iiex").First(),
    "shafts"
  );

  private static JObject? Pruned(JObject e, string prefix) {
    string path = prefix + (string)e["name"]!;
    if (ShaftElements.Contains(path))
      return e;
    var children = new JArray(
      ((e["children"] as JArray) ?? [])
        .OfType<JObject>()
        .Select(c => Pruned(c, path + "/"))
        .Where(c => c != null)
    );
    if (children.Count == 0)
      return null;
    var copy = (JObject)e.DeepClone();
    copy["children"] = children;
    return copy;
  }

  // An element's cuboid in the shape's frame: the local box and the affine map from the frame into the element's own.
  private sealed record Box(
    string Path,
    double[] Size,
    double[] Origin,
    double[,] Inverse
  ) {
    public bool Contains(double[] p) {
      double[] d = [p[0] - Origin[0], p[1] - Origin[1], p[2] - Origin[2]];
      for (int i = 0; i < 3; i++) {
        double v =
          Inverse[i, 0] * d[0] + Inverse[i, 1] * d[1] + Inverse[i, 2] * d[2];
        if (v <= 0d || v >= Size[i])
          return false;
      }
      return true;
    }
  }

  // The blades' moving half: its static pose is the raised one, and the strokes bring it down onto the piece.
  private const string MovingBlade = "CutterGroup/CutterMass/";

  // Rotation of an element about its rotation origin, as the game turns it: X, then Y, then Z, in degrees.
  private static double[,] Turn(JObject e) {
    double rx = ((double?)e["rotationX"] ?? 0d) * Math.PI / 180d;
    double ry = ((double?)e["rotationY"] ?? 0d) * Math.PI / 180d;
    double rz = ((double?)e["rotationZ"] ?? 0d) * Math.PI / 180d;
    double[,] x =
    {
      { 1, 0, 0 },
      { 0, Math.Cos(rx), -Math.Sin(rx) },
      { 0, Math.Sin(rx), Math.Cos(rx) },
    };
    double[,] y =
    {
      { Math.Cos(ry), 0, Math.Sin(ry) },
      { 0, 1, 0 },
      { -Math.Sin(ry), 0, Math.Cos(ry) },
    };
    double[,] z =
    {
      { Math.Cos(rz), -Math.Sin(rz), 0 },
      { Math.Sin(rz), Math.Cos(rz), 0 },
      { 0, 0, 1 },
    };
    return Mul(z, Mul(y, x));
  }

  private static double[,] Mul(double[,] a, double[,] b) {
    var c = new double[3, 3];
    for (int i = 0; i < 3; i++)
      for (int j = 0; j < 3; j++)
        for (int k = 0; k < 3; k++)
          c[i, j] += a[i, k] * b[k, j];
    return c;
  }

  private static double[,] Invert(double[,] m) {
    double det =
      m[0, 0] * (m[1, 1] * m[2, 2] - m[1, 2] * m[2, 1])
      - m[0, 1] * (m[1, 0] * m[2, 2] - m[1, 2] * m[2, 0])
      + m[0, 2] * (m[1, 0] * m[2, 1] - m[1, 1] * m[2, 0]);
    var r = new double[3, 3];
    for (int i = 0; i < 3; i++)
      for (int j = 0; j < 3; j++) {
        int i1 = (j + 1) % 3,
          i2 = (j + 2) % 3,
          j1 = (i + 1) % 3,
          j2 = (i + 2) % 3;
        r[i, j] = (m[i1, j1] * m[i2, j2] - m[i1, j2] * m[i2, j1]) / det;
      }
    return r;
  }

  // Every cuboid under <e> with the transform of its chain: a point p of the element's frame lands at t + m * p.
  private static IEnumerable<Box> Boxes(
    JObject e,
    double[,] m,
    double[] t,
    string prefix
  ) {
    string path = prefix + (string)e["name"]!;
    double[] from = MillPieceRenderShotTests.Vec(e["from"], 0d);
    double[] to = MillPieceRenderShotTests.Vec(e["to"], 0d);
    double[] origin = MillPieceRenderShotTests.Vec(e["rotationOrigin"], 0d);
    double[] scale = MillPieceRenderShotTests.Scale(e);
    double[,] own = Mul(
      Turn(e),
      new double[,]
      {
        { scale[0], 0, 0 },
        { 0, scale[1], 0 },
        { 0, 0, scale[2] },
      }
    );
    // p -> origin + own * (p + from - origin), then the parent's.
    double[] shift =
    [
      .. Enumerable.Range(0, 3).Select(i => from[i] - origin[i]),
    ];
    double[,] all = Mul(m, own);
    double[] t2 = new double[3];
    for (int i = 0; i < 3; i++) {
      double v =
        origin[0] * m[i, 0] + origin[1] * m[i, 1] + origin[2] * m[i, 2];
      for (int k = 0; k < 3; k++)
        v += all[i, k] * shift[k];
      t2[i] = t[i] + v;
    }
    double[] size = [to[0] - from[0], to[1] - from[1], to[2] - from[2]];
    if (size.Any(s => s > 0d))
      yield return new Box(path, size, t2, Invert(all));
    foreach (
      JObject child in ((e["children"] as JArray) ?? []).OfType<JObject>()
    )
      foreach (Box box in Boxes(child, all, t2, path + "/"))
        yield return box;
  }

  private static List<Box> FrameBoxes(JObject shape) =>
    [
      .. ((JArray)shape["elements"]!)
        .OfType<JObject>()
        .SelectMany(e =>
          Boxes(
            e,
            new double[,]
            {
              { 1, 0, 0 },
              { 0, 1, 0 },
              { 0, 0, 1 },
            },
            [0, 0, 0],
            ""
          )
        ),
    ];

  // Lays the case's mesh the way the renderer does: ShearPieceMesh.Lay on a box of its bounds, then the seat.
  private static Laid Place(Case c) {
    (double[] min, double[] max) = MillPieceRenderShotTests.Bounds(c.Mesh);
    double[] centre =
    [
      .. Enumerable.Range(0, 3).Select(i => (min[i] + max[i]) / 2d),
    ];
    double[] extent = [.. Enumerable.Range(0, 3).Select(i => max[i] - min[i])];
    int longest = Array.IndexOf(extent, extent.Max());
    double[] scale = [1d, 1d, 1d];
    scale[longest] = c.Kept;
    double[] half =
    [
      .. Enumerable.Range(0, 3).Select(i => extent[i] * scale[i] / 2d),
    ];

    var box = new MeshData(8, 0);
    foreach (int mask in Enumerable.Range(0, 8))
      box.AddVertex(
        (float)((centre[0] + ((mask & 1) == 0 ? -half[0] : half[0])) / 16d),
        (float)((centre[1] + ((mask & 2) == 0 ? -half[1] : half[1])) / 16d),
        (float)((centre[2] + ((mask & 4) == 0 ? -half[2] : half[2])) / 16d),
        0f,
        0f
      );
    MeshData laid = ShearPieceMesh.Lay(box, c.CutsLeft);

    ShearPiecePlacement at = ShearPieceLayout.Seat;
    double[] offset = [at.X - 8d, at.Y, at.Z - 8d];
    double[] lo = [double.MaxValue, double.MaxValue, double.MaxValue];
    double[] hi = [double.MinValue, double.MinValue, double.MinValue];
    for (int i = 0; i < laid.VerticesCount; i++)
      for (int a = 0; a < 3; a++) {
        lo[a] = Math.Min(lo[a], laid.xyz[i * 3 + a] * 16d + offset[a]);
        hi[a] = Math.Max(hi[a], laid.xyz[i * 3 + a] * 16d + offset[a]);
      }
    double[] at3 =
    [
      .. Enumerable.Range(0, 3).Select(i => (lo[i] + hi[i]) / 2d),
    ];

    JObject inner = new() {
      ["name"] = "ShearPieceScale",
      ["from"] = new JArray(0, 0, 0),
      ["to"] = new JArray(0, 0, 0),
      ["rotationOrigin"] = new JArray(centre[0], centre[1], centre[2]),
      ["scaleX"] = scale[0],
      ["scaleY"] = scale[1],
      ["scaleZ"] = scale[2],
      ["faces"] = new JObject(),
      ["children"] = new JArray(c.Mesh),
    };
    bool turned = extent[0] * scale[0] > extent[2] * scale[2];
    JObject wrapper = new() {
      ["name"] = "ShearPiece",
      ["from"] = new JArray(
        at3[0] - centre[0],
        at3[1] - centre[1],
        at3[2] - centre[2]
      ),
      ["to"] = new JArray(
        at3[0] - centre[0],
        at3[1] - centre[1],
        at3[2] - centre[2]
      ),
      ["rotationOrigin"] = new JArray(at3[0], at3[1], at3[2]),
      ["rotationY"] = turned ? 90 : 0,
      ["faces"] = new JObject(),
      ["children"] = new JArray(inner),
    };
    return new Laid(lo, hi, wrapper);
  }

  // The piece's volume inside the element in cubic voxels, and the z span it covers, by a grid of sample points.
  private static (double Volume, double ZMin, double ZMax) Overlap(
    Laid laid,
    Box b
  ) {
    const int nx = 3,
      ny = 8;
    double dz = 0.25;
    int nz = (int)Math.Ceiling((laid.Max[2] - laid.Min[2]) / dz);
    double sx = (laid.Max[0] - laid.Min[0]) / nx;
    double sy = (laid.Max[1] - laid.Min[1]) / ny;
    double sz = (laid.Max[2] - laid.Min[2]) / nz;
    int hits = 0;
    double zMin = double.MaxValue,
      zMax = double.MinValue;
    for (int k = 0; k < nz; k++)
      for (int i = 0; i < nx; i++)
        for (int j = 0; j < ny; j++) {
          double[] p =
          [
            laid.Min[0] + (i + 0.5) * sx,
        laid.Min[1] + (j + 0.5) * sy,
        laid.Min[2] + (k + 0.5) * sz,
      ];
          if (!b.Contains(p))
            continue;
          hits++;
          zMin = Math.Min(zMin, p[2]);
          zMax = Math.Max(zMax, p[2]);
        }
    return (hits * sx * sy * sz, zMin, zMax);
  }

  private static string Describe(Laid laid, Box b) {
    (double volume, double zMin, double zMax) = Overlap(laid, b);
    return $"{b.Path} {volume:0.###} vx3 over z {zMin:0.##}..{zMax:0.##}";
  }

  // Fails when a piece of any job, at any crop, lies through an element of the frame: the nest seat then sits the piece
  // into the table, the rails or the blade along some of its length.
  [Fact]
  public void A_piece_clears_the_frame_for_its_whole_length_for_every_job() {
    List<Box> frame = FrameBoxes(FittedShear());
    Assert.NotEmpty(frame);
    var hits = new List<string>();
    foreach (Case c in Cases()) {
      Laid laid = Place(c);
      foreach (Box b in frame.Where(b => !b.Path.StartsWith(MovingBlade)))
        if (Overlap(laid, b).Volume > 0d)
          hits.Add($"{c.Name}: {Describe(laid, b)}");
    }
    Assert.True(hits.Count == 0, string.Join("\n", hits));
  }

  // Writes the shear with a piece in its nest for each case the sheet shows, and the table of every job's piece against
  // every frame element.
  [Fact]
  public void Shots_write_the_shear_with_the_piece_in_the_nest() {
    Directory.CreateDirectory(OutDir);
    JObject fitted = FittedShear();
    List<Box> frame = FrameBoxes(fitted);
    var table = new StringBuilder();
    table.AppendLine(
      "case\tpiece x\tpiece y\tpiece z\tfrom the frame\toverlap"
    );
    foreach (Case c in Cases()) {
      Laid laid = Place(c);
      string span = string.Join(
        "\t",
        Enumerable
          .Range(0, 3)
          .Select(i => $"{laid.Min[i]:0.##}..{laid.Max[i]:0.##}")
      );
      var hits = frame.Where(b => Overlap(laid, b).Volume > 0d).ToList();
      table.AppendLine(
        $"{c.Name}\t{span}\t{string.Join(" | ", hits.Select(b => Describe(laid, b) + (b.Path.StartsWith(MovingBlade) ? " (moving blade)" : "")))}"
      );

      string file = c.Name.Replace(':', '-').Replace('@', '-');
      JObject shape = (JObject)fitted.DeepClone();
      ((JArray)shape["elements"]!).Add(laid.Wrapper);
      MillPieceRenderShotTests.MergeTextures(shape, c.Shape);
      File.WriteAllText(
        Path.Combine(OutDir, $"shear-{file}.json"),
        shape.ToString()
      );
    }
    File.WriteAllText(Path.Combine(OutDir, "overlap.tsv"), table.ToString());
  }
}
