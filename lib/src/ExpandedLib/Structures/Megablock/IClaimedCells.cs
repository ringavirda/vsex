using System.Collections.Generic;

namespace ExpandedLib.Structures;

/// <summary>On the block entity of a <see cref="BlockFilledMegastructure"/>: the cells it holds beyond its block's
/// declaration, taken through <see cref="FootprintClaims.Claim"/>. <c>ReservedCells</c> adds them, so breaking the
/// part clears them and the load pass leaves them.</summary>
public interface IClaimedCells {
  /// <summary>The claimed cells at their world positions, from the entity's own saved state; empty when none is
  /// held. A cell of the declaration is not listed.</summary>
  IReadOnlyList<FillerCell> ClaimedCells { get; }
}
