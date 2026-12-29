using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.Tests;

/// <summary>The cast anvil's principal cell as its layout files give it, read from the definition.</summary>
internal static class CastAnvilCells {
  /// <summary>The principal cell of the faced anvil or the bare one, in cell units, unturned.</summary>
  internal static CellBoxes Principal(bool faced) =>
    CellBoxes.Read(
      new JsonObject(
        DefinitionLayouts.Resolved(BlockCastAnvil.Definitions("iiex").Single())[
          "attributesByType"
        ]![faced ? "*" : $"*-{BlockCastAnvil.Bare}"]!["principalCell"]!
      )
    )!;
}
