using System.Collections.Generic;
using ExpandedLib.Migrations;

namespace SteelmakingExpanded.Compat;

/// <summary>
/// The status text a cowper stove of 0.10.1 and before saved, <c>lastStatus</c>. The text is worked out from
/// <c>stoveState</c> and <c>stoveMedium</c>, which the stove sets on its next tick.
/// </summary>
public class CowperStatusKey : ISavedKeyMoves {
  /// <inheritdoc/>
  public IEnumerable<SavedKeyMove> Moves =>
    [new("smex.BlockEntityCowperStove", "lastStatus", null)];
}
