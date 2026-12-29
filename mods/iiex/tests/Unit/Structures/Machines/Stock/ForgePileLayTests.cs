using System.Collections.Generic;
using IronIndustryExpanded.Patches.Forge;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lay of a full pile on the forge floor, from the same <see cref="ForgePile.Offset"/> the stage mesh
/// uses: every piece on the floor, none through another, each layer on the one below.</summary>
public class ForgePileLayTests {
  private const float FloorMin = 3f;
  private const float FloorMax = 13f;
  private const float Eps = 1e-3f;

  private readonly record struct Box(
    float X0,
    float X1,
    float Y0,
    float Y1,
    float Z0,
    float Z1
  );

  private static List<Box> Lay(ForgePile.Size size) {
    int count = ForgePile.Fit(
      size.Length,
      size.Width,
      size.Thickness,
      size.Units
    );
    var boxes = new List<Box>();
    for (int i = 0; i < count; i++) {
      (float x, float y, float z) = ForgePile.Offset(i, size);
      float cx = (FloorMin + FloorMax) / 2f + x;
      float cz = (FloorMin + FloorMax) / 2f + z;
      boxes.Add(
        new Box(
          cx - size.Length / 2f,
          cx + size.Length / 2f,
          y,
          y + size.Thickness,
          cz - size.Width / 2f,
          cz + size.Width / 2f
        )
      );
    }
    return boxes;
  }

  private static bool Overlap(float a0, float a1, float b0, float b1) =>
    a0 < b1 - Eps && b0 < a1 - Eps;

  // Every nonzero row of the forge pile table, at its full pile.
  [Theory]
  [InlineData(5, 2, 2, 50)]
  [InlineData(6.667, 2, 1.5, 50)]
  [InlineData(10, 2, 1, 50)]
  [InlineData(6.06, 2.2, 1.5, 50)]
  [InlineData(7.94, 2.52, 1, 50)]
  [InlineData(9.6, 2.77, 0.75, 50)]
  [InlineData(5, 2, 0.5, 12.5)]
  [InlineData(10, 2, 0.5, 25)]
  [InlineData(8.889, 1.5, 1.5, 50)]
  [InlineData(10, 2, 2, 100)]
  [InlineData(10, 2, 2, 0)]
  [InlineData(7, 5, 5, 100)]
  [InlineData(5, 3.5, 3.25, 50)]
  public void A_full_pile_lies_on_the_floor_apart_and_stacked(
    double length,
    double width,
    double thickness,
    double units
  ) {
    var size = new ForgePile.Size(
      (float)length,
      (float)width,
      (float)thickness,
      units
    );
    List<Box> boxes = Lay(size);
    Assert.True(boxes.Count >= 1);

    foreach (Box b in boxes) {
      Assert.True(b.X0 >= FloorMin - Eps && b.X1 <= FloorMax + Eps, $"x {b}");
      Assert.True(b.Z0 >= FloorMin - Eps && b.Z1 <= FloorMax + Eps, $"z {b}");
      Assert.True(b.Y0 >= -Eps, $"y {b}");
    }

    for (int i = 0; i < boxes.Count; i++) {
      for (int j = i + 1; j < boxes.Count; j++) {
        Box a = boxes[i];
        Box b = boxes[j];
        Assert.False(
          Overlap(a.X0, a.X1, b.X0, b.X1)
            && Overlap(a.Y0, a.Y1, b.Y0, b.Y1)
            && Overlap(a.Z0, a.Z1, b.Z0, b.Z1),
          $"pieces {i} and {j} overlap"
        );
      }
    }

    foreach (Box b in boxes) {
      if (b.Y0 < Eps)
        continue;
      bool carried = boxes.Exists(o =>
        System.Math.Abs(o.Y1 - b.Y0) < Eps
        && Overlap(o.X0, o.X1, b.X0, b.X1)
        && Overlap(o.Z0, o.Z1, b.Z0, b.Z1)
      );
      Assert.True(carried, $"nothing under {b}");
    }
  }
}
