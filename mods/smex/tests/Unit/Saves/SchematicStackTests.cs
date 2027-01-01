using System;
using System.Collections.Generic;
using ExpandedLib.Testing;
using SteelmakingExpanded.BlockNetworkMolten.BlockEntities;
using SteelmakingExpanded.BlockStructures.Converter.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>A schematic pasted into a world with other ids: the metal and the mold in a barrel, canal tap, mold
/// pedestal and converter stay what they were, and what that world lacks is taken out with its units.</summary>
public class SchematicStackTests {
  private const string Iron = "game:ingot-iron";
  private const string Mold = "game:toolmold-burned-anvil";

  private static TestWorld World(bool iron, bool mold, params string[] first) {
    var world = new TestWorld();
    foreach (string code in first)
      world.RegisterItem(code);
    if (iron)
      world.RegisterItem(Iron);
    world.Register(TestBlocks.Configure(new Block(), "game:other", 60));
    if (mold)
      world.Register(
        TestBlocks.Configure(new Block(), Mold, first.Length == 0 ? 61 : 62)
      );
    return world;
  }

  private static T Entity<T>(TestWorld world)
    where T : BlockEntity, new() {
    var be = new T {
      Pos = new BlockPos(0, 8, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "smex:holder-ns",
        5,
        ("side", "north"),
        ("orientation", "ns")
      ),
    };
    world.Attach(be);
    return be;
  }

  // Saves a filled entity in one world and loads it in the other, mapped as BlockSchematic does.
  private static T Pasted<T>(Action<T, TestWorld> fill, TestWorld into)
    where T : BlockEntity, new() {
    TestWorld from = World(iron: true, mold: true);
    T saved = Entity<T>(from);
    fill(saved, from);
    var blocks = new Dictionary<int, AssetLocation>();
    var items = new Dictionary<int, AssetLocation>();
    saved.OnStoreCollectibleMappings(blocks, items);
    var tree = new TreeAttribute();
    saved.ToTreeAttributes(tree);

    T pasted = Entity<T>(into);
    pasted.FromTreeAttributes(
      TreeAttribute.CreateFromBytes(tree.ToBytes()),
      into.World
    );
    pasted.OnLoadCollectibleMappings(into.World, blocks, items, 0, true);
    return pasted;
  }

  private static TestWorld OtherIds() =>
    World(iron: true, mold: true, "game:ingot-copper");

  private static ItemStack Metal(TestWorld w) =>
    new(w.GetItem(new AssetLocation(Iron))!);

  private static ItemStack MoldStack(TestWorld w) =>
    new(w.World.GetBlock(new AssetLocation(Mold))!);

  private static void FillBarrel(BlockEntityMoltenBarrel be, TestWorld w) {
    be.MetalContent = Metal(w);
    be.CurrentUnitAmount = 30;
  }

  private static void FillConverter(BlockEntityConverterControl be, TestWorld w) {
    ReflectionHelpers.SetField(be, "_content", Metal(w));
    ReflectionHelpers.SetField(be, "_contentUnits", 30);
  }

  private static void FillTapBarrel(BlockEntityMoltenCanalTap be, TestWorld w) {
    be.IsBarrel = true;
    ReflectionHelpers.SetProperty(be, "BarrelMetalContent", Metal(w));
    ReflectionHelpers.SetProperty(be, "BarrelCurrentUnits", 30);
  }

  private static void FillMold(BlockEntity be, TestWorld w) {
    ReflectionHelpers.SetProperty(be, "IsMold", true);
    ReflectionHelpers.SetProperty(be, "MoldStack", MoldStack(w));
    ReflectionHelpers.SetProperty(be, "MoldMetalContent", Metal(w));
    ReflectionHelpers.SetProperty(be, "MoldCurrentUnits", 30);
  }

  private static ItemStack? ContentOf(BlockEntityConverterControl be) =>
    (ItemStack?)ReflectionHelpers.GetField(be, "_content");

