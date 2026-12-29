using System;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Crucible steel is worked on the anvils vanilla steel needs, through the game-loaded items: its ingot and
/// plate answer the anvil tier of <c>game:ingot-steel</c>, and the ingot places a work item on an iron anvil
/// and not on a copper one.
/// </summary>
[Collection(IiexWorldCollection.Name)]
public class CrucibleSteelAnvilTierTests(IiexWorld shared)
  : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private Item Loaded(string code) {
    Item item = _world.World.GetItem(new AssetLocation(code));
    Assert.NotNull(item);
    ReflectionHelpers.SetField(item, "api", _world.Api);
    item.OnLoaded(_world.Api);
    return item;
  }

  private SurvivalCoreSystem VanillaMetals() {
    var core = new SurvivalCoreSystem {
      metalsByCode = new() {
        ["copper"] = Metal("copper", 1),
        ["iron"] = Metal("iron", 3),
        ["steel"] = Metal("steel", 4),
      },
    };
    _world.Mods.Register(core);
    return core;
  }

  private static MetalPropertyVariant Metal(string code, int tier) =>
    new() { Code = new AssetLocation(code), Tier = tier };

  private int Tier(string code) {
    var item = Loaded(code);
    return ((IAnvilWorkable)item).GetRequiredAnvilTier(new ItemStack(item));
  }

  private int AnvilTier(string metal) {
    var block = _world.World.GetBlock(new AssetLocation($"game:anvil-{metal}"));
    Assert.NotNull(block);
    ReflectionHelpers.SetField(block, "api", _world.Api);
    block.OnLoaded(_world.Api);
    return ((BlockAnvil)block).MetalTier;
  }

  // Fails when cruciblesteel.json drops requiresAnvilTier or the emitter stops writing the attribute on the ingot.
  [Fact]
  public void The_crucible_steel_ingot_needs_the_anvil_tier_of_vanilla_steel() {
    VanillaMetals();

    Assert.Equal(Tier("game:ingot-steel"), Tier("iiex:ingot-cruciblesteel"));
  }

  // Fails when the plate form is left without the attribute.
  [Fact]
  public void The_crucible_steel_plate_needs_the_anvil_tier_of_vanilla_steel() {
    VanillaMetals();

    Assert.Equal(
      Tier("game:metalplate-steel"),
      Tier("iiex:metalplate-cruciblesteel")
    );
  }

  // Fails when the workitem patch drops its requiresAnvilTier, which a half-worked piece is placed back under.
  [Fact]
  public void The_crucible_steel_work_item_needs_the_anvil_tier_of_vanilla_steel() {
    VanillaMetals();

    Assert.Equal(Tier("game:ingot-steel"), Tier("game:workitem-cruciblesteel"));
  }

  // Fails when the workitem patch is dropped (the ingot then places nothing) or when the ingot's tier falls below
  // the iron anvil's.
  [Fact]
  public void A_hot_crucible_steel_ingot_is_placed_on_an_iron_anvil() {
    VanillaMetals();
    var ingot = Loaded("iiex:ingot-cruciblesteel");
    var stack = new ItemStack(ingot);
    ingot.SetTemperature(_world.World, stack, 1200f);

    ItemStack? placed = ((IAnvilWorkable)ingot).TryPlaceOn(
      stack,
      new BlockEntityAnvil()
    );

    Assert.Equal("workitem-cruciblesteel", placed?.Collectible.Code.Path);
    Assert.True(Tier("iiex:ingot-cruciblesteel") <= AnvilTier("iron"));
  }

  // Fails when the ingot's tier falls to a copper anvil's or below.
  [Fact]
  public void A_crucible_steel_ingot_is_refused_on_a_copper_anvil() {
    VanillaMetals();

    Assert.True(Tier("iiex:ingot-cruciblesteel") > AnvilTier("copper"));
  }
}
