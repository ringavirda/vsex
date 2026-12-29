using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace ExpandedLib.Helpers;

/// <summary>Shared item-stack helpers: the lookups for interaction help, cached in the API's <c>ObjectCache</c>, and
/// the heat of a stack.</summary>
public static class ExItems {
  private const string WrenchCacheKey = "exlib:wrenchStacks";

  /// <summary>Returns one stack per registered wrench item, for rotate and repair interaction-help icons.</summary>
  public static ItemStack[] WrenchStacks(IWorldAccessor world) {
    if (
      world.Api.ObjectCache.TryGetValue(WrenchCacheKey, out object? cached)
      && cached is ItemStack[] stacks
    )
      return stacks;

    ItemStack[] built =
    [
      .. world
        .Items.Where(i => i.Code?.Path?.Contains("wrench") == true)
        .Select(i => new ItemStack(i)),
    ];
    world.Api.ObjectCache[WrenchCacheKey] = built;
    return built;
  }

  /// <summary>Gives <paramref name="stack"/> the heat <paramref name="temperature"/> as of now; its cooling goes on
  /// from there, the heat is not held. Nothing is written at or below the game's default temperature, so cold stacks
  /// stay equal to each other.</summary>
  /// <param name="world">The world, for its clock.</param>
  /// <param name="stack">The stack to heat.</param>
  /// <param name="temperature">Degrees C.</param>
  public static void SetHeat(
    IWorldAccessor world,
    ItemStack stack,
    float temperature
  ) {
    if (temperature <= GlobalConstants.CollectibleDefaultTemperature)
      return;
    stack.Collectible.SetTemperature(world, stack, temperature, false);
  }

  /// <summary>Gives <paramref name="to"/> the heat <paramref name="from"/> has now, as <see cref="SetHeat"/> does.
  /// <paramref name="from"/> keeps its own.</summary>
  /// <param name="world">The world, for its clock.</param>
  /// <param name="from">The stack to read.</param>
  /// <param name="to">The stack to heat.</param>
  public static void CarryHeat(
    IWorldAccessor world,
    ItemStack from,
    ItemStack to
  ) => SetHeat(world, to, from.Collectible.GetTemperature(world, from));
}
