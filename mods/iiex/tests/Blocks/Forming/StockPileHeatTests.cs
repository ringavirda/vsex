using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The heat a bloom pile has when the crafting grid joins blooms into it.</summary>
[Collection(SharedIiex.Name)]
public class StockPileHeatTests(SharedIiex shared) {
  private IWorldAccessor World => shared.World.World;

  private ItemStack Bloom(float tempC) {
    Item item = World.GetItem(new AssetLocation("iiex:stock-bloom"));
    var stack = new ItemStack(item);
    WorkPiece.Fresh(Stock.Bloom).ToStack(stack);
    item.SetTemperature(World, stack, tempC, false);
    return stack;
  }

  private ItemStack Join(params ItemStack[] blooms) {
    Item item = World.GetItem(new AssetLocation("iiex:stock-bloompile2"));
    GridRecipe recipe = World.GridRecipes.First(r =>
      r.Output.Code.ToString() == "iiex:stock-bloompile2"
    );
    var made = new DummySlot(new ItemStack(item));
    item.OnCreatedByCrafting(
      [.. blooms.Select(b => (ItemSlot)new DummySlot(b))],
      made,
      recipe
    );
    return made.Itemstack;
  }

  // Fails when the pile's heat is not set from its blooms: it comes out cold.
  [Fact]
  public void Pile_joined_of_hot_blooms_keeps_their_mean_heat() {
    ItemStack pile = Join(Bloom(1000f), Bloom(800f));

    Assert.Equal(900f, pile.Collectible.GetTemperature(World, pile), 0);
  }
}
