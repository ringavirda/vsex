using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.Tests;

/// <summary>The cells, principal and controls a definition's layout file gives its block.</summary>
internal static class LayoutCells {
  /// <summary>The filler cells of <paramref name="def"/> that have boxes, by offset from the principal.</summary>
  internal static IReadOnlyDictionary<(int X, int Y, int Z), CellBoxes> Of(
    ExBlockDef def
  ) =>
    (
      (JArray?)DefinitionLayouts.Resolved(def)["attributes"]!["fillerOffsets"]
      ?? []
    )
      .Select(r =>
        (
          At: ((int)r["x"]!, (int)r["y"]!, (int)r["z"]!),
          Boxes: CellBoxes.Read(new JsonObject(r))
        )
      )
      .Where(c => c.Boxes != null)
      .ToDictionary(c => c.At, c => c.Boxes!);

  /// <summary>The boxes of the principal's own cell, or null when it keeps the vanilla boxes.</summary>
  internal static CellBoxes? Principal(ExBlockDef def) =>
    DefinitionLayouts.Resolved(def)["attributes"]!["principalCell"]
      is JObject principal
      ? CellBoxes.Read(new JsonObject(principal))
      : null;

  /// <summary>The control table of <paramref name="def"/>.</summary>
  internal static IReadOnlyList<BlockControl> Controls(ExBlockDef def) =>
    BlockControls.Parse(
      new JsonObject(DefinitionLayouts.Resolved(def)["attributes"]!["controls"])
    );
}
