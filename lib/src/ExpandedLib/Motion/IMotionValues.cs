using System.Collections.Generic;

namespace ExpandedLib.Motion;

/// <summary>Implemented by a block whose layout's moving parts follow named values. The layout load check fails a
/// part that names a value the block does not list, and a listed value no part names.</summary>
public interface IMotionValues {
  /// <summary>The names the block's entity answers through <see cref="IMotionSource"/>.</summary>
  IReadOnlyCollection<string> MotionValues { get; }
}
