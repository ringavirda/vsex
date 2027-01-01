using ExpandedLib.Migrations;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The casting diagrams of 1.0.0 as a world holds them: carried or in a chest, in the design table and on
/// a scroll rack.</summary>
public class DiagramMigrationTests {
  // Fails when a retired diagram has no remap, or one to the diagram without its pattern.
  [Theory]
  [InlineData("blower", "soleplate crosssole framehalf guide toprail deck")]
  [InlineData(
    "machinery",
    "throw crankwheel rod crosshead piston barrel cover"
  )]
  public void A_casting_diagram_becomes_the_one_that_holds_its_pattern(
    string diagram,
    string parts
  ) {
    var world = new TestWorld();
    // The migrations are read from the loaded assemblies, and the game loads every mod's before any of its systems.
    world.RegisterClasses(typeof(DiagramMigration).Assembly);
    foreach (string code in new[] { "blower", "machinery" })
      world.RegisterItem("bbm:diagram-" + code);
    var sys = new BlockMigrationModSystem();
    var mod = Substitute.For<Mod>();
    ReflectionHelpers.SetProperty(mod, "Info", new ModInfo { ModID = "exlib" });
    ReflectionHelpers.SetField(sys, "_sapi", world.Api);
    ReflectionHelpers.SetProperty(sys, "Mod", mod);
    string[] retired = parts.Split(' ');
    foreach (string part in retired)
      world.RegisterItem("bbm:diagram-" + part);
    ReflectionHelpers.Invoke(sys, "EnsureInitialized");
    InventoryBase[] holders =
    [
      new DummyInventory(world.Api, 4),
      new BlockEntityDesignTable().Inventory,
      new BlockEntityScrollRack().Inventory,
    ];

    foreach (InventoryBase holder in holders)
      holder.LateInitialize("held-0", world.Api);

    foreach (string part in retired)
      foreach (IInventory holder in holders) {
        Item old = world.World.GetItem(new AssetLocation("bbm:diagram-" + part))!;
        ItemSlot slot = holder[holder.Count - 1];
        slot.Itemstack = new ItemStack(old, 3);

        ReflectionHelpers.Invoke(sys, "RemapInventory", holder);

        Assert.Equal(
          "bbm:diagram-" + diagram,
          slot.Itemstack!.Collectible.Code.ToString()
        );
        Assert.Equal(3, slot.Itemstack.StackSize);
      }
  }
}
