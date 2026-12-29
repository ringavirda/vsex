using System;
using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Machines.Stock;
using Xunit;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;

namespace IronIndustryExpanded.Tests;

/// <summary>The hollow fire's lay math at full fit, as boxes in the principal's voxels: every item of the heat-pile
/// table in each place kind it takes, filled to the place's count.</summary>
public class HollowFireLayGateTests {
  private const float Eps = 1e-3f;

  private record Box(
    float X0,
    float X1,
    float Y0,
    float Y1,
    float Z0,
    float Z1
  );

  public static IEnumerable<object[]> Rows() =>
    new (string Name, float L, float W, float T, bool Alone)[]
    {
      ("ingot", 7f, 3f, 2f, false),
      ("metalplate", 9f, 9f, 1f, false),
      ("workitem long", 10f, 4f, 3f, true),
      ("workitem small", 3f, 3f, 1f, true),
      ("workitem plate", 12f, 12f, 2f, true),
      ("bloom helved", 5f, 2f, 2f, false),
      ("bloom grooved 1.5", 6.667f, 2f, 1.5f, false),
      ("bloom grooved 1.0", 10f, 2f, 1f, false),
      ("bloom grooved 0.75", 13.333f, 2f, 0.75f, false),
      ("bloom grooved 0.5", 20f, 2f, 0.5f, false),
      ("bloom flat 1.5", 6.06f, 2.2f, 1.5f, false),
      ("bloom flat 1.0", 7.94f, 2.52f, 1f, false),
      ("bloom flat 0.75", 9.6f, 2.77f, 0.75f, false),
      ("bloom flat 0.5", 12.6f, 3.175f, 0.5f, false),
      ("platebar", 20f, 4f, 0.25f, false),
      ("merchantbar", 20f, 2f, 0.5f, false),
      ("bloompile2", 5f, 4f, 2f, false),
      ("bloompilerod", 10f, 2f, 2f, false),
      ("bloompile4", 5f, 4f, 4f, false),
      ("pile2", 10f, 2f, 2f, false),
      ("pile2 grooved 1.5", 17.8f, 1.5f, 1.5f, false),
      ("pile4", 20f, 2f, 2f, false),
      ("pile4 grooved 1.5", 35.6f, 1.5f, 1.5f, false),
      ("pile4 grooved 0.75", 35.6f, 0.75f, 0.75f, false),
      ("pile4 broadside 2.0", 2f, 20f, 2f, false),
      ("pile4 broadside 1.5", 2.667f, 20f, 1.5f, false),
      ("pile4 broadside 1.0", 4f, 20f, 1f, false),
      ("squarebar", 20f, 1f, 1f, false),
      ("squarebar 40", 40f, 1f, 1f, false),
      ("smallsquare", 20f, 0.5f, 0.5f, false),
      ("anvilface", 16f, 6f, 2f, false),
    }.Select(r => new object[] { r.Name, r.L, r.W, r.T, r.Alone });

  private static Place[] PlacesOf(Kind kind) =>
    kind switch {
      Kind.Short =>
      [
        Place.WestBack,
        Place.WestFront,
        Place.EastBack,
        Place.EastFront,
      ],
      Kind.Long => [Place.LongBack, Place.LongFront],
      _ => [Place.Plate],
    };

  private static Box PlaceBox(Place place, Kind kind) {
    (float length, float width) = kind switch {
      Kind.Short => (ShortLength, RowWidth),
      Kind.Long => (HollowMaxX - HollowMinX, RowWidth),
      _ => (HollowMaxX - HollowMinX, HandlingLimits.HollowWidth),
    };
    var at = HollowFireMesh.PlaceAnchors[(int)place];
    return new Box(
      at.X - length / 2f,
      at.X + length / 2f,
      RestY,
      RestY + 7f,
      at.Z - width / 2f,
      at.Z + width / 2f
    );
  }

  // The box a piece is drawn in: its seat as a hand lays it, its turn off the line included.
  private static Box PieceBox(Place place, Heated heated, Seat seat) {
    var at = HollowFireMesh.PlaceAnchors[(int)place];
    float along = seat.Turned ? heated.Width : heated.Length;
    float across = seat.Turned ? heated.Length : heated.Width;
    float yaw = MathF.Abs(seat.Yaw) * MathF.PI / 180f;
    float ex = along * MathF.Cos(yaw) + across * MathF.Sin(yaw);
    float ez = across * MathF.Cos(yaw) + along * MathF.Sin(yaw);
    float cx = at.X + seat.X,
      cz = at.Z + seat.Z;
    float y0 = RestY + seat.Rise;
    return new Box(
      cx - ex / 2f,
      cx + ex / 2f,
      y0,
      y0 + heated.Thickness,
      cz - ez / 2f,
      cz + ez / 2f
    );
  }

