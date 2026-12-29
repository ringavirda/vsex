using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Registries;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Machines.Stock;

/// <summary>A pile of blooms joined in the crafting grid, at the mean heat of its blooms. Laid hot on a vanilla anvil it lies as its bare blooms,
/// and a helve beats it into the one form the pile is laid for, at the pile's own grade.</summary>
[ItemRegister]
public class ItemBloomPile : ItemStockPiece, IAnvilWorkable {
  public int GetRequiredAnvilTier(ItemStack stack) => Shingling.AnvilTier;

  public List<SmithingRecipe> GetMatchingRecipes(ItemStack stack) =>
    api.GetSmithingRecipes()
      ?.Where(r => r.Ingredient?.SatisfiesAsIngredient(stack, true) == true)
      .ToList()
    ?? [];

  public bool CanWork(ItemStack stack) =>
    Shingling.IsWorkable(api.World, stack);

  /// <summary>Lays the pile on an empty anvil.</summary>
  /// <returns>The work item, at the pile's heat and naming the pile (<see cref="Shingling.PileKey"/>); null, the anvil
  /// left as it is, when it holds work or the pile is under half its melting point.</returns>
  public ItemStack? TryPlaceOn(ItemStack stack, BlockEntityAnvil beAnvil) {
    if (beAnvil.WorkItemStack != null)
      return null;
    if (!CanWork(stack)) {
      Shingling.RefuseCold(beAnvil, stack);
      return null;
    }
    beAnvil.Voxels = new byte[16, 6, 16];
    Shingling.LayPile(beAnvil.Voxels, Code.ToString());
    var work = new ItemStack(
      api.World.GetItem(new AssetLocation(Shingling.WorkItemCode))
    );
    work.Attributes.SetString(Shingling.PileKey, Code.ToString());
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

  public int VoxelCountForHandbook(ItemStack stack) =>
    Shingling.BloomsIn(Code.ToString()) * Shingling.BallVoxels;
}
