using System;
using System.Numerics;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Machines.RollingMill;

/// <summary>The two lengths of a piece being rolled, in voxels along the pass axis: the part still on the input side and
/// the part already out.</summary>
/// <param name="Entry">The part before the rolls, at the incoming gauge.</param>
/// <param name="Exit">The part past the rolls, at the rolled gauge.</param>
public readonly record struct PassSegments(float Entry, float Exit);

/// <summary>One drawn segment: where its middle lies and how long it is along the pass axis, in voxels of the mill's
/// authored frame (local z).</summary>
public readonly record struct SegmentSpan(float Centre, float Length);

/// <summary>What the drawing of the piece in the rolls is made from.</summary>
/// <param name="Stack">The stack held under the rolls.</param>
/// <param name="Entry">The piece at the incoming gauge, as the mill's set takes it.</param>
/// <param name="Exit">The piece at the gauge this round lands on.</param>
/// <param name="Remaining">The drawn remaining pass length in voxels.</param>
/// <param name="Length">The pass length in voxels.</param>
/// <param name="GrooveX">The fed groove's middle in x, voxels of the mill's authored frame.</param>
/// <param name="BedY">The height of the piece's underside, from <see cref="RollingMillLayout.PieceBedY"/>.</param>
/// <param name="FeedFar">Whether it was fed from the far deck.</param>
/// <param name="TempC">The stock temperature in C.</param>
public sealed record MillPieceDraw(
  ItemStack Stack,
  WorkPiece Entry,
  WorkPiece Exit,
  float Remaining,
  float Length,
  float GrooveX,
  float BedY,
  bool FeedFar,
  float TempC
);

/// <summary>Where a segment's mesh draws in the mill's authored frame, in voxels.</summary>
/// <param name="X">The groove's middle across the barrel.</param>
/// <param name="Y">The height of the mesh's bottom.</param>
/// <param name="Z">The segment's middle along the pass.</param>
/// <param name="StretchZ">The factor the mesh's length is stretched by along the pass.</param>
public readonly record struct PiecePlacement(
  float X,
  float Y,
  float Z,
  float StretchZ
);

/// <summary>
/// Where the piece lies as it is drawn through the rolling mill's rolls. Pure functions on the pass's numbers, in voxels of the
/// mill's authored frame: x across the barrel, y up, z along the pass.
/// </summary>
public static class MillPieceLayout {
  /// <summary>Where the barrel's middle lies in x: the principal cell's centre, where a set with no grooves takes its piece.</summary>
  public const float BarrelCentreX = 8f;

  /// <summary>Where the roll axes lie in z.</summary>
  public const float RollLineZ = 8f;

  /// <summary>The nearest a rolled piece rests to the roll line, in blocks: its item entity, half a block wide, is clear
  /// of the rolls.</summary>
  public const double RestNear = 9 / 16.0;

  /// <summary>The farthest a rolled piece rests from the roll line, in blocks: the far edge of the table.</summary>
  public const double RestFar = 12 / 16.0;

  /// <summary>The two segments of a piece with <paramref name="remaining"/> still to draw through.</summary>
  /// <param name="remaining">Pass length still to travel, 0 to <paramref name="length"/>.</param>
  /// <param name="length">The pass length: the rolled piece's length.</param>
  /// <param name="lengthIn">The piece's length at the incoming gauge.</param>
  /// <returns>The entry segment, <c>lengthIn x remaining / length</c> long, and the exit segment, the part travelled; both
  /// zero when <paramref name="length"/> is not positive.</returns>
  public static PassSegments Segments(
    float remaining,
    float length,
    float lengthIn
  ) {
    if (length <= 0f)
      return new PassSegments(0f, 0f);
    float left = Math.Clamp(remaining, 0f, length);
    return new PassSegments(lengthIn * left / length, length - left);
  }

  /// <summary>How far the pass has gone, from 0 at the bite to 1 at completion.</summary>
  public static float Progress(float remaining, float length) =>
    length <= 0f ? 1f : 1f - Math.Clamp(remaining, 0f, length) / length;

  /// <summary>The remaining after the rolls turned <paramref name="angleStep"/> rad: lowered by the arc the roll surface
  /// carries whichever way it turned, never below 0.</summary>
  /// <param name="remaining">Remaining before the step, in voxels.</param>
  /// <param name="angleStep">The run's angle change in rad; the sign is the drive's direction.</param>
  /// <param name="rollRadius">The set's roll radius in voxels.</param>
  public static float Advance(
    float remaining,
    float angleStep,
    float rollRadius
  ) => Math.Max(0f, remaining - MathF.Abs(angleStep) * rollRadius);

  /// <summary>The turn about y, in rad, that lays a mesh drawn along z across the barrel; the mesh's x then runs along the
  /// pass.</summary>
  public const float AcrossTurnRad = MathF.PI / 2f;

  /// <summary>Seconds the drawn remaining takes to close a lag behind the server's.</summary>
  public const float EaseSeconds = 0.25f;

