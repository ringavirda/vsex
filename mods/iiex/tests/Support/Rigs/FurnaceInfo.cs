using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Tapping;

namespace IronIndustryExpanded.Tests;

/// <summary>Reads a furnace's block info text without the one-second cache.</summary>
internal static class FurnaceInfo {
  /// <summary>The info text of <paramref name="furnace"/> rebuilt now.</summary>
  /// <param name="furnace">The furnace to read.</param>
  /// <param name="tap">The tap looked at, or null.</param>
  /// <param name="board">Whether a control board reads it.</param>
  internal static string Read(
    BlockEntityFurnaceCore furnace,
    FurnaceTapHole? tap = null,
    bool board = false
  ) {
    ReflectionHelpers.SetField(furnace, "_cachedInfoText", null);
    return furnace.InfoText(tap, board);
  }
}
