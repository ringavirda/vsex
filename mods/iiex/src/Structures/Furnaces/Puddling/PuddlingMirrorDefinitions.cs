using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

/// <summary>The hearth, firebox and roof of the mirrored puddling furnace, the firebox on the right as the player
/// faces the door. They are placed from the drawn parts' stacks and have no creative entry and no recipe.</summary>
public class PuddlingMirrorDefinitions : IExBlockDefProvider {
  /// <summary>The three mirrored parts: hearth, firebox, roof.</summary>
  /// <param name="domain">The mod domain the blocks are defined in.</param>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      BlockPuddlingHearth.Hand(domain, mirrored: true),
      BlockPuddlingFirebox.Hand(domain, mirrored: true),
      BlockPuddlingRoof.Hand(domain, mirrored: true),
    ];
}

/// <summary>What the definitions of a puddling furnace part's two hands share.</summary>
internal static class PuddlingHands {
  /// <summary>Declares the two hands of the part whose drawn <c>type</c> state is <paramref name="drawn"/>.</summary>
  public static ExBlockDef BothHands(this ExBlockDef def, string drawn) =>
    def.Behavior(
      "ExSideChoice",
      new {
        key = "type",
        drawn,
        mirror = PuddlingFrame.TypeOf(drawn, true),
        face = "east",
      }
    );

  /// <summary>The drawn footprint in one hand.</summary>
  public static IReadOnlyList<FillerCellSpec> InHand(
    this IReadOnlyList<FillerCellSpec> cells,
    bool mirrored
  ) => mirrored ? cells.MirrorX() : cells;
}
