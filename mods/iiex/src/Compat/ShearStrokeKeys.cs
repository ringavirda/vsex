using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Migrations;

namespace IronIndustryExpanded.Compat;

/// <summary>
/// The stroke state a shear of an older save keeps: <c>shearSkip</c>, <c>shearCut</c>, <c>shearStrokesOf</c>,
/// <c>shearStrokesDone</c> and <c>shearWaiting</c>. None is read. A stroke under way goes on by
/// <c>benchRemaining</c> and <c>shearTooth</c>, and a piece held between strokes is armed again on load.
/// </summary>
public class ShearStrokeKeys : ISavedKeyMoves {
  private static readonly string[] Keys =
  [
    "shearSkip",
    "shearCut",
    "shearStrokesOf",
    "shearStrokesDone",
    "shearWaiting",
  ];

  /// <inheritdoc/>
  public IEnumerable<SavedKeyMove> Moves =>
    Keys.Select(key => new SavedKeyMove("iiex.BlockEntityShear", key, null));
}
