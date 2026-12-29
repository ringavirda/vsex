using System.Linq;
using ExpandedLib.Blocks;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Tests;

internal static class UndrawnLips {
  /// <summary><paramref name="elements"/>, each a path with its <c>/*</c> suffix, without the ones whose own name
  /// <paramref name="block"/> leaves undrawn; null when <paramref name="elements"/> is null.</summary>
  internal static string[]? Shown(
    Block block,
    IWorldAccessor world,
    string[]? elements
  ) =>
    elements
      ?.Where(e =>
        !((IUndrawnElements)block).Undrawn(world).Contains(e.Split('/')[^2])
      )
      .ToArray();
}
