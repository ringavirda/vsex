using System;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// A face taken off the cast anvil is worked on an anvil as a metal plate is, through the game-loaded items: it
/// needs its metal's anvil tier and lays down the voxels its own smithing took.
/// </summary>
[Collection(IiexWorldCollection.Name)]
public class AnvilFaceReforgeTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private Item Loaded(string code) {
    Item item = _world.World.GetItem(new AssetLocation(code));
    Assert.NotNull(item);
    ReflectionHelpers.SetField(item, "api", _world.Api);
    item.OnLoaded(_world.Api);
    return item;
  }

  private SmithingRecipe Recipe(string ingot, string output) =>
    new() {
      Ingredient = new CraftingRecipeIngredient {
        Type = EnumItemClass.Item,
        Code = new AssetLocation($"game:ingot-{ingot}"),
        ResolvedItemStack = new ItemStack(
          _world.World.GetItem(new AssetLocation($"game:ingot-{ingot}"))
        ),
      },
      Output = new JsonItemStack {
        Code = null!,
        ResolvedItemstack = new ItemStack(
          _world.World.GetItem(new AssetLocation($"iiex:{output}"))
        ),
      },
    };

  private void VanillaMetals() {
    _world.Mods.Register(
      new RecipeRegistrySystem {
        SmithingRecipes =
        [
          Recipe("steel", "anvilkey"),
          Recipe("steel", "anvilface-steel"),
          Recipe("copper", "anvilface-iron"),
        ],
      }
    );
    _world.Mods.Register(
      new SurvivalCoreSystem {
        metalsByCode = new() {
          ["iron"] = Metal("iron", 3),
          ["steel"] = Metal("steel", 4),
        },
      }
    );
  }

  private static MetalPropertyVariant Metal(string code, int tier) =>
    new() { Code = new AssetLocation(code), Tier = tier };

  // Fails when the face is left a plain item, its tier stops following its own vanilla metal, or its recipe lookup
  // leaves the metal's ingot or keeps the face's own recipe.
  [Fact]
  public void A_face_can_be_reforged_on_an_anvil() {
    VanillaMetals();
    Item face = Loaded("iiex:anvilface-steel");
    var stack = new ItemStack(face);
    face.SetTemperature(_world.World, stack, 1200f);
    var anvil = new BlockEntityAnvil();

    var workable = Assert.IsAssignableFrom<IAnvilWorkable>(face);
    ItemStack? placed = workable.TryPlaceOn(stack, anvil);

    Assert.Equal(3, workable.GetRequiredAnvilTier(stack));
    Assert.Equal(
      ["anvilkey"],
      workable
        .GetMatchingRecipes(stack)
        .Select(r => r.Output.ResolvedItemstack.Collectible.Code.Path)
    );
    Assert.Equal("workitem-steel", placed?.Collectible.Code.Path);
    Assert.Equal(
      126,
      anvil.Voxels.Cast<byte>().Count(v => v == (byte)EnumVoxelMaterial.Metal)
    );
  }

  // Fails when the face is workable below half its metal's melting point.
  [Fact]
  public void A_cold_face_is_not_placed() {
    VanillaMetals();
    Item face = Loaded("iiex:anvilface-iron");
    var stack = new ItemStack(face);
    face.SetTemperature(_world.World, stack, 600f);

    Assert.Null(
      ((IAnvilWorkable)face).TryPlaceOn(stack, new BlockEntityAnvil())
    );
  }
}
