using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Machines;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace IronIndustryExpanded.Structures.Crafting.DesignTable;

/// <summary>A system or kind, the categories <see cref="DiagramCatalogue.Diagrams"/> lists under.</summary>
/// <param name="Code">A system or kind code.</param>
/// <param name="IsKind">True for one of the five kinds, false for one of the eight systems.</param>
public sealed record DiagramCategory(string Code, bool IsKind);

/// <summary>What a diagram makes at one place: a station, or the hand grid.</summary>
/// <param name="Station">The block that holds the diagram slot; null for the hand grid.</param>
/// <param name="Products">One entry per layout, in the load order of its first recipe; each holds the layout's
/// distinct products, one per variant.</param>
public sealed record DiagramProducts(
  Block? Station,
  IReadOnlyList<IReadOnlyList<ItemStack>> Products
);

/// <summary>Whether a diagram stays in its slot or is taken by each craft.</summary>
public enum DiagramFate {
  /// <summary>No recipe takes the diagram, or every one keeps it.</summary>
  Kept,

  /// <summary>Every recipe takes one diagram per craft.</summary>
  Spent,

  /// <summary>Some recipes keep it and some take it.</summary>
  Both,
}

/// <summary>The design table's lists: the trade column, the diagrams of a trade, the diagrams under a category, and what a
/// diagram makes. Reads items, recipes and blocks only, no client types.</summary>
public static class DiagramCatalogue {
  /// <summary>The design table's column: the trades.</summary>
  /// <param name="world">The world whose diagrams are read.</param>
  /// <returns>Ours in <see cref="DiagramTypes.TradeCodes"/> order, then every other mod's trade a loaded
  /// diagram names, by name in the player's language, then <see cref="DiagramTypes.OtherTrade"/> when a
  /// diagram is in it. A name is <see cref="TradeName"/>.</returns>
  public static IReadOnlyList<string> Entries(IWorldAccessor world) {
    HashSet<string> found =
    [
      .. world
        .Items.Where(RecipeDiagram.IsDiagram)
        .Select(i => DiagramTypes.Trade(world, i)),
    ];
    bool other = found.Remove(DiagramTypes.OtherTrade);
    found.ExceptWith(DiagramTypes.TradeCodes);
    return
    [
      .. DiagramTypes.TradeCodes,
      .. found.OrderBy(TradeName, StringComparer.CurrentCultureIgnoreCase),
      .. other ? [DiagramTypes.OtherTrade] : Array.Empty<string>(),
    ];
  }

  /// <summary>The player's-language name of a trade.</summary>
  /// <param name="trade">A code of <see cref="Entries"/>.</param>
  /// <returns><c>{domain}:diagramtrade-{name}</c> for a <c>domain:name</c> trade, else
  /// <c>iiex:diagramtrade-{code}</c>.</returns>
  public static string TradeName(string trade) {
    AssetLocation code = TradeLocation(trade);
    return Lang.Get(code.Domain + ":diagramtrade-" + code.Path);
  }

  internal static AssetLocation TradeLocation(string trade) =>
    trade.Contains(':')
      ? new AssetLocation(trade)
      : new AssetLocation("iiex", trade);

  /// <summary>The diagrams of one trade.</summary>
  /// <param name="world">The world whose items are read.</param>
  /// <param name="trade">A code of <see cref="Entries"/>.</param>
  /// <returns>Every loaded diagram of the trade, by the stage that first needs it, a diagram no stage
  /// needs after them, then by name in the player's language.</returns>
  public static IReadOnlyList<Item> InTrade(
    IWorldAccessor world,
    string trade
  ) => Ordered(world, i => DiagramTypes.Trade(world, i) == trade);

  /// <summary>The diagrams whose name contains a text, across every trade.</summary>
  /// <param name="world">The world whose items are read.</param>
  /// <param name="text">The text, matched without regard to case against the name in the player's
  /// language.</param>
  /// <returns>The matches in the order of <see cref="InTrade"/>, trade after trade; every diagram when
  /// <paramref name="text"/> is empty.</returns>
  public static IReadOnlyList<Item> Search(IWorldAccessor world, string text) =>
    [
      .. Entries(world)
        .SelectMany(t =>
          InTrade(world, t)
            .Where(i =>
              Name(i)
                .Contains(
                  text.Trim(),
                  StringComparison.CurrentCultureIgnoreCase
                )
            )
        ),
    ];

  private static IReadOnlyList<Item> Ordered(
    IWorldAccessor world,
    System.Func<Item, bool> pick
  ) =>
    [
      .. world
        .Items.Where(i => RecipeDiagram.IsDiagram(i) && pick(i))
        .OrderBy(i => DiagramTypes.Stage(world, i))
        .ThenBy(Name, StringComparer.CurrentCultureIgnoreCase),
    ];

