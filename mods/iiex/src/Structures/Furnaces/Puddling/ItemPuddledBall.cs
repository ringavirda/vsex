using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Registries;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

/// <summary>A puddled ball. Laid on a vanilla anvil it becomes a loose lump under a slag crust, which a helve
/// shingles into a bloom; the belly helve's pad lays it its own way.</summary>
[ItemRegister]
public class ItemPuddledBall : Item, IAnvilWorkable {
  public int GetRequiredAnvilTier(ItemStack stack) => Shingling.AnvilTier;

  public List<SmithingRecipe> GetMatchingRecipes(ItemStack stack) =>
    api.GetSmithingRecipes()
      ?.Where(r => r.Ingredient?.SatisfiesAsIngredient(stack, true) == true)
      .ToList()
    ?? [];

  /// <summary>Wrought iron shingles hot and only hot: the same halfway-to-melting rule vanilla's
  /// ingots use applies.</summary>
  public bool CanWork(ItemStack stack) =>
    Shingling.IsWorkable(api.World, stack);

  public ItemStack? TryPlaceOn(ItemStack stack, BlockEntityAnvil beAnvil) {
    if (beAnvil.WorkItemStack != null)
      return null;
    if (!CanWork(stack)) {
      Shingling.RefuseCold(beAnvil, stack);
      return null;
    }
    beAnvil.Voxels = new byte[16, 6, 16];
    Shingling.LayBall(beAnvil.Voxels, api.World.Rand);
    var work = new ItemStack(
      api.World.GetItem(new AssetLocation(Shingling.WorkItemCode))
    );
    work.Collectible.SetTemperature(
      api.World,
      work,
      stack.Collectible.GetTemperature(api.World, stack)
    );
    return work;
  }

  public ItemStack GetBaseMaterial(ItemStack stack) => stack;

  public EnumHelveWorkableMode GetHelveWorkableMode(
    ItemStack stack,
    BlockEntityAnvil beAnvil
  ) => Shingling.HelveMode(beAnvil?.Voxels);

  public int VoxelCountForHandbook(ItemStack stack) => Shingling.BallVoxels;
}
