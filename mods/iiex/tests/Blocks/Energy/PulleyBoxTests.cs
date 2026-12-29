using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Reads <c>shaft-pulley1.json</c> and <c>shaft-pulley2.json</c> and checks the selection boxes of a fitted
/// pulley against the drawn rim, crown, spokes, lugs and hub: a size 1 pulley's cell is one box round its drawing, a
/// size 2 pulley's own cell is the shaft's bar and a slab as deep as the hub, each ring cell is one box, the half or
/// quarter toward the hub as deep as the rim, and the boxes cover the drawn parts.</summary>
public class PulleyBoxTests {
  private const double Cover = 0.1;
  private static readonly string[] Drawn =
  [
    "Rim",
    "Crown",
    "Spoke",
    "RimLug",
    "HubLug",
    "HubMain",
  ];

  private sealed record Part(string Kind, double[] M, double[] Size) {
    public IEnumerable<double[]> Points(double step) {
      foreach (double x in Steps(Size[0], step))
        foreach (double y in Steps(Size[1], step))
          foreach (double z in Steps(Size[2], step))
            yield return
            [
              M[0] * x + M[1] * y + M[2] * z + M[3],
          M[4] * x + M[5] * y + M[6] * z + M[7],
          M[8] * x + M[9] * y + M[10] * z + M[11],
        ];
    }

    public double Distance(double[] p) {
      double dx = p[0] - M[3],
        dy = p[1] - M[7],
        dz = p[2] - M[11];
      double[] local =
      [
        M[0] * dx + M[4] * dy + M[8] * dz,
        M[1] * dx + M[5] * dy + M[9] * dz,
        M[2] * dx + M[6] * dy + M[10] * dz,
      ];
      double sum = 0;
      for (int i = 0; i < 3; i++) {
        double d = Math.Max(Math.Max(-local[i], local[i] - Size[i]), 0);
        sum += d * d;
      }
      return Math.Sqrt(sum);
    }
  }

  private static IEnumerable<double> Steps(double size, double step) {
    if (size <= step) {
      yield return size / 2;
      yield break;
    }
    for (double v = step / 2; v < size; v += step)
      yield return v;
  }

  private static double[] Mul(double[] a, double[] b) {
    double[] r = new double[16];
    for (int i = 0; i < 4; i++)
      for (int j = 0; j < 4; j++)
        for (int k = 0; k < 4; k++)
          r[i * 4 + j] += a[i * 4 + k] * b[k * 4 + j];
    return r;
  }

  private static double[] Translate(double x, double y, double z) =>
    [1, 0, 0, x, 0, 1, 0, y, 0, 0, 1, z, 0, 0, 0, 1];

  private static double[] Rotate(int axis, double degrees) {
    double c = Math.Cos(degrees * Math.PI / 180),
      s = Math.Sin(degrees * Math.PI / 180);
    int i = (axis + 1) % 3,
      j = (axis + 2) % 3;
    double[] m = Translate(0, 0, 0);
    m[i * 4 + i] = c;
    m[i * 4 + j] = -s;
    m[j * 4 + i] = s;
    m[j * 4 + j] = c;
    return m;
  }

  private static double[] Vec(JToken? token, double fallback = 0) =>
    token == null
      ? [fallback, fallback, fallback]
      : token.Select(v => (double)v).ToArray();

  private static void Flatten(
    JArray elements,
    double[] parent,
    string path,
    List<Part> parts
  ) {
    foreach (JToken element in elements) {
      string name = (string)element["name"]!;
      double[] origin = Vec(element["rotationOrigin"]);
      double[] m = Mul(parent, Translate(origin[0], origin[1], origin[2]));
      string[] keys = ["rotationX", "rotationY", "rotationZ"];
      for (int axis = 0; axis < 3; axis++)
        if (element[keys[axis]] != null)
          m = Mul(m, Rotate(axis, (double)element[keys[axis]]!));
      m = Mul(m, Translate(-origin[0], -origin[1], -origin[2]));
      double[] from = Vec(element["from"]),
        to = Vec(element["to"]);
      double[] size = [to[0] - from[0], to[1] - from[1], to[2] - from[2]];
      m = Mul(m, Translate(from[0], from[1], from[2]));
      string full = path + "/" + name;
      string kind = name.TrimEnd(
        '0',
        '1',
        '2',
        '3',
        '4',
        '5',
        '6',
        '7',
        '8',
        '9'
      );
      if (Drawn.Contains(kind) && size.Min() > 0 && !full.Contains("Shaft"))
        parts.Add(new Part(kind, m, size));
      if (element["children"] is JArray children)
        Flatten(children, m, full, parts);
    }
  }

