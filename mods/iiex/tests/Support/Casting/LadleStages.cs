using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Ladle.Blocks;

namespace IronIndustryExpanded.Tests;

/// <summary>The stages of the ladle's and the support's layouts as <see cref="LayoutStage"/> rows, read from the
/// definitions.</summary>
internal static class LadleStages {
  internal static readonly IReadOnlyList<LayoutStage> Ladle = Of(
    BlockLadle.Definitions("iiex").Single()
  );

  internal static readonly IReadOnlyList<LayoutStage> Support = Of(
    BlockLadleSupport.Definitions("iiex").Single()
  );

  /// <summary>The index of the ladle's stage that lays the lining's last course.</summary>
  internal static int Bath =>
    Ladle
      .Select((s, i) => (s.Name, i))
      .Single(s => s.Name == BlockLadle.BathStage)
      .i;

  /// <summary>The elements stage <paramref name="stage"/> of the ladle draws, each with its children.</summary>
  internal static string[] Subtrees(int stage) =>
    [.. Ladle[stage].Elements.Select(e => e + "/*")];

  private static IReadOnlyList<LayoutStage> Of(ExBlockDef def) =>
    [
      .. DefinitionStages
        .Of(def)
        .Select(s => new LayoutStage(
          (string)s["name"]!,
          [.. s["addElements"]!.Select(e => (string)e!)]
        )),
    ];
}
