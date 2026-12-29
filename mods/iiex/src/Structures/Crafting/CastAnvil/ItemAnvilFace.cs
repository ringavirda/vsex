using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Crafting.CastAnvil;

/// <summary>The cast anvil's face plate, anvil-workable as a vanilla metal plate is: hot on an anvil it lays down
/// the voxels its own smithing took and answers any smithing recipe of its metal's ingot.</summary>
[ItemRegister]
public class ItemAnvilFace : Item, IAnvilWorkable {
  /// <summary>Voxels the face lays down on an anvil, the count of <see cref="AnvilFace.FacePattern"/>.</summary>
  public static readonly int Voxels = AnvilFace.FacePattern.Sum(layer =>
    layer.Sum(row => row.Count(c => c == '#'))
  );

  private string Metal => Variant["metal"];

  public int GetRequiredAnvilTier(ItemStack stack) {
    if (
      api
        .ModLoader.GetModSystem<SurvivalCoreSystem>()
        .metalsByCode.TryGetValue(
          AnvilFace.TierMetal[Metal],
          out MetalPropertyVariant? metal
        )
    )
      return metal.Tier - 1;
    return 0;
  }

  public List<SmithingRecipe> GetMatchingRecipes(ItemStack stack) {
    var ingot = new ItemStack(
      api.World.GetItem(
        new AssetLocation($"game:ingot-{AnvilFace.TierMetal[Metal]}")
      )
    );
    return
    [
      .. api.GetSmithingRecipes()
        .Where(r => r.Ingredient.SatisfiesAsIngredient(ingot))
        .Where(r => r.Output.ResolvedItemstack.Collectible.Code != Code)
        .OrderBy(r => r.Output.ResolvedItemstack.Collectible.Code),
    ];
  }

  public bool CanWork(ItemStack stack) =>
    stack.Collectible.GetTemperature(api.World, stack)
    >= stack.Collectible.GetMeltingPoint(api.World, null, new DummySlot(stack))
      / 2;

  public ItemStack? TryPlaceOn(ItemStack stack, BlockEntityAnvil beAnvil) {
    if (!CanWork(stack) || beAnvil.WorkItemStack != null)
      return null;

    Item? workItem = api.World.GetItem(
      new AssetLocation($"game:workitem-{AnvilFace.TierMetal[Metal]}")
    );
    if (workItem == null)
      return null;

    var placed = new ItemStack(workItem);
    placed.Collectible.SetTemperature(
      api.World,
      placed,
      stack.Collectible.GetTemperature(api.World, stack)
    );
    CreateVoxels(ref beAnvil.Voxels);
    return placed;
  }

  public ItemStack GetBaseMaterial(ItemStack stack) => stack;

  public EnumHelveWorkableMode GetHelveWorkableMode(
    ItemStack stack,
    BlockEntityAnvil beAnvil
  ) => EnumHelveWorkableMode.NotWorkable;

  public int VoxelCountForHandbook(ItemStack stack) => Voxels;

  /// <summary>Fills <paramref name="voxels"/> with the face's layers, laid out as its smithing pattern is: layer 0 on
  /// the anvil surface, x 0..15, z 5..10, the tongue above it on z 7..8.</summary>
  public static void CreateVoxels(ref byte[,,] voxels) {
    voxels = new byte[16, 6, 16];
    for (int y = 0; y < AnvilFace.FacePattern.Length; y++)
      for (int z = 0; z < AnvilFace.FacePattern[y].Length; z++)
        for (int x = 0; x < AnvilFace.FacePattern[y][z].Length; x++)
          if (AnvilFace.FacePattern[y][z][x] == '#')
            voxels[x, y, 5 + z] = (byte)EnumVoxelMaterial.Metal;
  }
}