  /// <summary>The diagrams listed under a category.</summary>
  /// <param name="world">The world whose items are read.</param>
  /// <param name="entry">A system or kind.</param>
  /// <returns>Every loaded diagram with that system or kind, by name in the player's language; a
  /// diagram with several systems is in each of their lists.</returns>
  public static IReadOnlyList<Item> Diagrams(
    IWorldAccessor world,
    DiagramCategory entry
  ) =>
    [
      .. world
        .Items.Where(i =>
          RecipeDiagram.IsDiagram(i)
          && (
            entry.IsKind
              ? DiagramTypes.Kind(world, i) == entry.Code
              : DiagramTypes.Systems(world, i).Contains(entry.Code)
          )
        )
        .OrderBy(Name, StringComparer.CurrentCultureIgnoreCase),
    ];

  /// <summary>What a diagram makes: its keyed recipes' products under the station that holds the
  /// slot, then the products of every recipe that still takes it as a grid ingredient.</summary>
  /// <param name="world">The world whose recipes and blocks are read.</param>
  /// <param name="diagram">A diagram item.</param>
  /// <returns>At most one group per station, then one for the hand grid; empty when nothing is made
  /// from the diagram. A recipe whose product the running release withholds is left out. A station's products are grouped by <see cref="WorkbenchPatterns.LayoutName"/>; the
  /// hand grid's are one entry each.</returns>
  public static IReadOnlyList<DiagramProducts> Uses(
    IWorldAccessor world,
    Item diagram
  ) {
    var groups = new List<DiagramProducts>();
    var byStation = new Dictionary<Block, List<List<ItemStack>>>();
    var layouts = new Dictionary<(Block, string), List<ItemStack>>();
    foreach (GridRecipe recipe in Makes(world, diagram)) {
      CollectibleObject? made = recipe.Output?.ResolvedItemStack?.Collectible;
      if (made == null)
        continue;
      Block? station = RecipeDiagram
        .MadeAt(world, made)
        .FirstOrDefault(u => ReferenceEquals(u.Recipe, recipe))
        ?.Station;
      if (station == null)
        continue;
      if (!byStation.TryGetValue(station, out List<List<ItemStack>>? list)) {
        byStation[station] = list = [];
        groups.Add(new DiagramProducts(station, list));
      }
      ItemStack output = recipe.Output!.ResolvedItemStack;
      var key = (station, WorkbenchPatterns.LayoutName(output));
      if (!layouts.TryGetValue(key, out List<ItemStack>? layout)) {
        layouts[key] = layout = [];
        list.Add(layout);
      }
      AddDistinct(layout, output);
    }

    var hand = new List<List<ItemStack>>();
    foreach (GridRecipe recipe in world.GridRecipes)
      if (
        RecipeDiagram.Of(recipe) == null
        && recipe.Output?.ResolvedItemStack != null
        && TakesAsIngredient(recipe, diagram)
      )
        AddDistinctLayout(hand, recipe.Output.ResolvedItemStack);
    if (hand.Count > 0)
      groups.Add(new DiagramProducts(null, hand));
    return groups;
  }

  /// <summary>Whether a craft keeps the diagram.</summary>
  /// <param name="world">The world whose recipes are read.</param>
  /// <param name="diagram">A diagram item.</param>
  /// <returns><see cref="DiagramFate.Spent"/> when every recipe using it takes one,
  /// <see cref="DiagramFate.Both"/> when they differ, else <see cref="DiagramFate.Kept"/>; a recipe whose
  /// product the running release withholds is not counted.</returns>
  public static DiagramFate KeptOrSpent(IWorldAccessor world, Item diagram) {
    var spent = new List<bool>();
    foreach (GridRecipe recipe in Makes(world, diagram))
      spent.Add(RecipeDiagram.Consumes(recipe));
    foreach (GridRecipe recipe in world.GridRecipes)
      if (
        RecipeDiagram.Of(recipe) == null
        && TakesAsIngredient(recipe, diagram, spentOnly: true)
      )
        spent.Add(true);
    if (spent.Count == 0 || !spent.Contains(true))
      return DiagramFate.Kept;
    return spent.Contains(false) ? DiagramFate.Both : DiagramFate.Spent;
  }

  private static IEnumerable<GridRecipe> Makes(
    IWorldAccessor world,
    Item diagram
  ) {
    IReadOnlySet<string> withheld = ExReleases.WithheldCodes;
    return RecipeDiagram
      .Makes(world, diagram.Code.ToString())
      .Where(r =>
        r.Output?.ResolvedItemStack?.Collectible?.Code is not { } code
        || !withheld.Contains(code.ToString())
      );
  }

  private static string Name(Item diagram) =>
    diagram.GetHeldItemName(new ItemStack(diagram));

  private static bool TakesAsIngredient(
    GridRecipe recipe,
    Item diagram,
    bool spentOnly = false
  ) =>
    recipe.ResolvedIngredients?.Any(i =>
      i?.Code?.Equals(diagram.Code) == true
      && !(spentOnly && RecipeDiagram.IsKept(i))
    ) == true;

  private static void AddDistinctLayout(
    List<List<ItemStack>> list,
    ItemStack stack
  ) {
    if (!list.Any(l => l[0].Collectible.Code.Equals(stack.Collectible.Code)))
      list.Add([stack.Clone()]);
  }

  private static void AddDistinct(List<ItemStack> list, ItemStack stack) {
    if (!list.Any(s => s.Collectible.Code.Equals(stack.Collectible.Code)))
      list.Add(stack.Clone());
  }
}
