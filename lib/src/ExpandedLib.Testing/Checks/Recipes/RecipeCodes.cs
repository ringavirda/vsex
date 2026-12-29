using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Checks;
using Vintagestory.GameContent;

namespace ExpandedLib.Testing;

/// <summary>Checks that every grid recipe's block output names a block the mod registers, scoped to
/// block outputs in the mod's own domain.</summary>
public static class RecipeCodes {
  /// <summary>One output that names no registered block: the recipe file it sits in and the code.</summary>
  public sealed record Unresolvable(string RecipePath, string Code);

  /// <summary>Every concrete block code <paramref name="domain"/>'s grid recipes can output, with
  /// placeholders expanded.</summary>
  [CheckHelper("lists the block codes grid recipes output")]
  public static IEnumerable<string> OutputBlockCodes(
    string domain,
    Assembly asm
  ) =>
    RecipeCodesCheck
      .Outputs(new AssemblyCheckSource((domain, asm)), domain)
      .Select(o => o.Code);

  /// <summary>Every block output in <paramref name="domain"/>'s recipes that no definition in the same
  /// assembly produces.</summary>
  public static IReadOnlyList<Unresolvable> UnresolvableOutputs(
    string domain,
    Assembly asm
  ) =>
    [
      .. RecipeCodesCheck
        .Unresolvable(
          new AssemblyCheckSource((domain, asm))
          {
            PropertyGroupsAsWildcard = true,
          },
          domain
        )
        .Select(o => new Unresolvable(o.File.ToShortString(), o.Code)),
    ];

  /// <summary>Every smithing recipe with no code, and every code two recipes share. The game requires
  /// one code per recipe across every mod and warns at start otherwise.</summary>
  /// <param name="recipes">The registered recipes, their codes with placeholders filled
  /// (<c>TestWorld.SmithingRecipes</c>); vanilla's and other mods' are judged only when passed.</param>
  /// <returns>One line per recipe without a code and per shared code, naming the recipes' files; empty
  /// when every code is set and unique.</returns>
  public static IReadOnlyList<string> SmithingCodes(
    IEnumerable<SmithingRecipe> recipes
  ) {
    SmithingRecipe[] all = [.. recipes];
    return
    [
      .. all.Where(r => r.Code == null)
        .Select(r => $"{r.Name}: no code")
        .Distinct(),
      .. all.Where(r => r.Code != null)
        .GroupBy(r => r.Code.ToString())
        .Where(g => g.Count() > 1)
        .Select(g =>
          $"{g.Key}: {g.Count()} recipes, {string.Join(", ", g.Select(r => r.Name.ToString()).Distinct())}"
        ),
    ];
  }
}
