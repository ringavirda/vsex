using System;

namespace IronIndustryExpanded.Structures.Machines.Shear;

/// <summary>Where the piece under the shear's blades lies, in voxels of the shear's authored frame about its principal
/// cell: x along the blades, y up, z across them.</summary>
/// <param name="X">The piece's middle along the blades.</param>
/// <param name="Y">The height of the piece's underside.</param>
/// <param name="Z">The piece's middle across the blades.</param>
public readonly record struct ShearPiecePlacement(float X, float Y, float Z);

/// <summary>The held piece's seat in the blade nest, and the shear's drive loop's speed.</summary>
public static class ShearPieceLayout {
  /// <summary>The nest cell's middle along the blades: the cell west of the principal.</summary>
  public const float NestCentreX = -8f;

  /// <summary>The height of the fixed blade's edge, the top of <c>CutterBottom</c> with its children, which the piece lies on;
  /// the feed table's top is level with it.</summary>
  public const float BladeBedY = 9f;

  /// <summary>How far above <see cref="BladeBedY"/> a dropped stack spawns, in blocks.</summary>
  public const float DropRise = 0.04f;

  /// <summary>The height above the principal cell's floor, in blocks, where the shear drops what it hands out.</summary>
  public const float DropY = BladeBedY / 16f + DropRise;

  /// <summary>The middle of the blades' thickness across them: the piece lies across the edge there.</summary>
  public const float BladeCentreZ = 8.5f;

  /// <summary>The seat of the held piece: across the fixed blade at the nest.</summary>
  public static ShearPiecePlacement Seat =>
    new(NestCentreX, BladeBedY, BladeCentreZ);

  /// <summary>The seat of the held piece on either hand.</summary>
  /// <param name="mirrored">True for the mirrored hand, whose nest is the cell east of the principal.</param>
  /// <returns><see cref="Seat"/>, reflected across the principal cell's middle for the mirrored hand.</returns>
  public static ShearPiecePlacement SeatOf(bool mirrored) =>
    mirrored ? Seat with { X = 16f - NestCentreX } : Seat;

  /// <summary>How far, in voxels, the middle of a piece lies from the fixed blade's edge across the blades: the piece
  /// rests on the feed table with the length of one product past the edge.</summary>
  /// <param name="lengthVx">The drawn length of the piece across the blades, in voxels.</param>
  /// <param name="cutsLeft">The cuts the piece still yields; at most 0 for a piece the blades do not cut, which is centred
  /// on the edge.</param>
  /// <returns>Positive toward the side the cut product falls to.</returns>
  public static float CentreOffsetZ(float lengthVx, int cutsLeft) =>
    cutsLeft <= 0 ? 0f : lengthVx / cutsLeft - lengthVx / 2f;

  /// <summary>Input-shaft speed in rad/s at which the drive loop plays as recorded.</summary>
  public const float NominalRunRadS = 2.33f;

  /// <summary>Speed in rad/s under which the shaft counts as standing and the loop is silent.</summary>
  public const float StandingRadS = 0.05f;

  /// <summary>The drawn shaft speed after a frame in which the shaft's angle moved <paramref name="angleStep"/> rad.</summary>
  /// <param name="current">The speed before the frame, rad/s, zero or more.</param>
  /// <param name="angleStep">The angle's change over the frame, rad; the sign is ignored.</param>
  /// <param name="dt">The frame's time in seconds.</param>
  /// <returns>The speed eased a quarter of the way to the frame's rate, or <paramref name="current"/> when
  /// <paramref name="dt"/> is not positive.</returns>
  public static float DrawnSpeed(float current, double angleStep, float dt) =>
    dt <= 0f
      ? current
      : current + ((float)Math.Abs(angleStep) / dt - current) * 0.25f;

  /// <summary>Whether the drive loop plays at a shaft speed of <paramref name="speedRadS"/> rad/s.</summary>
  public static bool LoopOn(float speedRadS) => speedRadS > StandingRadS;
}
