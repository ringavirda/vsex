using System.Collections.Generic;
using ExpandedLib.Migrations;

namespace IronIndustryExpanded.Compat;

/// <summary>
/// The second copy of a disengaging coupling's lever that an older save holds, <c>couplingThrown</c>. Every such save
/// holds the lever under <c>mpOverrunThrown</c> too, which is the one read.
/// </summary>
public class CouplingLeverKey : ISavedKeyMoves {
  /// <inheritdoc/>
  public IEnumerable<SavedKeyMove> Moves =>
    [new("iiex.BlockEntityDisengagingCoupling", "couplingThrown", null)];
}
