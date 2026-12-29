namespace ExpandedLib.Motion;

/// <summary>Implemented by a principal's block entity or one of its behaviours to say what its machine is doing, so
/// the boxes of its moving parts follow the drawing. Every member is read on physics threads through the box lookups:
/// it reads synced state, or on the client the pose the entity draws, and must not block or mutate.</summary>
public interface IMotionSource {
  /// <summary>The clips that play and the offsets on them, or null at rest.</summary>
  MotionState? Motion { get; }

  /// <summary><see cref="Motion"/> one server tick before, or null at rest. A click on a moving part's control is
  /// admitted anywhere in the box swept from this pose to the present one.</summary>
  /// <remarks>The default answers <see cref="Motion"/>: a machine that does not move between ticks sweeps
  /// nothing.</remarks>
  MotionState? PreviousMotion => Motion;

  /// <summary>The number behind a <c>value</c> or <c>spin</c> part of the layout.</summary>
  /// <param name="name">The name the part's <c>value</c> key gives.</param>
  /// <returns>The number, in the unit the part's <c>from</c> and <c>to</c> start with, or for a spin the angle in
  /// degrees; null for a name this object does not answer, which leaves the part at rest.</returns>
  float? MotionValue(string name) => null;

  /// <summary><see cref="MotionValue"/> one server tick before; the default answers the present one.</summary>
  /// <param name="name">As in <see cref="MotionValue"/>.</param>
  float? PreviousMotionValue(string name) => MotionValue(name);
}
