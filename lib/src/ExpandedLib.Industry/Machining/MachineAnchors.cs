using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Machining;

/// <summary>The transform that places a mounted piece's mesh at a <see cref="MachineAnchor"/> on a block.</summary>
public static class MachineAnchors {
  private static readonly ConditionalWeakTable<
    MachineAnchor,
    MachineAnchor
  > AnchorsAcrossX = [],
    AnchorsAcrossZ = [];
  private static readonly ConditionalWeakTable<
    MachineSpindle,
    MachineSpindle
  > SpindlesAcrossX = [],
    SpindlesAcrossZ = [];

  /// <summary>
  /// The matrix that takes a piece's mesh, in its own unit cell, to the block's cell: scaled and rotated about the
  /// cell's centre, moved so that centre lies at the anchor's origin, then turned with the block about the block's
  /// centre.
  /// </summary>
  /// <param name="anchor">Where the piece sits; origin in voxels, rotation in degrees, scale above 0.</param>
  /// <param name="blockRotationDeg">The block's shape rotation about X, Y and Z, degrees.</param>
  /// <returns>A column-major 4x4 matrix in blocks (16 voxels to the block).</returns>
  /// <exception cref="ArgumentNullException"><paramref name="anchor"/> or <paramref name="blockRotationDeg"/> is null.</exception>
  public static float[] Compose(MachineAnchor anchor, Vec3f blockRotationDeg) =>
    Compose(anchor, blockRotationDeg, null, 0f);

  /// <summary>
  /// The matrix that takes a piece's mesh, in its own unit cell, to the block's cell as
  /// <see cref="Compose(MachineAnchor, Vec3f)"/> does, with the piece turned about the spindle line first: the
  /// block's rotation about its centre, then the turn about the line, then the anchor's placement.
  /// </summary>
  /// <param name="anchor">Where the piece sits; origin in voxels, rotation in degrees, scale above 0.</param>
  /// <param name="blockRotationDeg">The block's shape rotation about X, Y and Z, degrees.</param>
  /// <param name="spindle">The line the piece turns about, in the block's unrotated frame; null for no turn.</param>
  /// <param name="angleRad">The turn about the spindle line, radians; ignored when <paramref name="spindle"/> is null.</param>
  /// <returns>A column-major 4x4 matrix in blocks (16 voxels to the block).</returns>
  /// <exception cref="ArgumentNullException"><paramref name="anchor"/> or <paramref name="blockRotationDeg"/> is null.</exception>
  public static float[] Compose(
    MachineAnchor anchor,
    Vec3f blockRotationDeg,
    MachineSpindle? spindle,
    float angleRad
  ) => Compose(anchor, blockRotationDeg, spindle, angleRad, null, Vector3.Zero);

  /// <summary>
  /// The matrix that takes a piece's mesh to the block's cell as the four-argument overload does, with the piece
  /// carried by a posed element and turned by its mount's rotation after the anchor's own.
  /// </summary>
  /// <param name="anchor">Where the piece sits; origin in voxels, rotation in degrees, scale above 0.</param>
  /// <param name="blockRotationDeg">The block's shape rotation about X, Y and Z, degrees.</param>
  /// <param name="spindle">The line the piece turns about, in the parent's frame; null for no turn.</param>
  /// <param name="angleRad">The turn about the spindle line, radians; ignored when <paramref name="spindle"/> is null.</param>
  /// <param name="parentPose">The column-major 4x4 matrix, in blocks, that takes a point of the anchor's parent element at
  /// rest to where the clip poses it; null leaves the piece at rest.</param>
  /// <param name="mountRotationDeg">The mount's rotation about X, Y and Z, degrees, after the anchor's own.</param>
  /// <returns>A column-major 4x4 matrix in blocks (16 voxels to the block).</returns>
  /// <exception cref="ArgumentNullException"><paramref name="anchor"/> or <paramref name="blockRotationDeg"/> is null.</exception>
  public static float[] Compose(
    MachineAnchor anchor,
    Vec3f blockRotationDeg,
    MachineSpindle? spindle,
    float angleRad,
    float[]? parentPose,
    Vector3 mountRotationDeg
  ) {
    ArgumentNullException.ThrowIfNull(anchor);
    ArgumentNullException.ThrowIfNull(blockRotationDeg);
    float[] m = Mat4f.Create();
    Mat4f.Translate(m, m, 0.5f, 0.5f, 0.5f);
    Mat4f.RotateX(m, m, blockRotationDeg.X * GameMath.DEG2RAD);
    Mat4f.RotateY(m, m, blockRotationDeg.Y * GameMath.DEG2RAD);
    Mat4f.RotateZ(m, m, blockRotationDeg.Z * GameMath.DEG2RAD);
    Mat4f.Translate(m, m, -0.5f, -0.5f, -0.5f);
    if (parentPose is not null)
      Mat4f.Mul(m, m, parentPose);
    if (spindle is not null) {
      Vector3 at = spindle.Through / 16f;
      Mat4f.Translate(m, m, at.X, at.Y, at.Z);
      switch (spindle.Axis) {
        case EnumAxis.X:
          Mat4f.RotateX(m, m, angleRad);
          break;
        case EnumAxis.Y:
          Mat4f.RotateY(m, m, angleRad);
          break;
        default:
          Mat4f.RotateZ(m, m, angleRad);
          break;
      }
      Mat4f.Translate(m, m, -at.X, -at.Y, -at.Z);
    }
    Mat4f.Translate(
      m,
      m,
      anchor.Origin.X / 16f,
      anchor.Origin.Y / 16f,
      anchor.Origin.Z / 16f
    );
    Mat4f.RotateX(m, m, anchor.Rotation.X * GameMath.DEG2RAD);
    Mat4f.RotateY(m, m, anchor.Rotation.Y * GameMath.DEG2RAD);
    Mat4f.RotateZ(m, m, anchor.Rotation.Z * GameMath.DEG2RAD);
    Mat4f.RotateX(m, m, mountRotationDeg.X * GameMath.DEG2RAD);
    Mat4f.RotateY(m, m, mountRotationDeg.Y * GameMath.DEG2RAD);
    Mat4f.RotateZ(m, m, mountRotationDeg.Z * GameMath.DEG2RAD);
    Mat4f.Scale(m, m, [anchor.Scale, anchor.Scale, anchor.Scale]);
    Mat4f.Translate(m, m, -0.5f, -0.5f, -0.5f);
    return m;
  }

