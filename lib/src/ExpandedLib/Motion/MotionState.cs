using System.Collections.Generic;

namespace ExpandedLib.Motion;

/// <summary>What a machine's shape is doing at one moment: the clips that play and the offsets on top of them. It holds
/// no game object, so a server and a client state the same motion alike.</summary>
/// <param name="clips">The clips that play, summed by weight; empty for a shape at rest.</param>
/// <param name="offsets">The offsets on top; null for none. Several of one element add up.</param>
public sealed class MotionState(
  IReadOnlyList<MotionClip> clips,
  IReadOnlyList<MotionOffset>? offsets = null
) {
  /// <summary>The clips that play.</summary>
  public IReadOnlyList<MotionClip> Clips { get; } = clips;

  /// <summary>The offsets on top of the clips.</summary>
  public IReadOnlyList<MotionOffset> Offsets { get; } = offsets ?? [];

  /// <summary>One clip at full weight and nothing else.</summary>
  /// <param name="clip">Animation code.</param>
  /// <param name="frame">Frame of the clip, as <see cref="MotionClip.Frame"/>.</param>
  public static MotionState At(string clip, float frame) =>
    new([new MotionClip(clip, frame)]);
}
