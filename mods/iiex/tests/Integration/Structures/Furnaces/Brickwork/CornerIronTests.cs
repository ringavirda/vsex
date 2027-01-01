using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.SmokeStackSite;

namespace IronIndustryExpanded.Tests;

/// <summary>The upright irons at the corners of banded brick bear on the brick. Boxes are in voxels.</summary>
[Collection(ItemViewsCollection.Name)]
public class CornerIronTests : IClassFixture<SmokeStackSite.Loaded> {
  private const double MostGap = 0.25;

  private sealed record Box(string Name, bool Iron, double[] Lo, double[] Hi) {
    public bool IsBar =>
      Iron
      && Math.Abs(Hi[0] - Lo[0] - 1) < 1e-3
      && Math.Abs(Hi[2] - Lo[2] - 1) < 1e-3
      && Hi[1] - Lo[1] >= 6;

    // Level distance between two boxes, infinite when they share no height.
    public double Beside(Box other) =>
      Between(1, other) >= -0.1
        ? double.PositiveInfinity
        : Math.Sqrt(
          Math.Pow(Math.Max(0, Between(0, other)), 2)
            + Math.Pow(Math.Max(0, Between(2, other)), 2)
        );

    // Drop from this box to the top of one under it, infinite when none of this box stands over it.
    public double Over(Box other) =>
      Between(0, other) < -0.1
      && Between(2, other) < -0.1
      && Lo[1] >= other.Hi[1] - 1e-3
        ? Lo[1] - other.Hi[1]
        : double.PositiveInfinity;

    private double Between(int axis, Box other) =>
      Math.Max(Lo[axis] - other.Hi[axis], other.Lo[axis] - Hi[axis]);
  }

  // Boxes turned by themselves are left out: no iron or brick of a square course is.
  private static List<Box> Drawn(string shape) {
    List<Box> boxes = [];
    void Add(JToken element, double[] origin) {
      if (
        new[] { "rotationX", "rotationY", "rotationZ" }.Any(r =>
          (double?)element[r] is not (null or 0)
        )
      )
        return;
      double[] At(string key) =>
        [.. element[key]!.Values<double>().Select((v, i) => v + origin[i])];
      double[] lo = At("from");
      string[] textures =
      [
        .. (element["faces"] as JObject ?? [])
          .Properties()
          .Select(f => (string)f.Value["texture"]!),
      ];
      if (textures.Length > 0)
        boxes.Add(
          new(
            (string)element["name"]!,
            textures.All(t => t.StartsWith("#iron")),
            lo,
            At("to")
          )
        );
      foreach (JToken child in element["children"] ?? new JArray())
        Add(child, lo);
    }
    foreach (
      JToken element in JObject.Parse(
        File.ReadAllText(
          Path.Combine(RepoPaths.Assets("iiex"), "shapes", shape + ".json")
        )
      )["elements"]!
    )
      Add(element, [0, 0, 0]);
    return boxes;
  }

  // Boxes of the block at a cell as the mesher turns it, from the stack's intake; a plain brick fills its cell.
  private static IEnumerable<Box> Placed(Stack stack, BlockPos at) {
    Block block = World.GetBlock(at);
    double[] cell =
    [
      16 * (at.X - stack.Intake.X),
      16 * (at.Y - stack.Intake.Y),
      16 * (at.Z - stack.Intake.Z),
    ];
    if (block.Code.Domain == "game")
      return
      [
        new("Brick", false, cell, [cell[0] + 16, cell[1] + 16, cell[2] + 16]),
      ];
    double turn = block.Shape.rotateY * Math.PI / 180;
    (double X, double Z) Turned(double x, double z) =>
      (
        8 + (x - 8) * Math.Cos(turn) + (z - 8) * Math.Sin(turn),
        8 - (x - 8) * Math.Sin(turn) + (z - 8) * Math.Cos(turn)
      );
    return Drawn(block.Shape.Base.Path)
      .Select(b => {
        var (ax, az) = Turned(b.Lo[0], b.Lo[2]);
        var (bx, bz) = Turned(b.Hi[0], b.Hi[2]);
        return b with {
          Lo =
          [
            cell[0] + Math.Min(ax, bx),
            cell[1] + b.Lo[1],
            cell[2] + Math.Min(az, bz),
          ],
          Hi =
          [
            cell[0] + Math.Max(ax, bx),
            cell[1] + b.Hi[1],
            cell[2] + Math.Max(az, bz),
          ],
        };
      });
  }

  // Fails when a corner's iron stands off the brick of its course, or its foot has no brick under it. The fifth course
  // is the steps, whose band alone goes round the corners.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  public void Every_corner_iron_of_the_stack_bears_on_its_course_and_the_one_below(
    string side
  ) {
    Stack stack = Closed("BBBBbbbb", side);
    List<Box> under =
    [
      .. stack
        .Base()
        .Where(p => p.Y == stack.Intake.Y + Foot - 1)
        .SelectMany(p => Placed(stack, p)),
    ];
    List<string> wrong = [];
    for (int course = 0; course < 8; course++) {
      List<Box> boxes =
      [
        .. stack.Course(course).SelectMany(p => Placed(stack, p)),
      ];
      Box[] bars = [.. boxes.Where(b => b.IsBar)];
      Assert.Equal(course == 4 ? 0 : 4, bars.Length);
      foreach (Box bar in bars) {
        double beside = boxes.Where(b => !b.Iron).Min(bar.Beside);
        double over = under.Where(b => !b.Iron).Min(bar.Over);
        if (beside > MostGap || over > MostGap)
          wrong.Add(
            $"course {course} at {bar.Lo[0]:0.##} {bar.Lo[2]:0.##}: {beside:0.###} beside, {over:0.###} over"
          );
      }
      under = boxes;
    }

    Assert.True(wrong.Count == 0, string.Join("\n", wrong));
  }

  // Fails when a corner iron of a drawing stands off the brick beside it.
  [Theory]
  [InlineData("bandedbrickcorner", 1)]
  [InlineData("bandedbrickcornerleft", 1)]
  [InlineData("bandedbrickcornerright", 1)]
  [InlineData("bandedbrickend", 2)]
  [InlineData("coldblasthearth", 8)]
  [InlineData("coldblasttop", 20)]
  [InlineData("cupolahearth", 12)]
  [InlineData("cupolatop", 24)]
  public void A_drawn_corner_iron_bears_on_the_brick(string shape, int irons) {
    List<Box> boxes = Drawn("furnace/" + shape);
    Box[] bars = [.. boxes.Where(b => b.IsBar)];

    Assert.Equal(irons, bars.Length);
    Assert.All(
      bars,
      bar =>
        Assert.InRange(boxes.Where(b => !b.Iron).Min(bar.Beside), 0, MostGap)
    );
  }
}