  /// <summary>The seat of the mirrored hand of a two-handed machine: the origin taken across the cell's middle on
  /// <paramref name="axis"/>, the rotation the drawn one reflected on that axis after a reflection of the piece along
  /// its <see cref="MachineAnchor.EvenAlong"/>. The two reflections make a turn: the piece is turned, never reflected,
  /// and lies as the drawn hand's mirror image when it is even about its own middle along that axis of its own.
  /// </summary>
  /// <param name="anchor">The drawn hand's anchor.</param>
  /// <param name="axis">X or Z, the axis the machine is mirrored across.</param>
  /// <returns>The same instance for the same anchor and axis.</returns>
  internal static MachineAnchor Reflected(
    MachineAnchor anchor,
    EnumAxis axis
  ) =>
    axis == EnumAxis.X
      ? AnchorsAcrossX.GetValue(
        anchor,
        static drawn =>
          drawn with {
            Origin = AcrossX(drawn.Origin),
            Rotation = TurnAcrossX(drawn.Rotation, drawn.EvenAlong),
          }
      )
      : AnchorsAcrossZ.GetValue(
        anchor,
        static drawn =>
          drawn with {
            Origin = AcrossZ(drawn.Origin),
            Rotation = TurnAcrossZ(drawn.Rotation, drawn.EvenAlong),
          }
      );

  /// <summary>A mount's rotation on the mirrored hand, applied after the rotation
  /// <see cref="Reflected(MachineAnchor, EnumAxis)"/> gives its anchor: reflected along
  /// <paramref name="evenAlong"/>.</summary>
  /// <param name="mountRotationDeg">The drawn hand's rotation about X, Y and Z, degrees.</param>
  /// <param name="evenAlong">The anchor's <see cref="MachineAnchor.EvenAlong"/>.</param>
  /// <returns>Rotation about X, Y and Z, degrees.</returns>
  internal static Vector3 ReflectedTurn(
    Vector3 mountRotationDeg,
    EnumAxis evenAlong
  ) =>
    evenAlong switch {
      EnumAxis.X => mountRotationDeg * new Vector3(1f, -1f, -1f),
      EnumAxis.Y => mountRotationDeg * new Vector3(-1f, 1f, -1f),
      _ => mountRotationDeg * new Vector3(-1f, -1f, 1f),
    };

  /// <summary>The spindle line of the mirrored hand: its point taken across the cell's middle on
  /// <paramref name="axis"/>. The turn keeps its sense, which mirrors a line that runs along that axis.</summary>
  /// <param name="spindle">The drawn hand's line.</param>
  /// <param name="axis">X or Z.</param>
  /// <returns>The same instance for the same spindle and axis.</returns>
  internal static MachineSpindle Reflected(
    MachineSpindle spindle,
    EnumAxis axis
  ) =>
    axis == EnumAxis.X
      ? SpindlesAcrossX.GetValue(
        spindle,
        static drawn => drawn with { Through = AcrossX(drawn.Through) }
      )
      : SpindlesAcrossZ.GetValue(
        spindle,
        static drawn => drawn with { Through = AcrossZ(drawn.Through) }
      );

  /// <summary>A box in voxels of the block's north frame, taken across the cell's middle on
  /// <paramref name="axis"/>.</summary>
  /// <param name="box">The drawn hand's box.</param>
  /// <param name="axis">X or Z.</param>
  internal static Cuboidf Reflected(Cuboidf box, EnumAxis axis) =>
    axis == EnumAxis.X
      ? new Cuboidf(16f - box.X2, box.Y1, box.Z1, 16f - box.X1, box.Y2, box.Z2)
      : new Cuboidf(box.X1, box.Y1, 16f - box.Z2, box.X2, box.Y2, 16f - box.Z1);

  // Each is M R S as turns about X, then Y, then Z: M the reflection on the machine's axis, S the one along the piece's.
  private static Vector3 TurnAcrossX(Vector3 r, EnumAxis evenAlong) =>
    evenAlong switch {
      EnumAxis.X => new Vector3(r.X, -r.Y, -r.Z),
      EnumAxis.Y => new Vector3(r.X, -r.Y, 180f - r.Z),
      _ => new Vector3(r.X, 180f - r.Y, r.Z),
    };

  private static Vector3 TurnAcrossZ(Vector3 r, EnumAxis evenAlong) =>
    evenAlong switch {
      EnumAxis.X => new Vector3(-r.X, 180f - r.Y, -r.Z),
      EnumAxis.Y => new Vector3(180f - r.X, r.Y, -r.Z),
      _ => new Vector3(-r.X, -r.Y, r.Z),
    };

  private static Vector3 AcrossX(Vector3 point) =>
    point with {
      X = 16f - point.X,
    };

  private static Vector3 AcrossZ(Vector3 point) =>
    point with {
      Z = 16f - point.Z,
    };
}
