using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The boxes of the placed blower at every stage of its build, held against its drawing.</summary>
public class BoxTests : LoadedTest {
  // Fewer voxels than this are not a part.
  private const int Part = 8;

  // Voxels a face of an interim box may stand off the drawing inside it.
  private const int Slack = 2;

  private sealed record Box(Vec3i At, Cuboidi Voxels) {
    public override string ToString() =>
      $"({At.X},{At.Y},{At.Z}) [{Voxels.X1},{Voxels.Y1},{Voxels.Z1},"
      + $"{Voxels.X2},{Voxels.Y2},{Voxels.Z2}]";
  }

  // Fails when a box of the layout loses its `stage`, or a cell loses its `collision`.
  [Fact]
  public void An_unfinished_blower_has_boxes_only_where_a_part_stands() {
    var layout = Layout();
    var drawn = Drawn(layout);
    var cells = Built(layout);
    var faults = new List<string>();
    var own = layout["cells"]!.Select(At).ToHashSet();

    for (int stage = 0; stage < cells.Count; stage++) {
      var voxels = drawn.Take(stage + 1).SelectMany(v => v).ToHashSet();
      var boxed = new HashSet<Vec3i>();
      foreach (var (kind, box) in cells[stage]) {
        boxed.Add(box.At);
        var held = voxels.Where(v => Holds(box, v)).ToList();
        if (held.Count < Part)
          faults.Add($"{stage} {kind} {box} holds {held.Count} drawn voxels");
        else if (Interim(layout, box, kind, stage) && Off(box, held) > Slack)
          faults.Add(
            $"{stage} {kind} {box} is {Off(box, held)} off the drawing"
          );
      }
      // The drawing reaches past the structure in places, and only its own cells take a box.
      foreach (var cell in voxels.GroupBy(Cell).Where(g => g.Count() >= Part))
        if (own.Contains(cell.Key) && !boxed.Contains(cell.Key))
          faults.Add(
            $"{stage} {cell.Key} draws {cell.Count()} voxels and has no box"
          );
    }

    Assert.True(faults.Count == 0, string.Join("\n", faults));
  }

  // Fails when a finished size of the layout changes.
  [Fact]
  public void The_finished_blower_has_plain_boxes() {
    var layout = Layout();
    var last = Built(layout)[^1];
    var expected = layout["cells"]!
      .SelectMany(c => Finished(At(c)))
      .Select(b => b.ToString())
      .Order()
      .ToList();

    foreach (string kind in new[] { "collision", "selection" })
      Assert.Equal(
        expected,
        last.Where(b => b.Kind == kind).Select(b => b.Box.ToString()).Order()
      );
  }

  // A finished box stands from the stage that draws the last part inside it, or from a stage named here.
  // Fails when a finished box of the layout loses its `stage` or takes an earlier one.
  [Fact]
  public void A_finished_box_does_not_stand_before_its_last_part() {
    var layout = Layout();
    var drawn = Drawn(layout);
    var cells = Built(layout);
    var names = layout["stages"]!.Select(s => (string)s["name"]!).ToList();
    var faults = new List<string>();

    foreach (var (kind, box) in cells[^1]) {
      int from = cells.FindIndex(c =>
        c.Any(b => b.Kind == kind && b.Box.ToString() == box.ToString())
      );
      int last = drawn.FindLastIndex(v => v.Count(p => Holds(box, p)) >= Part);
      string? early = (box.At.X, box.At.Y, box.At.Z) switch {
        (2 or 3, 0, 0) => "crank",
        (2 or 3, 2, 0) => "rods",
        (_, 2, _) => "deck",
        _ => null,
      };
      if (from < last && names[from] != early)
        faults.Add(
          $"{kind} {box} stands from {names[from]}, drawn until {names[last]}"
        );
    }

    Assert.True(faults.Count == 0, string.Join("\n", faults));
  }

  private static IEnumerable<Box> Finished(Vec3i at) {
    int[][] boxes = (at.X, at.Y, at.Z) switch {
      (4, 0, 0) =>
      [
        [0, 0, 0, 8, 16, 16],
        [8, 3, 0, 14, 26, 23],
      ],
      (4, 0, 1) =>
      [
        [0, 0, 0, 8, 16, 16],
        [8, 4, 4, 13, 12, 12],
      ],
      (5, 0, 1) =>
      [
        [-3, 0, 0, 16, 4, 16],
        [-3, 4, 2, 16, 12, 14],
      ],
      _ =>
      [
        [
          0,
          0,
          at.Z == -1 ? 7 : 0,
          at.X == 4 ? 8 : 16,
          16,
          at.Z == 1 && at.Y > 2 ? 7 : 16,
        ],
      ],
    };
    return boxes.Select(b => new Box(
      at,
      new Cuboidi(b[0], b[1], b[2], b[3], b[4], b[5])
    ));
  }

  // The boxes of every cell of the layout, after each stage from the placed bed on.
  private List<List<(string Kind, Box Box)>> Built(JObject layout) {
    TestWorld world = World;
    var (player, pos) = BuildingTests.Place(world);
    var found = new List<List<(string, Box)>> { Read(world, layout, pos) };
    foreach (var stage in BuildingTests.Stages) {
      BuildingTests.Pay(world, player, pos, stage);
      found.Add(Read(world, layout, pos));
    }
    Assert.Equal(((JArray)layout["stages"]!).Count, found.Count);
    return found;
  }

