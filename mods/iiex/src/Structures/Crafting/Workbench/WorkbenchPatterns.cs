using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Machines;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Structures.Crafting.Workbench;

/// <summary>How a grid cell disagrees with the recipe chosen for it.</summary>
public enum WorkbenchMark {
  /// <summary>The cell is empty and the recipe wants an ingredient there.</summary>
  Shadow,

  /// <summary>The cell holds a stack the recipe does not want there, or wants nothing there.</summary>
  Wrong,

  /// <summary>The cell holds the right ingredient in a smaller count than the recipe needs.</summary>
  Short,
}

/// <summary>One grid cell the window marks.</summary>
/// <param name="Slot">The grid slot, from 0 to 24 in row-major order.</param>
/// <param name="Wants">The ingredient the recipe wants in the cell; null where it wants nothing.</param>
/// <param name="Shows">The stack a shadow draws, sized to the ingredient's count; null for a mark other than
/// a shadow, and for a wildcard ingredient no laid stack of its key has fixed, which the window cycles through
/// <see cref="WorkbenchPatterns.Variants"/>.</param>
/// <param name="Mark">How the cell disagrees.</param>
public sealed record WorkbenchCell(
  int Slot,
  CraftingRecipeIngredient? Wants,
  ItemStack? Shows,
  WorkbenchMark Mark
);

/// <summary>One step of a recipe's bench sequence, resolved for display.</summary>
/// <param name="Tools">Every loaded item the step's tool pattern takes; empty for an empty hand.</param>
/// <param name="Offhands">Every loaded item the step's offhand pattern takes; empty for none.</param>
/// <param name="Help">The step's help lang code; null when it has none.</param>
/// <param name="Hits">The finished tool swings the step takes.</param>
public sealed record WorkbenchStepLine(
  IReadOnlyList<ItemStack> Tools,
  IReadOnlyList<ItemStack> Offhands,
  string? Help,
  int Hits
) {
  /// <summary>The stack of <paramref name="stacks"/> shown on a turn, each in order and then the first again.</summary>
  /// <param name="turn">The count of turns since the client started, 0 or more.</param>
  /// <returns>The stack; null for an empty list.</returns>
  public static ItemStack? Shown(IReadOnlyList<ItemStack> stacks, long turn) =>
    stacks.Count == 0 ? null : stacks[(int)(turn % stacks.Count)];
}

/// <summary>What the workbench's diagram slot makes, as data for the window: the recipes keyed to the
/// diagram, where a chosen one shadows in the grid and the steps it takes. Holds no client types.</summary>
public static class WorkbenchPatterns {
  /// <summary>The loaded grid recipes keyed to <paramref name="diagram"/>.</summary>
  /// <param name="world">The world whose <c>GridRecipes</c> are read.</param>
  /// <param name="diagram">The diagram's full code; null for an empty slot.</param>
  /// <returns>The recipes in load order; empty for null.</returns>
  public static IReadOnlyList<GridRecipe> Members(
    IWorldAccessor world,
    string? diagram
  ) =>
    diagram == null
      ? []
      : [.. world.GridRecipes.Where(r => RecipeDiagram.Of(r) == diagram)];

  /// <summary>The recipe the window names for the grid: <paramref name="laid"/>, except a recipe keyed to no
  /// diagram while the grid holds nothing the chosen row does not want.</summary>
  /// <param name="world">The world the cells are matched in.</param>
  /// <param name="laid">The recipe the grid satisfies; null for none.</param>
  /// <param name="chosen">The variants of the chosen row; null when no row is chosen.</param>
  /// <param name="grid">The 25 grid slots.</param>
  /// <returns>Null when <paramref name="laid"/> is null or the grid is partway to the chosen row.</returns>
  internal static GridRecipe? Shown(
    IWorldAccessor world,
    GridRecipe? laid,
    IReadOnlyList<GridRecipe>? chosen,
    ItemSlot[] grid
  ) =>
    laid != null
    && chosen != null
    && RecipeDiagram.Of(laid) == null
    && chosen.Any(r =>
      Cells(r, grid, world).All(c => c.Mark != WorkbenchMark.Wrong)
    )
      ? null
      : laid;

  /// <summary>The name of a stack without its variant: the stack's lang entry by code, so a canal piece in
  /// any brick reads as the one layout.</summary>
  /// <param name="stack">The stack named.</param>
  /// <returns>The lang entry of the collectible's code, wildcard entries included; the key itself when none
  /// matches.</returns>
  public static string LayoutName(ItemStack stack) {
    AssetLocation code = stack.Collectible.Code;
    return Lang.GetMatching(
      code.Domain + ":" + stack.Collectible.ItemClass.Name() + "-" + code.Path
    );
  }

