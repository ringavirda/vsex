using ExpandedLib.Industry.Metals;
using ExpandedLib.Registries;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockStructures.Forming.Items;

/// <summary>
/// A square bar or its half. At No. 1 it joins no pile: the grid refuses it as an ingredient of a recipe whose
/// output is a bar pile.
/// </summary>
[ItemRegister]
public class ItemSquareBar : Item {
  private static readonly string[] PileCodes = ["stock-pile4", "stock-rodpile"];

  /// <summary>Whether <paramref name="stack"/> is No. 1 iron, which joins no pile.</summary>
  public static bool IsNo1(ItemStack stack) =>
    stack.Attributes.GetInt(Grades.Attribute, 1) <= 1;

  /// <summary>Whether <paramref name="stack"/> can be laid in a pile: any grade but No. 1.</summary>
  public static bool FeedsPile(ItemStack stack) => !IsNo1(stack);

  public override bool MatchesForCrafting(
    ItemStack inputStack,
    IRecipeBase recipe,
    IRecipeIngredient ingredient
  ) =>
    base.MatchesForCrafting(inputStack, recipe, ingredient)
    && !(
      IsNo1(inputStack)
      && recipe.RecipeOutput.ResolvedItemStack?.Collectible?.Code?.Path
        is { } output
      && System.Array.IndexOf(PileCodes, output) >= 0
    );
}