  private static List<Part> DrawnParts(int size) {
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Root,
          $"mods/iiex/assets/iiex/shapes/mpenergy/shaft-pulley{size}.json"
        )
      )
    );
    List<Part> parts = [];
    Flatten((JArray)shape["elements"]!, Translate(0, 0, 0), "", parts);
    return parts;
  }

  private static (float RotX, float RotY) Turn(string orientation) =>
    orientation switch {
      "we" => (0f, 90f),
      "ud" => (90f, 0f),
      _ => (0f, 0f),
    };

  // A box of a cell at offset from the shaft cell, in voxels of the ns frame about the shaft cell.
  private static double[][] InNsFrame(
    Cuboidf[] boxes,
    Vec3i offset,
    string orientation
  ) {
    (float rotX, float rotY) = Turn(orientation);
    Vec3d pivot = new(0.5, 0.5, 0.5);
    return
    [
      .. boxes.Select(b =>
      {
        Cuboidf turned = new Cuboidf(
          b.X1 + offset.X,
          b.Y1 + offset.Y,
          b.Z1 + offset.Z,
          b.X2 + offset.X,
          b.Y2 + offset.Y,
          b.Z2 + offset.Z
        ).RotatedCopy(-rotX, -rotY, 0f, pivot);
        return new double[]
        {
          turned.X1 * 16,
          turned.Y1 * 16,
          turned.Z1 * 16,
          turned.X2 * 16,
          turned.Y2 * 16,
          turned.Z2 * 16,
        };
      }),
    ];
  }

  private static void AssertCovers(int size, IReadOnlyList<double[]> boxes) {
    foreach (Part part in DrawnParts(size))
      foreach (double[] p in part.Points(0.25)) {
        Assert.True(
          boxes.Any(b =>
            p[0] >= b[0] - Cover
            && p[0] <= b[3] + Cover
            && p[1] >= b[1] - Cover
            && p[1] <= b[4] + Cover
            && p[2] >= b[2] - Cover
            && p[2] <= b[5] + Cover
          ),
          $"drawn point ({p[0]:0.##}, {p[1]:0.##}, {p[2]:0.##}) is outside every box"
        );
      }
  }

  private static double[][] CentreBoxes(int size) {
    var rig = new PulleyTests.Rig();
    Block block = rig.World.World.GetBlock(
      new AssetLocation($"iiex:mpenergy-shaft-pulley{size}-ns")
    );
    block.OnLoaded(rig.World.Api);
    Assert.Equal(block.SelectionBoxes, block.CollisionBoxes);
    return
    [
      .. block.SelectionBoxes.Select(b =>
        new[]
        {
          Voxels(b.X1),
          Voxels(b.Y1),
          Voxels(b.Z1),
          Voxels(b.X2),
          Voxels(b.Y2),
          Voxels(b.Z2),
        }
      ),
    ];
  }

  private static double Voxels(float cells) => Math.Round(cells * 16.0, 3);

  // The bounds of the drawn parts of the given kinds, of every drawn part when none is named, in voxels.
  private static (double[] Min, double[] Max) Bounds(
    int size,
    params string[] kinds
  ) {
    List<double[]> points =
    [
      .. DrawnParts(size)
        .Where(p => kinds.Length == 0 || kinds.Contains(p.Kind))
        .SelectMany(p => p.Points(0.25)),
    ];
    return (
      [.. Enumerable.Range(0, 3).Select(a => points.Min(p => p[a]))],
      [.. Enumerable.Range(0, 3).Select(a => points.Max(p => p[a]))]
    );
  }

  private static void AssertDepth(
    double[] box,
    (double[] Min, double[] Max) drawn
  ) {
    Assert.InRange(box[2], drawn.Min[2] - 0.5, drawn.Min[2] + Cover);
    Assert.InRange(box[5], drawn.Max[2] - Cover, drawn.Max[2] + 0.5);
  }

  // Fails when a ring cell has a second box (mutant: a row doubled), more than its half or quarter (mutant: a corner
  // row the whole cell) or not the rim's depth (mutant: a row the whole cell along the axis).
  [Theory]
  [InlineData("ns")]
  [InlineData("we")]
  [InlineData("ud")]
  public void Each_ring_cell_is_the_half_or_quarter_toward_the_hub(
    string orientation
  ) {
    var rig = new PulleyTests.Rig(orientation);
    rig.Click(rig.Stack(2));
    (double[] Min, double[] Max) rim = Bounds(2, "Rim");
    List<double[]> ring = [];

    foreach (BlockPos cell in BEBehaviorPulley.RingCells(rig.Pos, orientation)) {
      Cuboidf[] cellBoxes = rig
        .World.GetBlock(cell)
        .GetSelectionBoxes(rig.World.Accessor, cell);
      double[] box = Assert.Single(
        InNsFrame(
          cellBoxes,
          new Vec3i(cell.X - rig.Pos.X, cell.Y - rig.Pos.Y, cell.Z - rig.Pos.Z),
          orientation
        )
      );
      for (int axis = 0; axis < 2; axis++) {
        int c = (int)Math.Floor((box[axis] + box[axis + 3]) / 32);
        Assert.Equal(c < 0 ? 16 * c + 8 : 16 * c, box[axis], 2);
        Assert.Equal(c > 0 ? 16 * c + 8 : 16 * c + 16, box[axis + 3], 2);
      }
      AssertDepth(box, rim);
      ring.Add(box);
    }

    Assert.Equal(8, ring.Count);
    AssertCovers(2, [.. ring, .. CentreBoxes(2)]);
  }

  // Fails when the pulley's load leaves the ring fillers' saved boxes as they are.
  [Theory]
  [InlineData("ns")]
  [InlineData("we")]
  [InlineData("ud")]
  public void A_ring_fitted_under_an_older_table_answers_the_current_one_on_load(
    string orientation
  ) {
    var rig = new PulleyTests.Rig(orientation);
    rig.Click(rig.Stack(2));
    Cuboidf[] stale =
    [
      new(0f, 0f, 0f, 1f, 1f, 1f),
      new(0f, 0f, 0f, 0.5f, 0.5f, 0.5f),
    ];
    foreach (BlockPos cell in BEBehaviorPulley.RingCells(rig.Pos, orientation))
      (
        (BlockEntityStructureFiller)rig.World.GetBlockEntity(cell)!
      ).CollisionBoxes = stale;
    var tree = new TreeAttribute();
    rig.Be.ToTreeAttributes(tree);

    rig.Pulley.FromTreeAttributes(tree, rig.World.World);
    rig.Pulley.Initialize(rig.World.Api, new JsonObject(JToken.Parse("{}")));

    foreach (BlockPos cell in BEBehaviorPulley.RingCells(rig.Pos, orientation)) {
      Cuboidf want = Assert.Single(
        ShaftFittings.Ring(
          "pulley2",
          orientation,
          new Vec3i(cell.X - rig.Pos.X, cell.Y - rig.Pos.Y, cell.Z - rig.Pos.Z)
        )
      );
      Block block = rig.World.GetBlock(cell);
      Assert.Equal(
        want,
        Assert.Single(block.GetSelectionBoxes(rig.World.Accessor, cell))
      );
      Assert.Equal(
        want,
        Assert.Single(block.GetCollisionBoxes(rig.World.Accessor, cell))
      );
    }
  }

  // Fails when the size 1 pulley's cell has more than one box (mutant: the shaft's bar added to its row), or its box
  // stands off the pulley drawn in that cell (mutant: the row the whole cell along the axis).
  [Fact]
  public void The_size_1_pulley_cell_is_one_box_round_its_drawing() {
    double[] box = Assert.Single(CentreBoxes(1));
    (double[] Min, double[] Max) drawn = Bounds(1);

    for (int axis = 0; axis < 3; axis++) {
      Assert.InRange(box[axis], drawn.Min[axis] - 0.5, drawn.Min[axis] + Cover);
      Assert.InRange(
        box[axis + 3],
        drawn.Max[axis] - Cover,
        drawn.Max[axis] + 0.5
      );
    }
  }

  // Fails on a third box (mutant: a spoke row back), no shaft bar (mutant: its row dropped), or a slab off the hub's
  // depth or the cell's plane (mutants: the slab the whole cell along the axis; the slab the hub's width across).
  [Fact]
  public void The_size_2_middle_cell_is_the_shafts_bar_and_a_slab_as_deep_as_the_hub() {
    double[][] boxes = CentreBoxes(2);
    Assert.Equal(2, boxes.Length);

    Assert.Contains(
      boxes,
      b => b.SequenceEqual(new double[] { 5, 5, 0, 11, 11, 16 })
    );
    double[] slab = Assert.Single(boxes, b => b[2] > 0);
    Assert.Equal(
      new double[] { 0, 0, 16, 16 },
      new[] { slab[0], slab[1], slab[3], slab[4] }
    );
    AssertDepth(slab, Bounds(2, "HubMain", "HubLug"));
  }

  // Fails when a fitting whose layout file is missing throws as its block loads, says nothing, or loses its boxes
  // (mutant: Apply catches no LayoutException).
  [Fact]
  public void A_fitting_without_its_layout_is_logged_and_keeps_its_boxes() {
    var world = new TestWorld();
    world.Log.Expect(EnumLogType.Error, "shaft-none");
    Cuboidf[] own = [new(0f, 0f, 0f, 1f, 0.5f, 1f)];
    var block = new Block { CollisionBoxes = own, SelectionBoxes = own };

    ShaftFittings.Apply(world.Api, block, "none");

    Assert.Contains(world.Log.Errors, line => line.Contains("shaft-none"));
    Assert.Same(own, block.CollisionBoxes);
    Assert.Same(own, block.SelectionBoxes);
    Assert.Empty(ShaftFittings.Ring("none", "ns", new Vec3i(1, 0, 0)));
  }
}