  private static int UnitsOf(BlockEntityConverterControl be) =>
    (int)ReflectionHelpers.GetField(be, "_contentUnits")!;

  private static void Is(string code, TestWorld world, ItemStack? stack) {
    Assert.Equal(code, stack?.Collectible.Code.ToString());
    int id =
      stack!.Class == EnumItemClass.Block
        ? world.World.GetBlock(new AssetLocation(code))!.Id
        : world.GetItem(new AssetLocation(code))!.Id;
    Assert.Equal(id, stack.Id);
  }

  // Fails when an entity does not map its stacks: the metal turns into the copper that has its id there.
  [Fact]
  public void The_metal_and_the_mold_stay_what_they_were() {
    TestWorld w = OtherIds();

    Is(Iron, w, Pasted<BlockEntityMoltenBarrel>(FillBarrel, w).MetalContent);
    Is(
      Iron,
      w,
      ContentOf(Pasted<BlockEntityConverterControl>(FillConverter, w))
    );
    var tap = Pasted<BlockEntityMoltenCanalTap>(FillTapBarrel, w);
    Is(Iron, w, tap.BarrelMetalContent);
    Assert.Equal(30, tap.BarrelCurrentUnits);
    tap = Pasted<BlockEntityMoltenCanalTap>(FillMold, w);
    Is(Mold, w, tap.MoldStack);
    Is(Iron, w, tap.MoldMetalContent);
    var pedestal = Pasted<BlockEntityMoltenCanalMoldPedestal>(FillMold, w);
    Is(Mold, w, pedestal.MoldStack);
    Is(Iron, w, pedestal.MoldMetalContent);
    Assert.Equal(30, pedestal.MoldCurrentUnits);
  }

  // Fails when a metal the world lacks leaves its units behind.
  [Fact]
  public void A_metal_the_world_lacks_is_taken_out_with_its_units() {
    TestWorld w = World(iron: false, mold: true, "game:ingot-copper");

    var barrel = Pasted<BlockEntityMoltenBarrel>(FillBarrel, w);
    Assert.Null(barrel.MetalContent);
    Assert.Equal(0, barrel.CurrentUnitAmount);
    var converter = Pasted<BlockEntityConverterControl>(FillConverter, w);
    Assert.Null(ContentOf(converter));
    Assert.Equal(0, UnitsOf(converter));
    var tap = Pasted<BlockEntityMoltenCanalTap>(FillTapBarrel, w);
    Assert.True(tap.IsBarrel);
    Assert.Null(tap.BarrelMetalContent);
    Assert.Equal(0, tap.BarrelCurrentUnits);
    tap = Pasted<BlockEntityMoltenCanalTap>(FillMold, w);
    Assert.True(tap.IsMold);
    Assert.Null(tap.MoldMetalContent);
    Assert.Equal(0, tap.MoldCurrentUnits);
    var pedestal = Pasted<BlockEntityMoltenCanalMoldPedestal>(FillMold, w);
    Assert.True(pedestal.IsMold);
    Assert.Null(pedestal.MoldMetalContent);
    Assert.Equal(0, pedestal.MoldCurrentUnits);
  }

  // Fails when a mold the world lacks leaves the fitting taken, or its metal behind.
  [Fact]
  public void A_mold_the_world_lacks_leaves_the_fitting_empty() {
    TestWorld w = World(iron: true, mold: false, "game:ingot-copper");

    var tap = Pasted<BlockEntityMoltenCanalTap>(FillMold, w);
    Assert.False(tap.IsMold);
    Assert.Null(tap.MoldStack);
    Assert.Null(tap.MoldMetalContent);
    Assert.Equal(0, tap.MoldCurrentUnits);
    var pedestal = Pasted<BlockEntityMoltenCanalMoldPedestal>(FillMold, w);
    Assert.False(pedestal.IsMold);
    Assert.Null(pedestal.MoldStack);
    Assert.Null(pedestal.MoldMetalContent);
    Assert.Equal(0, pedestal.MoldCurrentUnits);
  }
}
