using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>Sets a furnace part's attach faces from the layout it stands in: a face attaches where the cell beyond
/// it is outside the layout or holds a laid block, and refuses where that cell is the furnace's own body (a filler
/// or a part) or an open cell.</summary>
internal static class LayoutAttach {
  /// <summary>The cells with <see cref="FillerCellSpec.AttachFaces"/> derived from <paramref name="draw"/>.</summary>
  /// <param name="cells">The part's filler cells, by north-frame offset from its principal.</param>
  /// <param name="draw">The furnace's layout, drawn on a scratch definition.</param>
  /// <param name="partCode">The part's code without its side segment, for example <c>iiex:furnace-puddlingroof</c>.</param>
  /// <param name="partCodes">The code of every part in the layout, without side segments.</param>
  /// <exception cref="InvalidOperationException">The layout holds no cell of <paramref name="partCode"/>, or more than one.</exception>
  internal static IReadOnlyList<FillerCellSpec> Derive(
    this IReadOnlyList<FillerCellSpec> cells,
    Action<MultiblockLayoutBuilder> draw,
    string partCode,
    IReadOnlyCollection<string> partCodes
  ) {
    JToken structure = ExBlockDef
      .Create("iiex", "layoutprobe")
      .MultiblockLayout(draw)
      .ToJson()["attributes"]!["multiblockStructure"]!;
    var codeOf = ((JObject)structure["blockNumbers"]!)
      .Properties()
      .ToDictionary(p => (int)p.Value, p => p.Name);
    var layout = new Dictionary<(int X, int Y, int Z), string>();
    foreach (JToken o in (JArray)structure["offsets"]!)
      layout[((int)o["x"]!, (int)o["y"]!, (int)o["z"]!)] = codeOf[(int)o["w"]!];

    (int X, int Y, int Z)[] at = layout
      .Where(e => BaseOf(e.Value) == partCode)
      .Select(e => e.Key)
      .ToArray();
    if (at.Length != 1)
      throw new InvalidOperationException(
        $"The layout holds {at.Length} cells of {partCode}, not one."
      );
    (int px, int py, int pz) = at[0];

    var own = cells.Select(c => (c.X, c.Y, c.Z)).ToHashSet();
    own.Add((0, 0, 0));
    var air = new AssetLocation("game:air");

    return cells.WithAttachFaces(
      (cell, face) => {
        (int X, int Y, int Z) beside = (
          cell.X + face.Normali.X,
          cell.Y + face.Normali.Y,
          cell.Z + face.Normali.Z
        );
        if (own.Contains(beside))
          return false;
        if (
          !layout.TryGetValue(
            (px + beside.X, py + beside.Y, pz + beside.Z),
            out string? code
          )
        )
          return true;
        if (code == ExCodes.Filler || partCodes.Contains(BaseOf(code)))
          return false;
        return !WildcardUtil.Match(new AssetLocation(code), air);
      }
    );
  }

  private static string BaseOf(string code) {
    int dash = code.LastIndexOf('-');
    return dash < 0 ? code : code[..dash];
  }
}
