using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockStructures;

/// <summary>The load check of a block whose footprint is drawn turned from its <c>side</c> or
/// <c>orientation</c> variant.</summary>
internal static class TurnedFootprint {
  /// <summary>Logs an error when <paramref name="block"/> has no <c>structureTurn</c> attribute: its footprint,
  /// ports and offsets then stand at turn 0.</summary>
  public static void Check(Block block, ILogger logger) {
    if (block.Attributes?["structureTurn"].Exists != true)
      logger.Error(
        "[iiex] {0} has no 'structureTurn' attribute; its footprint stands at turn 0. State \"structureTurn\": 0 if it is drawn so.",
        block.Code
      );
  }
}
