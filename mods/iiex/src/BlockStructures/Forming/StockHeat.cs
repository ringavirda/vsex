using System.Collections.Generic;
using ExpandedLib.Helpers;
using IronIndustryExpanded.BlockStructures.Forming.Items;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace IronIndustryExpanded.BlockStructures.Forming;

/// <summary>The heat a piece of stock keeps when a machine or the grid makes another stack from it. A temperature at or
/// below the game's default is cold and writes no attribute, so cold stacks stay equal to each other.</summary>
public static class StockHeat {
  /// <summary>Degrees C at which wrought iron stock melts.</summary>
  public const float IronMeltingPoint = 1500f;

  /// <summary>The melting point of <paramref name="stack"/>; the stock items declare none, as the game would print it
  /// as a smelting temperature, and take <see cref="IronMeltingPoint"/>.</summary>
  /// <param name="world">The world the melting point is read in.</param>
  /// <param name="stack">The stack to read.</param>
  /// <returns>Degrees C; 0 for an item that is no stock and has no melting point.</returns>
  public static float MeltingPoint(IWorldAccessor world, ItemStack stack) {
    float own = stack.Collectible.GetMeltingPoint(
      world,
      null,
      new DummySlot(stack)
    );
    return own <= 0f && stack.Collectible is ItemStockPiece
      ? IronMeltingPoint
      : own;
  }

  /// <summary>Gives <paramref name="stack"/> the heat <paramref name="temperature"/> as of now; its cooling goes on
  /// from there, the heat is not held. Nothing is written for a cold temperature.</summary>
  /// <param name="world">The world, for its clock.</param>
  /// <param name="stack">The stack to heat.</param>
  /// <param name="temperature">Degrees C.</param>
  public static void Set(
    IWorldAccessor world,
    ItemStack stack,
    float temperature
  ) => ExItems.SetHeat(world, stack, temperature);

  /// <summary>Gives <paramref name="to"/> the heat <paramref name="from"/> has now.</summary>
  public static void Carry(
    IWorldAccessor world,
    ItemStack from,
    ItemStack to
  ) => ExItems.CarryHeat(world, from, to);

  /// <summary>The mean temperature of pieces, each weighted by its count, as the game's stack merge averages.</summary>
  /// <param name="world">The world, for its clock.</param>
  /// <param name="pieces">Stacks with the number of their items that count; a null stack or a count under 1 is
  /// skipped.</param>
  /// <returns>Degrees C; the game's default temperature when nothing counts.</returns>
  public static float Mean(
    IWorldAccessor world,
    IEnumerable<(ItemStack? Stack, int Count)> pieces
  ) {
    float sum = 0f;
    int count = 0;
    foreach ((ItemStack? stack, int n) in pieces) {
      if (stack == null || n < 1)
        continue;
      sum += n * stack.Collectible.GetTemperature(world, stack);
      count += n;
    }
    return count == 0
      ? GlobalConstants.CollectibleDefaultTemperature
      : sum / count;
  }
}
