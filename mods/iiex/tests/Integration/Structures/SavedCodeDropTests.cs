using System.Linq;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Codes an iiex block saved as strings, read back after the item or block they name is gone: each is
/// dropped on load and logged with the block and key.</summary>
public class SavedCodeDropTests {
  private const string Gone = "game:ore-gone";

  #region Shaft furnace charge bands

  // Fails when the shaft columns are read without the code filter (mutant: ReadShaftColumns passes no keep to
  // ChargeColumn.FromTree).
  [Fact]
  public void A_charge_band_whose_material_is_gone_is_dropped_on_load() {
    var rig = new CupolaRig(charge: -1);
    rig.Stock("game:coke");
    ChargeColumn column = rig.Furnace.ShaftColumns.Values.Single();
    float temperature = rig.Furnace.ChargeTemperature;
    column.Push("game:coke", 8, temperature, default, 1);
    column.Push(Gone, 8, temperature, default, 2);
    column.Push(Gone, 4, temperature, default, 3);
    var tree = new TreeAttribute();
    rig.Furnace.ToTreeAttributes(tree);
    rig.World.Log.Expect(EnumLogType.Warning, "charge band");

    rig.Furnace.FromTreeAttributes(tree, rig.World.World);

    ChargeSegment kept = Assert.Single(
      rig.Furnace.ShaftColumns.Values.Single().Segments
    );
    Assert.Equal("game:coke", kept.Material);
    Assert.Single(rig.World.Log.Warnings, w => w.Contains(Gone));
  }

  #endregion

  #region Bedding floor layers

  // Fails when the bed is read without the code filter (mutant: the bed's DeclareState reader passes a filter
  // that keeps every code).
  [Fact]
  public void A_bed_layer_whose_code_is_gone_is_dropped_on_load_and_logged() {
    var rig = new BeddingFloorRig();
    rig.Be.TryLay(new DummySlot(new ItemStack(rig.Ore, 20)), wholeStack: true);
    rig.Be.TryLay(new DummySlot(new ItemStack(rig.Lime, 20)), wholeStack: true);
    var tree = new TreeAttribute();
    rig.Be.ToTreeAttributes(tree);
    tree.GetTreeAttribute("bed")
      .GetTreeAttribute("layers")
      .GetTreeAttribute("0")
      .SetString("code", Gone);
    rig.World.Log.Expect(EnumLogType.Warning, "bed layer");

    rig.Be.FromTreeAttributes(tree, rig.World.World);

    BedLayer kept = Assert.Single(rig.Be.Bed.Layers);
    Assert.Equal(BedRole.Flux, kept.Role);
    Assert.Equal(0, rig.Be.Bed.Ore);
  }

  #endregion

  #region Firebox fuel

  private static BEBehaviorFuelBed Firebox() =>
    new(new BlockEntityFirebox { Pos = new BlockPos(0, 16, 0) });

  private static TreeAttribute FuelTree(string fuel) {
    var tree = new TreeAttribute();
    tree.SetInt("fireboxUnits", 6);
    tree.SetString("fireboxFuel", fuel);
    return tree;
  }

  // Fails when a fuel code naming no item is kept with units no rake can take out (mutant: the saved fuel read
  // back unchecked).
  [Fact]
  public void Firebox_fuel_that_is_gone_is_dropped_with_its_units_and_logged() {
    using var world = new TestWorld();
    BEBehaviorFuelBed bed = Firebox();
    world.Log.Expect(EnumLogType.Warning, "fireboxFuel");

    bed.FromTreeAttributes(FuelTree(Gone), world.World);

    Assert.Null(bed.FuelCode);
    Assert.Equal(0, bed.Units);
  }

  // Fails when the units are cleared whatever the fuel (mutant: the FuelCode == null guard before Units = 0
  // removed).
  [Fact]
  public void Firebox_fuel_that_resolves_keeps_its_units() {
    using var world = new TestWorld();
    world.RegisterItem("game:coke");
    BEBehaviorFuelBed bed = Firebox();

    bed.FromTreeAttributes(FuelTree("game:coke"), world.World);

    Assert.Equal("game:coke", bed.FuelCode);
    Assert.Equal(6, bed.Units);
  }

  #endregion
}