  private static float Apart(Box a, Box b) {
    float dx = MathF.Max(0f, MathF.Max(a.X0 - b.X1, b.X0 - a.X1));
    float dz = MathF.Max(0f, MathF.Max(a.Z0 - b.Z1, b.Z0 - a.Z1));
    return MathF.Sqrt(dx * dx + dz * dz);
  }

  private static bool Over(Box a, Box b) =>
    a.X0 < b.X1 - Eps
    && b.X0 < a.X1 - Eps
    && a.Z0 < b.Z1 - Eps
    && b.Z0 < a.Z1 - Eps;

  private static bool Overlap(Box a, Box b) =>
    a.X0 < b.X1 - Eps
    && b.X0 < a.X1 - Eps
    && a.Y0 < b.Y1 - Eps
    && b.Y0 < a.Y1 - Eps
    && a.Z0 < b.Z1 - Eps
    && b.Z0 < a.Z1 - Eps;

  // Fails when a gap or a layer's rest is lost: a piece touches its neighbour, hangs over the air, leaves its place,
  // or lies over the fire; each piece of each item in each place of its kind, as drawn.
  [Theory]
  [MemberData(nameof(Rows))]
  public void Full_fit_lies_inside_apart_stacked_and_on_the_stoves(
    string name,
    float length,
    float width,
    float thickness,
    bool alone
  ) {
    var heated = new Heated(length, width, thickness, alone);
    Assert.Equal(Refusal.None, Admit(heated));
    Kind kind = KindOf(length, width);
    Grid grid = GridOf(kind, heated);

    foreach (Place place in PlacesOf(kind)) {
      Box room = PlaceBox(place, kind);
      var seats = Enumerable
        .Range(0, grid.Capacity)
        .Select(i => HandLaid(place, kind, heated, i, SeatOf(kind, heated, i)))
        .ToArray();
      var boxes = seats.Select(s => PieceBox(place, heated, s)).ToArray();
      string at = $"{name} in {place}";

      for (int i = 0; i < boxes.Length; i++) {
        Box b = boxes[i];
        Assert.True(
          b.X0 >= room.X0 - Eps
            && b.X1 <= room.X1 + Eps
            && b.Z0 >= room.Z0 - Eps
            && b.Z1 <= room.Z1 + Eps
            && b.Y0 >= RestY - Eps
            && b.Y1 <= RestY + HandlingLimits.HollowMouthThickness + Eps,
          $"{at} piece {i} outside its place"
        );
        for (int j = i + 1; j < boxes.Length; j++) {
          bool sameLayer = seats[i].Layer == seats[j].Layer;
          Assert.False(
            Over(b, boxes[j])
              && Math.Abs(b.Y0 - boxes[j].Y0) < heated.Thickness - Eps,
            $"{at} pieces {i} and {j} overlap"
          );
          if (sameLayer)
            Assert.True(
              Apart(b, boxes[j]) >= heated.Width / 4f - Eps,
              $"{at} pieces {i} and {j} lie closer than a quarter width"
            );
        }

        if (seats[i].Layer > 0)
          Assert.True(
            boxes
              .Where(
                (o, j) =>
                  seats[j].Layer == seats[i].Layer - 1
                  && Over(o, b)
                  && Math.Abs(o.Y1 - b.Y0) < Eps
              )
              .Any(),
            $"{at} piece {i} does not stand on a piece below"
          );
        else
          Assert.Equal(RestY, b.Y0, 3);

        if (kind == Kind.Short) {
          bool west = place is Place.WestBack or Place.WestFront;
          Assert.True(
            west
              ? b.X0 >= WestStoveMinX - Eps && b.X1 <= WestStoveMaxX + Eps
              : b.X0 >= EastStoveMinX - Eps && b.X1 <= EastStoveMaxX + Eps,
            $"{at} piece {i} is not on its stove"
          );
        }
        if (kind == Kind.Long) {
          float centre = (b.X0 + b.X1) / 2f;
          bool overStove =
            centre <= WestStoveMaxX + Eps || centre >= EastStoveMinX - Eps;
          bool onBoth =
            b.X0 <= WestStoveMaxX + Eps && b.X1 >= EastStoveMinX - Eps;
          Assert.True(
            overStove || onBoth,
            $"{at} piece {i} lies over the trough alone"
          );
        }
      }
    }
  }

  // Fails when a stove or trough extent is moved off the drawing: the west floor ends where the fire starts.
  [Fact]
  public void Stoves_and_trough_tile_the_hollow() {
    Assert.Equal(HollowMinX, WestStoveMinX);
    Assert.Equal(FireMinX, WestStoveMaxX);
    Assert.Equal(FireMaxX, EastStoveMinX);
    Assert.Equal(HollowMaxX, EastStoveMaxX);
    Assert.Equal(15f, WestStoveMaxX - WestStoveMinX);
    Assert.Equal(15f, EastStoveMaxX - EastStoveMinX);
    Assert.Equal(10f, FireMaxX - FireMinX);
    Assert.Equal(HollowMinY, RestY);
  }
}
