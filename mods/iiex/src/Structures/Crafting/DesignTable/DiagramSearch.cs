using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Machines;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Crafting.DesignTable;

/// <summary>Finds diagrams by their own name and by the names of what is made from them, in the player's language. The
/// names are read once, when it is made; a later change of the recipes or the language is not seen.</summary>
public sealed class DiagramSearch {
  private readonly List<(Item Diagram, string Text)> _entries;

  /// <summary>Reads the names of every loaded diagram and of the products of its recipes, those the running release
  /// withholds left out.</summary>
  /// <param name="world">The world whose items and recipes are read.</param>
  public DiagramSearch(IWorldAccessor world) {
    Item[] diagrams =
    [
      .. DiagramCatalogue
        .Entries(world)
        .SelectMany(t => DiagramCatalogue.InTrade(world, t)),
    ];
    Dictionary<string, HashSet<string>> names = diagrams.ToDictionary(
      d => d.Code.ToString(),
      d => new HashSet<string> { DiagramCatalogue.Name(d) }
    );
    IReadOnlySet<string> withheld = ExReleases.WithheldCodes;
    foreach (GridRecipe recipe in world.GridRecipes) {
      if (
        recipe.Output?.ResolvedItemStack
          is not { Collectible.Code: { } made } stack
        || withheld.Contains(made.ToString())
      )
        continue;
      IEnumerable<string?> plans = RecipeDiagram.Of(recipe) is { } key
        ? [key]
        : recipe.ResolvedIngredients?.Select(i => i?.Code?.ToString()) ?? [];
      foreach (string? plan in plans)
        if (plan != null && names.TryGetValue(plan, out HashSet<string>? found))
          found.Add(stack.GetName());
    }
    _entries =
    [
      .. diagrams.Select(d => (d, string.Join('\n', names[d.Code.ToString()]))),
    ];
  }

  /// <summary>The diagrams that carry a text in their name or in the name of a product.</summary>
  /// <param name="text">The text, matched without regard to case or to blanks at its ends.</param>
  /// <returns>The matches trade after trade in the order of <see cref="DiagramCatalogue.InTrade"/>; every diagram when
  /// <paramref name="text"/> is empty.</returns>
  public IReadOnlyList<Item> Find(string text) =>
    [
      .. _entries
        .Where(e =>
          e.Text.Contains(
            text.Trim(),
            StringComparison.CurrentCultureIgnoreCase
          )
        )
        .Select(e => e.Diagram),
    ];
}
