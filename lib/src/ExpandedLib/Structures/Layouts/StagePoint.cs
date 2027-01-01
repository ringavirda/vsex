using System;

namespace ExpandedLib.Structures;

/// <summary>A stage of the base build or of a refit as one number, and the built stages of both as one key.
/// Without refits a point and a key are the plain stage index.</summary>
/// <remarks>A refit's point is its 1-based place among the block's refits above the low byte, and its 1-based
/// stage in it. A key holds the base stage in the low byte and four bits a refit above it.</remarks>
internal static class StagePoint {
  /// <summary>The refits a block declares at most.</summary>
  internal const int MaxRefits = 5;

  /// <summary>The stages a refit has at most.</summary>
  internal const int MaxStages = 15;

  private const int BaseBits = 8;
  private const int BaseMask = (1 << BaseBits) - 1;
  private const int RefitBits = 4;

  /// <summary>The point of stage <paramref name="stage"/> (1 or more) of the refit at
  /// <paramref name="refit"/> (0 the first declared).</summary>
  internal static int Of(int refit, int stage) =>
    ((refit + 1) << BaseBits) | stage;

  internal static bool IsRefit(int point) =>
    point > BaseMask && point != int.MaxValue;

  /// <summary>The refit of a refit's point, 0 the first declared.</summary>
  internal static int RefitOf(int point) => (point >> BaseBits) - 1;

  /// <summary><paramref name="key"/> with <paramref name="stage"/> stages of the refit at
  /// <paramref name="refit"/> built.</summary>
  internal static int With(int key, int refit, int stage) {
    int shift = BaseBits + (RefitBits * refit);
    return (key & ~(MaxStages << shift)) | (stage << shift);
  }

  /// <summary>Whether <paramref name="point"/> is built in <paramref name="key"/>; for
  /// <see cref="int.MaxValue"/> every base stage is and no refit's.</summary>
  internal static bool Reached(int point, int key) {
    if (!IsRefit(point))
      return key == int.MaxValue || (key & BaseMask) >= point;
    int shift = BaseBits + (RefitBits * RefitOf(point));
    return key != int.MaxValue
      && ((key >> shift) & MaxStages) >= (point & BaseMask);
  }

  /// <summary><paramref name="key"/> cut to what a cell whose last change is <paramref name="lastChange"/>
  /// can tell apart, so equal looks share one number.</summary>
  internal static int Clamp(int key, int lastChange) =>
    lastChange == int.MaxValue || key == int.MaxValue
      ? Math.Min(key, lastChange)
      : Math.Min(key & BaseMask, lastChange);
}