  /// <summary>The drawn remaining after a sync carrying the server's <paramref name="remaining"/>. The drawing never moves
  /// back: it holds while it leads the server, at 0 included, and is left to <see cref="Ease"/> while it lags.</summary>
  /// <param name="drawn">The client's drawn remaining before the sync, in voxels.</param>
  /// <param name="previousRemaining">The remaining the previous sync carried; a larger one now is a new pass.</param>
  /// <param name="remaining">The server's remaining, in voxels; 0 when no pass is under way.</param>
  /// <returns><paramref name="remaining"/> at a new pass or an idle mill, else <paramref name="drawn"/>.</returns>
  public static float Resync(
    float drawn,
    float previousRemaining,
    float remaining
  ) => remaining <= 0f || remaining > previousRemaining ? remaining : drawn;

  /// <summary>The drawn remaining after <paramref name="dt"/> seconds of closing a lag behind the server's value; a drawing
  /// that leads is left as it is.</summary>
  /// <param name="drawn">The drawn remaining, in voxels.</param>
  /// <param name="remaining">The server's remaining, in voxels.</param>
  /// <param name="dt">Seconds since the last frame.</param>
  public static float Ease(float drawn, float remaining, float dt) =>
    drawn <= remaining
      ? drawn
      : drawn - (drawn - remaining) * Math.Min(1f, dt / EaseSeconds);

  /// <summary>Where each segment lies along z. The piece travels from the side it was fed from through the roll line.</summary>
  /// <param name="segments">The lengths from <see cref="Segments"/>.</param>
  /// <param name="feedFar">Whether it was fed from the far deck (higher z) and travels toward lower z.</param>
  public static (SegmentSpan Entry, SegmentSpan Exit) Spans(
    PassSegments segments,
    bool feedFar
  ) {
    float sign = feedFar ? 1f : -1f;
    return (
      new SegmentSpan(RollLineZ + sign * segments.Entry / 2f, segments.Entry),
      new SegmentSpan(RollLineZ - sign * segments.Exit / 2f, segments.Exit)
    );
  }

  /// <summary>Where a segment's mesh draws in the mill's authored frame. The mesh's own centre is at (8, 0, 8).</summary>
  /// <param name="span">The segment's span along the roll line, in voxels.</param>
  /// <param name="meshLength">The piece's length its mesh is drawn at, in voxels.</param>
  /// <param name="grooveX">The centre of the groove the piece runs in, in voxels.</param>
  /// <param name="bedY">The height of the piece's underside, in voxels.</param>
  /// <returns>The placement, or null when the segment draws nothing: a span under 0.01 voxel or a
  /// <paramref name="meshLength"/> that is not positive.</returns>
  public static PiecePlacement? Place(
    SegmentSpan span,
    float meshLength,
    float grooveX,
    float bedY
  ) =>
    span.Length < 0.01f || meshLength <= 0f
      ? null
      : new PiecePlacement(
        grooveX,
        bedY,
        span.Centre,
        span.Length / meshLength
      );

  /// <summary>The pose of a segment's mesh from its rest place, as a row-vector matrix in voxels of the mill's authored
  /// frame: stretched to its span along the pass, a mesh lying across the barrel first turned by
  /// <see cref="AcrossTurnRad"/> and so stretched along its x.</summary>
  /// <param name="span">The segment's span along the roll line, in voxels.</param>
  /// <param name="meshLength">The piece's length its mesh is drawn at, in voxels.</param>
  /// <param name="grooveX">The centre of the groove the piece runs in, in voxels.</param>
  /// <param name="bedY">The height of the piece's underside, in voxels.</param>
  /// <param name="across">Whether the piece lies across the barrel.</param>
  /// <returns>A zero scale when <see cref="Place"/> draws nothing.</returns>
  public static Matrix4x4 Pose(
    SegmentSpan span,
    float meshLength,
    float grooveX,
    float bedY,
    bool across
  ) =>
    Place(span, meshLength, grooveX, bedY) is not { } at
      ? Matrix4x4.CreateScale(0f)
      : Matrix4x4.CreateTranslation(-8f, 0f, -8f)
        * Matrix4x4.CreateScale(
          across ? at.StretchZ : 1f,
          1f,
          across ? 1f : at.StretchZ
        )
        * Matrix4x4.CreateRotationY(across ? AcrossTurnRad : 0f)
        * Matrix4x4.CreateTranslation(at.X, at.Y, at.Z);

  /// <summary>Where a rolled piece lies once it has run out of the rolls, as an offset from the principal cell's centre in
  /// blocks of the mill's authored frame: across the barrel at the groove it ran in, along the pass at the middle of its
  /// exit segment, held to the output deck's table: <see cref="RestNear"/> for a short piece, <see cref="RestFar"/> for a
  /// long one.</summary>
  /// <param name="grooveX">The groove's middle across the barrel, in voxels.</param>
  /// <param name="length">The pass length: the rolled piece's length, in voxels.</param>
  /// <param name="feedFar">Whether it was fed from the far deck, which puts the output deck at lower z.</param>
  public static (double X, double Z) RestingOffset(
    float grooveX,
    float length,
    bool feedFar
  ) {
    double along = Math.Clamp(length / 32.0, RestNear, RestFar);
    return ((grooveX - BarrelCentreX) / 16.0, feedFar ? -along : along);
  }
}