  /// <summary>The recipes keyed to <paramref name="diagram"/>, one group per layout: recipes whose products
  /// share their <see cref="LayoutName"/> are one group, whatever their names and variants.</summary>
  /// <param name="world">The world whose <c>GridRecipes</c> are read.</param>
  /// <param name="diagram">The diagram's full code; null for an empty slot.</param>
  /// <returns>The groups in the load order of their first recipe; empty for null.</returns>
  public static IReadOnlyList<IReadOnlyList<GridRecipe>> Groups(
    IWorldAccessor world,
    string? diagram
  ) =>
    [
      .. Members(world, diagram)
        .GroupBy(r =>
          r.Output?.ResolvedItemStack is { } made
            ? LayoutName(made)
            : r.Name?.ToString()
        )
        .Select(g => (IReadOnlyList<GridRecipe>)[.. g]),
    ];

  /// <summary>Where a recipe smaller than the grid shadows: the offset in grid slots of its top left cell.</summary>
  /// <param name="recipe">The chosen recipe.</param>
  /// <param name="grid">The bench's 25 grid slots.</param>
  /// <returns>The place where most laid stacks agree with the recipe's cells; the first in reading order on a
  /// tie, and the top left (0) for an empty grid, a shapeless recipe or a recipe as large as the grid.</returns>
  public static int Origin(GridRecipe recipe, ItemSlot[] grid) {
    if (recipe.Shapeless)
      return 0;
    int best = 0;
    int bestAgree = -1;
    for (
      int row = 0;
      row <= BlockEntityWorkbench.GridHeight - recipe.Height;
      row++
    )
      for (
        int col = 0;
        col <= BlockEntityWorkbench.GridWidth - recipe.Width;
        col++
      ) {
        int origin = (row * BlockEntityWorkbench.GridWidth) + col;
        int agree = 0;
        for (int i = 0; i < recipe.ResolvedIngredients!.Length; i++) {
          int slot =
            origin
            + (i / recipe.Width * BlockEntityWorkbench.GridWidth)
            + (i % recipe.Width);
          if (
            recipe.ResolvedIngredients[i] is { } wants
            && grid[slot].Itemstack is { } stack
            && wants.SatisfiesAsIngredient(stack, false)
          )
            agree++;
        }
        if (agree > bestAgree) {
          best = origin;
          bestAgree = agree;
        }
      }
    return best;
  }

  /// <summary>The cells to draw for a chosen recipe over the laid grid. Writes nothing to the grid.</summary>
  /// <param name="recipe">The chosen recipe.</param>
  /// <param name="grid">The bench's 25 grid slots.</param>
  /// <param name="world">The world the ingredients' variants are searched in.</param>
  /// <returns>One cell per disagreeing slot, in slot order; empty once the grid matches the recipe.</returns>
  public static IReadOnlyList<WorkbenchCell> Cells(
    GridRecipe recipe,
    ItemSlot[] grid,
    IWorldAccessor world
  ) {
    CraftingRecipeIngredient?[] wanted = Wanted(recipe, Origin(recipe, grid));
    var cells = new List<WorkbenchCell>();
    for (int slot = 0; slot < wanted.Length; slot++) {
      CraftingRecipeIngredient? wants = wanted[slot];
      ItemStack? laid = grid[slot].Itemstack;
      if (laid == null) {
        if (wants != null)
          cells.Add(
            new WorkbenchCell(
              slot,
              wants,
              Shown(wants, wanted, grid),
              WorkbenchMark.Shadow
            )
          );
      } else if (wants == null || !wants.SatisfiesAsIngredient(laid, false))
        cells.Add(new WorkbenchCell(slot, wants, null, WorkbenchMark.Wrong));
      else if (laid.StackSize < wants.Quantity)
        cells.Add(new WorkbenchCell(slot, wants, null, WorkbenchMark.Short));
    }
    return cells;
  }

