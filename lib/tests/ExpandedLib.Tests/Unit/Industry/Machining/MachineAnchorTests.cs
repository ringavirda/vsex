using System;
using System.Numerics;
using ExpandedLib.Industry.Machining;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Machining;

/// <summary>The matrix that places a mounted piece's mesh at a machine anchor.</summary>
public sealed class MachineAnchorTests {
  private static readonly Vec3f NoTurn = new(0f, 0f, 0f);

  private static Vec3f Map(float[] m, float x, float y, float z) =>
    new(
      m[0] * x + m[4] * y + m[8] * z + m[12],
      m[1] * x + m[5] * y + m[9] * z + m[13],
      m[2] * x + m[6] * y + m[10] * z + m[14]
    );

  private static MachineAnchor Anchor(
    Vector3 origin,
    Vector3? rotation = null,
    float scale = 1f
  ) => new("table", origin, rotation ?? Vector3.Zero, scale);

  // Fails when the anchor's origin is left out of the matrix: the piece's centre then stays at the cell centre.
  [Fact]
  public void The_pieces_centre_lands_at_the_anchors_origin() {
    float[] m = MachineAnchors.Compose(Anchor(new(4f, 12f, 8f)), NoTurn);

    Vec3f centre = Map(m, 0.5f, 0.5f, 0.5f);

    Assert.Equal(0.25f, centre.X, 4);
    Assert.Equal(0.75f, centre.Y, 4);
    Assert.Equal(0.5f, centre.Z, 4);
  }

  // Fails when the anchor's rotation is dropped or turned about the wrong axis.
  [Fact]
  public void The_anchors_rotation_turns_the_piece_about_its_centre() {
    float[] m = MachineAnchors.Compose(
      Anchor(new(8f, 8f, 8f), new Vector3(0f, 90f, 0f)),
      NoTurn
    );

    Vec3f edge = Map(m, 1f, 0.5f, 0.5f);

    Assert.Equal(0.5f, edge.X, 4);
    Assert.Equal(0.5f, edge.Y, 4);
    Assert.Equal(0f, edge.Z, 4);
  }

  // Fails when the anchor's scale is dropped or applied about the cell origin instead of the piece's centre.
  [Fact]
  public void The_anchors_scale_shrinks_the_piece_about_its_centre() {
    float[] m = MachineAnchors.Compose(
      Anchor(new(8f, 8f, 8f), null, 0.5f),
      NoTurn
    );

    Vec3f edge = Map(m, 1f, 0.5f, 0.5f);
    Vec3f centre = Map(m, 0.5f, 0.5f, 0.5f);

    Assert.Equal(0.75f, edge.X, 4);
    Assert.Equal(0.5f, centre.X, 4);
  }

  // Fails when the block's facing is not applied to the anchor.
  [Theory]
  [InlineData(0f, 0.375f, 0.75f)]
  [InlineData(90f, 0.75f, 0.625f)]
  [InlineData(180f, 0.625f, 0.25f)]
  [InlineData(270f, 0.25f, 0.375f)]
  public void The_blocks_facing_carries_the_anchor_about_the_block_centre(
    float rotateY,
    float x,
    float z
  ) {
    float[] m = MachineAnchors.Compose(
      Anchor(new(6f, 10f, 12f)),
      new Vec3f(0f, rotateY, 0f)
    );

    Vec3f centre = Map(m, 0.5f, 0.5f, 0.5f);

    Assert.Equal(x, centre.X, 4);
    Assert.Equal(0.625f, centre.Y, 4);
    Assert.Equal(z, centre.Z, 4);
  }

  private static readonly MachineSpindle Axle = new(
    EnumAxis.X,
    new Vector3(0f, 18.5f, 8f),
    90f
  );

  private static readonly MachineAnchor Rod = new(
    "rod",
    new Vector3(5f, 12f, 3f),
    Vector3.Zero,
    1f
  );

  // Fails when the turn is made about the anchor's origin instead of the spindle line: the rod's origin is off it.
  [Theory]
  [InlineData(0.7f)]
  [InlineData(2.5f)]
  public void A_point_on_the_spindle_line_stays_put_as_it_turns(float angle) {
    float[] still = MachineAnchors.Compose(Rod, NoTurn, Axle, 0f);
    float[] turned = MachineAnchors.Compose(Rod, NoTurn, Axle, angle);
    Vec3f onLine = new(0.9f, 18.5f / 16f, 0.5f);
    Vec3f piece = new(
      onLine.X - 5f / 16f + 0.5f,
      onLine.Y - 12f / 16f + 0.5f,
      0.5f - 3f / 16f + 0.5f
    );

    Vec3f before = Map(still, piece.X, piece.Y, piece.Z);
    Vec3f after = Map(turned, piece.X, piece.Y, piece.Z);

    Assert.Equal(onLine.X, before.X, 3);
    Assert.Equal(onLine.Y, before.Y, 3);
    Assert.Equal(onLine.Z, before.Z, 3);
    Assert.Equal(before.X, after.X, 3);
    Assert.Equal(before.Y, after.Y, 3);
    Assert.Equal(before.Z, after.Z, 3);
  }