  private static List<(string, Box)> Read(
    TestWorld world,
    JObject layout,
    BlockPos pos
  ) {
    var found = new List<(string, Box)>();
    foreach (JToken cell in layout["cells"]!) {
      Vec3i at = At(cell);
      BlockPos there = pos.AddCopy(at.X, at.Y, at.Z);
      var block = world.GetBlock(there);
      foreach (
        var (kind, boxes) in new[]
        {
          ("collision", block.GetCollisionBoxes(world.Accessor, there)),
          ("selection", block.GetSelectionBoxes(world.Accessor, there)),
        }
      )
        foreach (Cuboidf b in boxes ?? [])
          found.Add(
            (
              kind,
              new Box(
                at,
                new Cuboidi(
                  Voxel(b.X1),
                  Voxel(b.Y1),
                  Voxel(b.Z1),
                  Voxel(b.X2),
                  Voxel(b.Y2),
                  Voxel(b.Z2)
                )
              )
            )
          );
    }
    return found;
  }

  private static int Voxel(float blocks) => (int)MathF.Round(blocks * 16);

  private static JObject Layout() =>
    JObject.Parse(Asset("layouts/blower/blower.json"));

  private static string Path(string asset) =>
    System.IO.Path.Combine(RepoPaths.Mod("bbm"), "assets", "bbm", asset);

  private static string Asset(string asset) => File.ReadAllText(Path(asset));

  // The voxels each stage of the layout draws, from the principal cell's corner.
  private static List<HashSet<(int X, int Y, int Z)>> Drawn(JObject layout) {
    var elements = ShapeExtents.Surfaces(
      Path("shapes/block/blower.json"),
      0.5f
    );
    return layout["stages"]!
      .Select(stage => {
        var names = stage["elements"]!.Select(n => (string)n!).ToHashSet();
        var voxels = new HashSet<(int, int, int)>();
        foreach (var element in elements) {
          // A grouping element has no surface.
          if (
            !names.Contains(element.Path.Split('/')[0])
            || Enumerable
              .Range(0, 3)
              .Count(a =>
                element.Points.Max(p => p[a]) - element.Points.Min(p => p[a])
                > 0.01f
              ) < 2
          )
            continue;
          // Nudged an eighth of a voxel inward, so a voxel the element only grazes does not count.
          foreach (float[] point in element.Points) {
            int[] v =
            [
              .. Enumerable
                .Range(0, 3)
                .Select(a =>
                  (int)
                    MathF.Floor(
                      point[a]
                        + Math.Clamp(
                          element.Middle[a] - point[a],
                          -0.125f,
                          0.125f
                        )
                    )
                ),
            ];
            voxels.Add((v[0], v[1], v[2]));
          }
        }
        return voxels;
      })
      .ToList();
  }

  private static Vec3i At(JToken cell) =>
    new((int)cell["at"]![0]!, (int)cell["at"]![1]!, (int)cell["at"]![2]!);

  private static Vec3i Cell((int X, int Y, int Z) voxel) =>
    new(voxel.X >> 4, voxel.Y >> 4, voxel.Z >> 4);

  private static bool Holds(Box box, (int X, int Y, int Z) voxel) {
    int x = voxel.X - 16 * box.At.X;
    int y = voxel.Y - 16 * box.At.Y;
    int z = voxel.Z - 16 * box.At.Z;
    Cuboidi b = box.Voxels;
    return x >= b.X1
      && x < b.X2
      && y >= b.Y1
      && y < b.Y2
      && z >= b.Z1
      && z < b.Z2;
  }

  // A box the layout ends at a later stage.
  private static bool Interim(JObject layout, Box box, string kind, int stage) {
    var names = layout["stages"]!.Select(s => (string)s["name"]!).ToList();
    JToken cell = layout["cells"]!.Single(c => At(c).Equals(box.At));
    return cell[kind] is { } rows
      && rows.Any(row =>
        row["until"] is { } until
        && names.IndexOf((string)until!) > stage
        && names.IndexOf((string?)row["stage"] ?? names[0]) <= stage
        && row["box"]!
          .Select(n => (int)n!)
          .SequenceEqual([
            box.Voxels.X1,
            box.Voxels.Y1,
            box.Voxels.Z1,
            box.Voxels.X2,
            box.Voxels.Y2,
            box.Voxels.Z2,
          ])
      );
  }

  // How far the widest face of a box stands off the voxels inside it.
  private static int Off(Box box, List<(int X, int Y, int Z)> held) {
    Cuboidi b = box.Voxels;
    return new[]
    {
      held.Min(v => v.X) - 16 * box.At.X - b.X1,
      held.Min(v => v.Y) - 16 * box.At.Y - b.Y1,
      held.Min(v => v.Z) - 16 * box.At.Z - b.Z1,
      16 * box.At.X + b.X2 - 1 - held.Max(v => v.X),
      16 * box.At.Y + b.Y2 - 1 - held.Max(v => v.Y),
      16 * box.At.Z + b.Z2 - 1 - held.Max(v => v.Z),
    }.Max();
  }
}