  /// <summary>The grid slots a layout takes: a laid stack the layout's recipes want in its cell.</summary>
  /// <param name="layout">The recipes of one layout, as <see cref="Groups"/> returns them.</param>
  /// <param name="grid">The bench's 25 grid slots.</param>
  /// <returns>25 flags in slot order; a slot is taken when its stack satisfies the ingredient any recipe of the
  /// layout wants at that cell, or any ingredient of a shapeless recipe. An empty slot is never taken.</returns>
  public static bool[] Taken(IReadOnlyList<GridRecipe> layout, ItemSlot[] grid) {
    var taken = new bool[grid.Length];
    foreach (GridRecipe recipe in layout) {
      CraftingRecipeIngredient?[] wanted = Wanted(recipe, Origin(recipe, grid));
      for (int slot = 0; slot < grid.Length; slot++)
        if (grid[slot].Itemstack is { } laid)
          taken[slot] |= recipe.Shapeless
            ? wanted.Any(w => w?.SatisfiesAsIngredient(laid, false) == true)
            : wanted[slot]?.SatisfiesAsIngredient(laid, false) == true;
    }
    return taken;
  }

  /// <summary>The captured ingredient a grid mixes: the grid fits a layout of a recipe keyed to
  /// <paramref name="diagram"/> with each captured cell taking any variant of its ingredient, and the stacks
  /// laid in the cells of one capture are not all the same item.</summary>
  /// <param name="world">The world whose <c>GridRecipes</c> are read.</param>
  /// <param name="diagram">The diagram's full code; null for an empty slot.</param>
  /// <param name="grid">The bench's 25 grid slots.</param>
  /// <returns>The capture's name (<c>brick</c>, <c>wood</c>), or null when the grid fits no layout or mixes
  /// nothing, a grid that matches a recipe included; shapeless recipes are not read.</returns>
  public static string? MixedCapture(
    IWorldAccessor world,
    string? diagram,
    ItemSlot[] grid
  ) {
    foreach (GridRecipe recipe in Members(world, diagram))
      if (LaidCells(recipe, grid) is { } cells)
        foreach (
          IGrouping<string, ItemStack> capture in cells
            .Where(c => !string.IsNullOrEmpty(c.Wants.Name))
            .GroupBy(c => c.Wants.Name!, c => c.Laid)
        )
          if (
            capture
              .Select(s => s.Collectible.Code.ToString())
              .Distinct()
              .Count() > 1
          )
            return capture.Key;
    return null;
  }

  /// <summary>The stacks an ingredient takes, for a window that cycles a wildcard through them.</summary>
  /// <param name="ingredient">The recipe's ingredient.</param>
  /// <param name="world">The world whose items and blocks are searched.</param>
  /// <returns>The ingredient's one stack when it is exact, else one stack per loaded collectible it takes; each
  /// sized to the ingredient's count.</returns>
  public static IReadOnlyList<ItemStack> Variants(
    CraftingRecipeIngredient ingredient,
    IWorldAccessor world
  ) {
    if (ingredient.MatchingType == EnumRecipeMatchType.Exact)
      return ingredient.ResolvedItemStack == null
        ? []
        : [Sized(ingredient.ResolvedItemStack, ingredient.Quantity)];
    IEnumerable<CollectibleObject> pool =
      ingredient.Type == EnumItemClass.Item
        ? world.Items.Where(i => i?.Code != null)
        : world.Blocks.Where(b => b?.Code != null && b.Id != 0);
    return
    [
      .. pool.Select(c => new ItemStack(c, ingredient.Quantity))
        .Where(s => ingredient.SatisfiesAsIngredient(s, false)),
    ];
  }

  /// <summary>What a recipe makes, for a window that lists it.</summary>
  /// <param name="recipe">The recipe.</param>
  /// <param name="world">The world whose items and blocks are searched.</param>
  /// <returns>The output's stack sized to its yield, or one per loaded collectible when the output takes a
  /// captured ingredient; empty for a recipe with no output.</returns>
  public static IReadOnlyList<ItemStack> Products(
    GridRecipe recipe,
    IWorldAccessor world
  ) => recipe.Output == null ? [] : Variants(recipe.Output, world);

  /// <summary>The steps of a recipe's bench sequence.</summary>
  /// <param name="recipe">The chosen or matched recipe.</param>
  /// <param name="world">The world whose items the tool patterns are searched in.</param>
  /// <returns>One line per step in order; empty for a recipe with no sequence.</returns>
  public static IReadOnlyList<WorkbenchStepLine> Steps(
    GridRecipe recipe,
    IWorldAccessor world
  ) =>
    CraftSequenceRegistry.Shared.Sequence(
      BlockEntityWorkbench.Machine,
      recipe.Name?.ToString()
    )
      is { } sequence
      ?
      [
        .. sequence.Steps.Select(step => new WorkbenchStepLine(
          [.. Tools(world, step.Tool)],
          [.. Tools(world, step.Offhand)],
          step.Help,
          step.Hits
        )),
      ]
      : [];

