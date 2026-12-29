using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Migrations;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.Compat;

/// <summary>
/// The slag hole a cupola hearth of an older save was built with: its two stages, <c>slag-hole</c> and
/// <c>slag-hole-plate</c>, and the keys of the hole itself. A hearth saved at either stage stands at
/// <c>iron-tap-plate</c>; what the two stages were paid with is not handed back.
/// </summary>
public class CupolaSlagHole : ISavedKeyMoves {
  private const string Owner = "iiex.BlockEntityCupolaFurnace";
  private const string Stage = "currentStage";
  private const string StageName = "currentStageName";

  // The index of iron-tap-plate, and of the two stages after it that the older table had.
  private const int Plate = 4;
  private const int SlagPlate = 6;

  private static readonly string[] Keys =
  [
    "slagPlugged",
    "slagStreamPouring",
    "slagStreamMetal",
    "slagStreamTemperature",
  ];

  /// <inheritdoc/>
  public IEnumerable<SavedKeyMove> Moves =>
    Keys.Select(key => new SavedKeyMove(Owner, key, null));

  /// <summary>Puts the construction stage <paramref name="tree"/> saved under the older table onto the present
  /// one, in place. A tree with no stage name is of the older table when it stores the slag hole's brick.</summary>
  /// <param name="tree">The tree being loaded, before the construction reads it.</param>
  internal static void Rewrite(ITreeAttribute tree) {
    string? name = tree.GetString(StageName);
    if (name is "slag-hole" or "slag-hole-plate") {
      tree.SetString(StageName, "iron-tap-plate");
      tree.SetInt(Stage, Plate);
    } else if (
        name is null
        && tree.GetTreeAttribute("wildcards") is { } wildcards
        && wildcards.HasAttribute("brick5")
      ) {
      int stage = tree.GetInt(Stage);
      tree.SetInt(
        Stage,
        stage <= SlagPlate ? Plate : stage - (SlagPlate - Plate)
      );
      wildcards.RemoveAttribute("brick5");
    }
  }
}
