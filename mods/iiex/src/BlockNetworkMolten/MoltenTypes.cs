using System.Linq;
using ExpandedLib.Industry.Molten;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkMolten;

/// <summary>Defines a horizontal fill footprint (x/z extents) for the molten-surface renderer.</summary>
public struct FillQuadDef {
  public float x1,
    z1,
    x2,
    z2;
}

/// <summary>Reads the molten-surface fill geometry attributes for their <see cref="MoltenRenderer"/>.</summary>
public static class FillQuads {
  /// <summary>Builds the renderer footprint boxes from a resolved <c>fillQuadsByLevel</c> node.</summary>
  /// <returns>One box per quad def, or <paramref name="fallback"/> when the node is missing or empty.</returns>
  public static Cuboidf[] BoxesFrom(JsonObject? quadsNode, Cuboidf fallback) {
    var quadDefs = quadsNode?.AsObject<FillQuadDef[]>();
    return quadDefs is { Length: > 0 }
      ? [.. quadDefs.Select(q => new Cuboidf(q.x1, 0f, q.z1, q.x2, 16f, q.z2))]
      : [fallback];
  }
}