  /// <summary>The loaded items a step's tool pattern takes, searched once a pattern and world.</summary>
  /// <param name="world">The world whose items are searched.</param>
  /// <param name="pattern">A code with <c>*</c> wildcards; null for none.</param>
  /// <returns>One single-item stack per match, in load order; empty for null.</returns>
  public static IEnumerable<ItemStack> Tools(
    IWorldAccessor world,
    string? pattern
  ) =>
    pattern == null
      ? []
      : ObjectCacheUtil
        .GetOrCreate(
          world.Api,
          "iiex:benchTools:" + pattern,
          () => world.SearchItems(new AssetLocation(pattern))
        )
        .Select(item => new ItemStack(item));

  private static CraftingRecipeIngredient?[] Wanted(
    GridRecipe recipe,
    int origin
  ) {
    var wanted = new CraftingRecipeIngredient?[BlockEntityWorkbench.GridSlots];
    CraftingRecipeIngredient?[] cells = recipe.ResolvedIngredients!;
    if (recipe.Shapeless) {
      int next = 0;
      foreach (CraftingRecipeIngredient? cell in cells)
        if (cell != null && next < wanted.Length)
          wanted[next++] = cell;
      return wanted;
    }
    for (int i = 0; i < cells.Length; i++) {
      int slot =
        origin
        + (i / recipe.Width * BlockEntityWorkbench.GridWidth)
        + (i % recipe.Width);
      if (slot < wanted.Length)
        wanted[slot] = cells[i];
    }
    return wanted;
  }

  private static List<(
    CraftingRecipeIngredient Wants,
    ItemStack Laid
  )>? LaidCells(GridRecipe recipe, ItemSlot[] grid) {
    if (recipe.Shapeless)
      return null;
    for (
      int row = 0;
      row <= BlockEntityWorkbench.GridHeight - recipe.Height;
      row++
    )
      for (
        int col = 0;
        col <= BlockEntityWorkbench.GridWidth - recipe.Width;
        col++
      ) {
        CraftingRecipeIngredient?[] wanted = Wanted(
          recipe,
          (row * BlockEntityWorkbench.GridWidth) + col
        );
        var cells = new List<(CraftingRecipeIngredient, ItemStack)>();
        bool fits = true;
        for (int slot = 0; fits && slot < wanted.Length; slot++) {
          ItemStack? laid = grid[slot].Itemstack;
          if (wanted[slot] is not { } wants)
            fits = laid == null;
          else if (laid == null || laid.StackSize < wants.Quantity)
            fits = false;
          else if (wants.SatisfiesAsIngredient(laid, false))
            cells.Add((wants, laid));
          else if (SameFamily(wants, laid))
            cells.Add((wants, laid));
          else
            fits = false;
        }
        if (fits)
          return cells;
      }
    return null;
  }

  private static bool SameFamily(CraftingRecipeIngredient wants, ItemStack laid) {
    if (string.IsNullOrEmpty(wants.Name) || wants.Type != laid.Class)
      return false;
    AssetLocation code = laid.Collectible.Code;
    string[] have = code.Path.Split('-');
    string[] want = wants.Code.Path.Split('-');
    return code.Domain == wants.Code.Domain
      && have.Length == want.Length
      && have[0] == want[0];
  }

  private static string? KeyOf(CraftingRecipeIngredient ingredient) =>
    string.IsNullOrEmpty(ingredient.Id) ? ingredient.Name : ingredient.Id;

  private static ItemStack? Shown(
    CraftingRecipeIngredient wants,
    CraftingRecipeIngredient?[] wanted,
    ItemSlot[] grid
  ) {
    if (wants.MatchingType == EnumRecipeMatchType.Exact)
      return wants.ResolvedItemStack == null
        ? null
        : Sized(wants.ResolvedItemStack, wants.Quantity);
    string? key = KeyOf(wants);
    if (key != null)
      for (int slot = 0; slot < wanted.Length; slot++)
        if (
          wanted[slot] is { } other
          && KeyOf(other) == key
          && grid[slot].Itemstack is { } laid
          && wants.SatisfiesAsIngredient(laid, false)
        )
          return Sized(laid, wants.Quantity);
    return null;
  }

  private static ItemStack Sized(ItemStack stack, int count) {
    ItemStack sized = stack.Clone();
    sized.StackSize = count;
    return sized;
  }
}
