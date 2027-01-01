using ExpandedLib.Migrations;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The retired diagrams of 0.7.0 as a world holds them: carried or in a chest, in the design table, on a
/// scroll rack and in the bench's diagram slot.</summary>
public class RetiredDiagramsTests {
  // Fails when a retired diagram has no remap, or one to a diagram without its pattern.
  [Theory]
  [InlineData("item-longflaskcope", "molten-smallflask")]
  [InlineData("item-longflaskdrag", "molten-smallflask")]
  [InlineData("item-bushblankbrass", "bearing-plain")]
  [InlineData("item-castwallboxmain", "item-structural")]
  [InlineData("item-castshaft", "item-gearblank")]
  public void A_retired_diagram_becomes_the_one_that_holds_its_pattern(
    string retired,
    string diagram
  ) {
    var world = new TestWorld();
    world.RegisterItem("iiex:diagram-" + diagram);
    var sys = new BlockMigrationModSystem();
    var mod = Substitute.For<Mod>();
    ReflectionHelpers.SetProperty(mod, "Info", new ModInfo { ModID = "exlib" });
    ReflectionHelpers.SetField(sys, "_sapi", world.Api);
    ReflectionHelpers.SetProperty(sys, "Mod", mod);
    Item old = world.RegisterItem("iiex:diagram-" + retired);
    ReflectionHelpers.Invoke(sys, "EnsureInitialized");
    (InventoryBase Holder, int Slot)[] places =
    [
      (new DummyInventory(world.Api, 4), 3),
      (new BlockEntityDesignTable().Inventory, 0),
      (new BlockEntityScrollRack().Inventory, 0),
      (new BlockEntityWorkbench().Inventory, BlockEntityWorkbench.DiagramSlot),
    ];

    foreach ((InventoryBase holder, int at) in places) {
      holder.LateInitialize("held-0", world.Api);
      holder[at].Itemstack = new ItemStack(old, 3);

      ReflectionHelpers.Invoke(sys, "RemapInventory", holder);

      Assert.Equal(
        "iiex:diagram-" + diagram,
        holder[at].Itemstack!.Collectible.Code.ToString()
      );
      Assert.Equal(3, holder[at].Itemstack!.StackSize);
    }
  }
}
