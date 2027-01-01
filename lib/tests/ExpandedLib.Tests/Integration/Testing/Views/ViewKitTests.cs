using System;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

public class ViewKitTests {
  // A box of the given sides from a corner, turned about z through that corner.
  private static Vec3d[] Box(
    double x,
    double y,
    double z,
    double dx,
    double dy,
    double dz,
    double degrees = 0
  ) {
    double a = degrees * Math.PI / 180;
    return
    [
      .. Enumerable
        .Range(0, 8)
        .Select(i =>
        {
          double u = (i & 1) * dx,
            v = (i >> 1 & 1) * dy;
          return new Vec3d(
            x + u * Math.Cos(a) - v * Math.Sin(a),
            y + u * Math.Sin(a) + v * Math.Cos(a),
            z + (i >> 2 & 1) * dz
          );
        }),
    ];
  }

  private static CollectibleViews.ViewBox Shape(params Vec3d[][] drawn) =>
    new(new(), new(), [], drawn, []);

  private static int Pieces(params Vec3d[][] drawn) =>
    ViewKit.Pieces(Shape(drawn)).Count;

  // Fails when the slack is not 0.05 voxel.
  [Theory]
  [InlineData(4, 1)]
  [InlineData(3.5, 1)]
  [InlineData(4.04, 1)]
  [InlineData(4.07, 2)]
  public void Boxes_within_the_slack_are_one_piece(double x, int pieces) =>
    Assert.Equal(pieces, Pieces(Box(0, 0, 0, 4, 1, 1), Box(x, 0, 0, 2, 1, 1)));

  // Fails when a box that bridges two pieces does not join them.
  [Fact]
  public void A_box_that_touches_two_pieces_joins_them() =>
    Assert.Equal(
      1,
      Pieces(
        Box(0, 0, 0, 1, 1, 1),
        Box(4, 0, 0, 1, 1, 1),
        Box(1, 0, 0, 3, 1, 1)
      )
    );

  // Fails when a turned box is read by its upright bounds, which the small box lies inside.
  [Fact]
  public void A_turned_box_touches_only_where_it_is_drawn() {
    Vec3d[] bar = Box(0, 0, 0, 10, 1, 1, 45);
    Assert.Equal(2, Pieces(bar, Box(5, 1, 0, 1, 1, 1)));
    Assert.Equal(1, Pieces(bar, Box(3, 3, 0, 1, 1, 1)));
  }

  // Fails when a set of like pieces, turned or not, is taken for a kit.
  [Fact]
  public void Like_pieces_are_no_kit() =>
    Assert.False(
      ViewKit.IsKit(Shape(Box(0, 0, 0, 6, 2, 1), Box(0, 8, 0, 6, 2, 1, 30)))
    );

  // Fails when a piece with no like piece does not make a kit, or one piece alone does.
  [Fact]
  public void A_piece_with_no_like_piece_makes_a_kit() {
    Vec3d[] blade = Box(0, 0, 0, 6, 2, 1),
      twin = Box(0, 4, 0, 6, 2, 1);
    Assert.True(ViewKit.IsKit(Shape(blade, twin, Box(0, 8, 0, 6, 2, 2))));
    Assert.False(ViewKit.IsKit(Shape(blade)));
  }

  // Fails when the two alike halves of a core box are no kit, or one piece of it is.
  [Fact]
  public void A_core_box_of_alike_pieces_is_a_kit() {
    Vec3d[] half = Box(0, 0, 0, 6, 2, 1),
      twin = Box(0, 4, 0, 6, 2, 1);
    Assert.True(ViewKit.IsKit(Shape(half, twin), coreBox: true));
    Assert.False(ViewKit.IsKit(Shape(half), coreBox: true));
  }
}
