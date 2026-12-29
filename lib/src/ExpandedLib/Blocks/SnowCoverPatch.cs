using System.Linq;
using ExpandedLib.Helpers;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace ExpandedLib.Blocks;

/// <summary>Resolves the snow cover variants of a block with a <c>cover</c> group
/// (<c>notSnowCovered</c>, <c>snowCovered1</c> to <c>snowCovered3</c>, <c>snowLevel</c>) from its
/// whole code, where vanilla's <see cref="Block.OnLoaded"/> builds them from the first
/// dash-segment. Applies to exlib's blocks and those of a mod that lists exlib among its
/// dependencies; every other block keeps what vanilla found. A block with a block entity in any of
/// its covers is left out: vanilla melts snow with <c>SetBlock</c>, which removes the entity and
/// what it holds. A block class that overrides <c>OnLoaded</c> without calling the base escapes
/// it.</summary>
[HarmonyPatch]
internal static class SnowCoverPatch {
  private const string ExlibDomain = "exlib";

  [HarmonyPatch(typeof(Block), nameof(Block.OnLoaded))]
  [HarmonyPostfix]
  public static void FromWholeCode(Block __instance, ICoreAPI api) {
    Block block = __instance;
    if (
      block.Variant?["cover"] is not { } cover
      || (cover != "free" && !cover.Contains("snow"))
      || !DependsOnExlib(api.ModLoader, block.Code.Domain)
    )
      return;
    Block?[] covers =
    [
      Cover(api.World, block, "free"),
      Cover(api.World, block, "snow"),
      Cover(api.World, block, "snow2"),
      Cover(api.World, block, "snow3"),
    ];
    if (covers.Any(c => c?.EntityClass != null))
      return;
    block.notSnowCovered = covers[0];
    block.snowCovered1 = covers[1];
    block.snowCovered2 = covers[2];
    block.snowCovered3 = covers[3];
    block.snowLevel =
      block == block.snowCovered1 ? 1
      : block == block.snowCovered2 ? 2
      : block == block.snowCovered3 ? 3
      : 0;
  }

  /// <summary>The bare variant of a snowed block that holds a block entity and has no snow variants
  /// of its own, so nothing ever melts it. Only the game's blocks and those of exlib and the mods
  /// that depend on it are looked at, after their <c>OnLoaded</c>.</summary>
  /// <returns>Null for any other block, and when the bare variant is missing or holds another
  /// entity.</returns>
  internal static Block? BareOfStuckSnow(Block block, ICoreAPI api) {
    if (
      block.EntityClass == null
      || block.notSnowCovered != null
      || block.Variant?["cover"]?.StartsWith("snow") != true
      || (
        block.Code.Domain != GlobalConstants.DefaultDomain
        && !DependsOnExlib(api.ModLoader, block.Code.Domain)
      )
    )
      return null;
    Block? bare = Cover(api.World, block, "free");
    return bare?.EntityClass == block.EntityClass ? bare : null;
  }

  private static Block? Cover(
    IWorldAccessor world,
    Block block,
    string state
  ) => world.GetBlock(block.WithVariant("cover", state));

  private static bool DependsOnExlib(IModLoader mods, string domain) =>
    domain == ExlibDomain
    || mods.GetMod(domain)?.Info.Dependencies.Any(d => d.ModID == ExlibDomain)
      == true;
}