  // Fails when the angle is read as degrees: a quarter turn is pi/2 rad about X through (y 18.5, z 8) / 16.
  [Fact]
  public void A_quarter_turn_carries_a_point_a_quarter_round() {
    float[] m = MachineAnchors.Compose(
      Anchor(new(8f, 8f, 8f)),
      NoTurn,
      Axle,
      MathF.PI / 2f
    );

    Vec3f centre = Map(m, 0.5f, 0.5f, 0.5f);

    Assert.Equal(0.5f, centre.X, 3);
    Assert.Equal(18.5f / 16f, centre.Y, 3);
    Assert.Equal(0.5f - (18.5f / 16f - 0.5f), centre.Z, 3);
  }

  private static Vector3 Flipped(Vector3 p, EnumAxis axis) =>
    axis switch {
      EnumAxis.X => p with { X = 1f - p.X },
      EnumAxis.Y => p with { Y = 1f - p.Y },
      _ => p with { Z = 1f - p.Z },
    };

  // A piece reflected along its even axis and drawn on the mirrored hand is the drawn hand's piece reflected.
  // Fails when either reflection is left out of the seat's rotation or the mount's, or a turn keeps its sense.
  [Theory]
  [InlineData(0f, 0f, 0f)]
  [InlineData(35f, 0f, 0f)]
  [InlineData(0f, 35f, 0f)]
  [InlineData(0f, 0f, 35f)]
  [InlineData(20f, 270f, 50f)]
  public void A_mirrored_seat_and_mount_give_the_drawn_ones_mirror_image(
    float x,
    float y,
    float z
  ) {
    foreach (Vector3 mount in new[] { Vector3.Zero, new(270f, 25f, 40f) })
      foreach (EnumAxis across in new[] { EnumAxis.X, EnumAxis.Z })
        foreach (EnumAxis even in new[] { EnumAxis.X, EnumAxis.Y, EnumAxis.Z }) {
          MachineAnchor drawn = Anchor(new(4f, 12f, 6f), new(x, y, z)) with {
            EvenAlong = even,
          };
          float[] from = MachineAnchors.Compose(
            drawn,
            NoTurn,
            null,
            0f,
            null,
            mount
          );
          float[] to = MachineAnchors.Compose(
            MachineAnchors.Reflected(drawn, across),
            NoTurn,
            null,
            0f,
            null,
            MachineAnchors.ReflectedTurn(mount, even)
          );
          var point = new Vector3(0.1f, 0.3f, 0.8f);
          Vector3 other = Flipped(point, even);

          Vec3f at = Map(from, point.X, point.Y, point.Z);
          Vector3 want = Flipped(new(at.X, at.Y, at.Z), across);
          Vec3f got = Map(to, other.X, other.Y, other.Z);

          Assert.Equal(want.X, got.X, 4);
          Assert.Equal(want.Y, got.Y, 4);
          Assert.Equal(want.Z, got.Z, 4);
        }
  }

  // Fails when a seat that names no axis is not read as even along Z.
  [Fact]
  public void A_seat_that_names_no_axis_turns_about_y_to_the_half_turn_less_its_own() {
    MachineAnchor seat = MachineAnchors.Reflected(
      Anchor(new(4f, 12f, 6f), new Vector3(0f, 50f, 0f)),
      EnumAxis.X
    );

    Assert.Equal(new Vector3(0f, 130f, 0f), seat.Rotation);
  }

  // Fails when a mirror across Z takes X across, or turns the piece; or when a new instance is made each call.
  [Fact]
  public void A_seat_and_a_line_are_taken_across_the_axis_given() {
    MachineAnchor anchor = Anchor(new(4f, 12f, 6f), new Vector3(0f, 0f, 90f));
    var spindle = new MachineSpindle(EnumAxis.X, new(3f, 18f, 6f), 90f);

    MachineAnchor seat = MachineAnchors.Reflected(anchor, EnumAxis.Z);

    Assert.Equal(new Vector3(4f, 12f, 10f), seat.Origin);
    Assert.Equal(anchor.Rotation, seat.Rotation);
    Assert.Same(seat, MachineAnchors.Reflected(anchor, EnumAxis.Z));
    Assert.Equal(
      new Vector3(3f, 18f, 10f),
      MachineAnchors.Reflected(spindle, EnumAxis.Z).Through
    );
    Assert.Equal(
      new Vector3(13f, 18f, 6f),
      MachineAnchors.Reflected(spindle, EnumAxis.X).Through
    );
    Cuboidf box = MachineAnchors.Reflected(
      new Cuboidf(1f, 2f, 3f, 4f, 5f, 6f),
      EnumAxis.Z
    );
    Assert.Equal(10f, box.Z1);
    Assert.Equal(13f, box.Z2);
    Assert.Equal(1f, box.X1);
  }
}
