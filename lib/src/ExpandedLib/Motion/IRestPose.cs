using System.Collections.Generic;

namespace ExpandedLib.Motion;

/// <summary>Implemented by a block whose moving parts stand, once it is built and idle, elsewhere than its shape file
/// places them. The see-through preview poses them by it; the block entity takes its first pose from the same
/// members.</summary>
public interface IRestPose {
  /// <summary>The clips the idle machine holds, each at its last frame. A clip the shape lacks moves nothing.</summary>
  IReadOnlyList<string> RestClips { get; }

  /// <summary>The number behind a <c>value</c> or <c>spin</c> part of the layout with the machine idle, as
  /// <see cref="MotionSetup.Values"/> gives it.</summary>
  /// <param name="name">The part's <c>value</c> key.</param>
  /// <returns>Null leaves the part where the shape draws it.</returns>
  float? RestValue(string name) => null;
}
