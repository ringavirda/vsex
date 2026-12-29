using System.Collections;
using System.Collections.Generic;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Structures.Crafting.StorageRack;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A stack nested in a held stack's attributes follows its code into a world that numbers it otherwise.</summary>
public class SchematicNestedStackTests {
  // Fails for a site when its load maps only the held stack's own id.
  [Theory]
  [InlineData("tap vessel")]
  [InlineData("tap mold")]
  [InlineData("heating hearth")]
  [InlineData("hollow fire")]
  [InlineData("storage rack")]
  public void A_nested_stack_is_mapped_with_the_stack_that_holds_it(string site) {
    var world = new TestWorld();
    Item holder = world.RegisterItem("t:holder");
    Item metal = world.RegisterItem("t:metal");
    var held = new ItemStack(holder);
    held.Attributes.SetItemstack("metal", new ItemStack(metal));
    var (be, stored) = Holding(site, world, held);

    var blocks = new Dictionary<int, AssetLocation>();
    var items = new Dictionary<int, AssetLocation>();
    be.OnStoreCollectibleMappings(blocks, items);
    metal.ItemId += 500;
    be.OnLoadCollectibleMappings(world.World, blocks, items, 0, true);

    Assert.Equal(metal.ItemId, stored().Attributes.GetItemstack("metal").Id);
  }

  private static (BlockEntity, System.Func<ItemStack>) Holding(
    string site,
    TestWorld world,
    ItemStack held
  ) {
    BlockEntity be = site switch {
      "heating hearth" => new BlockEntityHeatingHearth(),
      "hollow fire" => new BlockEntityHollowFire(),
      "storage rack" => new BlockEntityStorageRack(),
      _ => new BlockEntityMoltenCanalTap(),
    };
    be.Pos = new BlockPos(0, 0, 0);
    be.Block = TestBlocks.Configure(new Block(), "t:host", 90);
    world.Attach(be);

    switch (be) {
      case BlockEntityMoltenCanalTap tap when site == "tap vessel":
        tap.AddVessel(held, "n");
        return (be, () => tap.ParkedVessel!);
      case BlockEntityMoltenCanalTap tap:
        tap.AddMold(held);
        return (be, () => tap.MoldStack!);
      case BlockEntityHeatingHearth hearth:
        ((ItemStack?[])ReflectionHelpers.GetField(hearth, "_rows")!)[0] = held;
        return (be, () => hearth.StockIn(default)!);
      case BlockEntityHollowFire fire:
        var layers = (List<ItemStack>[])
          ReflectionHelpers.GetField(fire, "_layers")!;
        layers[0].Add(held);
        ((List<int>[])ReflectionHelpers.GetField(fire, "_slots")!)[0].Add(0);
        return (be, () => layers[0][0]);
      default:
        var loads = (IList)ReflectionHelpers.GetField(be, "_loads")!;
        loads.Add(new BlockEntityStorageRack.Load(default, held));
        return (be, () => ((BlockEntityStorageRack.Load)loads[0]!).Stack);
    }
  }
}
