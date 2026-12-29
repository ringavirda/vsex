using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Registries;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Machines.BellyHelve;

/// <summary>The work item a laid puddled ball or bloom pile stands as on a vanilla anvil or the belly helve's pad
/// (<c>iiex:shingleworkitem-iron</c>). The base <c>CanWork</c> is kept: a cooled piece goes back in the fire. It
/// matches the one recipe of what was laid and breaks back to it: the bloom pile <see cref="Shingling.PileKey"/> names,
/// a ball without it.</summary>
[ItemRegister]
public class ItemShingleWorkItem : ItemWorkItem, IAnvilWorkable {
  // IAnvilWorkable is re-implemented; the anvil picks this up in place of the base methods.
  public new EnumHelveWorkableMode GetHelveWorkableMode(
    ItemStack stack,
    BlockEntityAnvil beAnvil
  ) => Shingling.HelveMode(beAnvil?.Voxels);

  public new ItemStack? TryPlaceOn(ItemStack stack, BlockEntityAnvil beAnvil) {
    if (
      beAnvil.WorkItemStack != null
      || !stack.Attributes.HasAttribute("voxels")
    )
      return null;
    beAnvil.Voxels = BlockEntityAnvil.deserializeVoxels(
      stack.Attributes.GetBytes("voxels")
    );
    beAnvil.SelectedRecipeId = stack.Attributes.GetInt("selectedRecipeId");
    return stack.Clone();
  }

  public new List<SmithingRecipe> GetMatchingRecipes(ItemStack stack) {
    ItemStack laid = GetBaseMaterial(stack);
    return api.GetSmithingRecipes()
        ?.Where(r => r.Ingredient?.SatisfiesAsIngredient(laid, true) == true)
        .ToList()
      ?? [];
  }

  public new ItemStack GetBaseMaterial(ItemStack stack) {
    string code = stack.Attributes.GetString(
      Shingling.PileKey,
      $"{Code.Domain}:{WroughtBallItemDefinitions.Code}"
    );
    return new ItemStack(api.World.GetItem(new AssetLocation(code)));
  }
}
