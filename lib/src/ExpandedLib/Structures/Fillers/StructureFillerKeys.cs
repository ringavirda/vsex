using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Migrations;

namespace ExpandedLib.Structures;

/// <summary>The structure filler's absolute link keys <c>cx</c>, <c>cy</c> and <c>cz</c>. The link is saved
/// under <c>ox</c>, <c>oy</c> and <c>oz</c>, the principal's position less the cell's own; the three are
/// written only for an older save's link that names no principal.</summary>
internal sealed class StructureFillerKeys : ISavedKeyMoves {
  public IEnumerable<SavedKeyMove> Moves =>
    new[] { "cx", "cy", "cz" }.Select(key => new SavedKeyMove(
      "exlib.BlockEntityStructureFiller",
      key,
      null
    ));
}
