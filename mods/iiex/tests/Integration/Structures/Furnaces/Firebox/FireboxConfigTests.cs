using System.Reflection;
using ExpandedLib.Config;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the firebox bed's capacity and elements and their override through behavior properties.</summary>
public class FireboxConfigTests {
  private static readonly BlockPos Anchor = new(0, 16, 0);

  /// <summary>A bed with no behaviour properties holds its layers times its units per layer and draws
  /// the shape's coke courses.</summary>
  [Fact]
  public void A_bed_with_no_properties_holds_every_layer_and_draws_coke() {
    var bed = new BEBehaviorFuelBed(
      new BlockEntityFirebox { Pos = Anchor.Copy() }
    );

    Assert.Equal(bed.LayersPerCell * bed.UnitsPerLayer, bed.CellCapacity);
    Assert.Equal("Coke", bed.BedElement);
    Assert.Equal("CokeL", bed.LayerPrefix);
  }

  /// <summary>A bed's declared property set overrides every default, including the elements it draws.</summary>
  [Fact]
  public void PropertiesOverrideDefaults() {
    var world = new TestWorld();
    var bed = new BEBehaviorFuelBed(
      new BlockEntityFirebox { Pos = Anchor.Copy() }
    );

    bed.Initialize(
      world.Api,
      new JsonObject(
        new JObject {
          ["layers"] = 4,
          ["unitsPerLayer"] = 4,
          ["bedElement"] = "CoalLayers",
          ["layerPrefix"] = "L",
        }
      )
    );

    Assert.Equal(4, bed.LayersPerCell);
    Assert.Equal(4, bed.UnitsPerLayer);
    Assert.Equal(16, bed.CellCapacity);
    Assert.Equal(
      new[] { "CoalLayers/L1", "CoalLayers/L2" },
      bed.ElementsFor(2)
    );
  }

  /// <summary>Lignite clears the bed's fuel gate but a reverberatory furnace still refuses it.</summary>
  [Fact]
  public void LigniteIsFuelAtTheBedButNotAtAFurnace() {
    var world = new TestWorld();
    var lignite = new ItemStack(world.RegisterItem("game:ore-lignite"), 4);
    var furnace = new BlockEntityPuddlingFurnace();

    Assert.True(BEBehaviorFuelBed.IsFuel(lignite));
    Assert.False(furnace.AcceptsFireboxFuel(lignite));
  }

  // Fails when a setting the game divides by, or that stops a machine at 0, takes 0 (mutant: its range dropped).
  [Theory]
  [InlineData(nameof(IiexConfig.BurdenLaidItemsPerItem))]
  [InlineData(nameof(IiexConfig.ChargeItemsPerBand))]
  [InlineData(nameof(IiexConfig.CanalDefaultUnitCapacity))]
  [InlineData(nameof(IiexConfig.PuddlingBreakLumpUnits))]
  [InlineData(nameof(IiexConfig.PuddlingMeltHours))]
  [InlineData(nameof(IiexConfig.PuddlingBoilHours))]
  [InlineData(nameof(IiexConfig.PuddlingBoilHoursUnworked))]
  [InlineData(nameof(IiexConfig.PuddlingPace))]
  [InlineData(nameof(IiexConfig.SafetyValveNotchPressure))]
  [InlineData(nameof(IiexConfig.CupolaCastIronPerMeltCycle))]
  [InlineData(nameof(IiexConfig.CupolaMetalPerCarbonUnit))]
  public void A_setting_that_breaks_at_zero_refuses_it(string name) =>
    Assert.True(
      typeof(IiexConfig)
        .GetProperty(name)!
        .GetCustomAttribute<ExConfigRangeAttribute>()
        is { Min: > 0 }
    );

  /// <summary>Every ranged config property ships a default inside its own range, so a unit conversion that moved one without the other fails here.</summary>
  // Fails when ReheatRateKPerHour defaults to 2.4 while its range stays at the pre-conversion [0, 10] / 120 (or any default moved outside its range).
  [Fact]
  public void Every_iiex_config_default_sits_inside_its_range() {
    var config = new IiexConfig();
    var outside = new System.Collections.Generic.List<string>();
    int ranged = 0;
    foreach (PropertyInfo property in typeof(IiexConfig).GetProperties()) {
      var range = property.GetCustomAttribute<ExConfigRangeAttribute>();
      if (range is null)
        continue;
      ranged++;
      double value = System.Convert.ToDouble(property.GetValue(config));
      if (value < range.Min || value > range.Max)
        outside.Add(
          $"{property.Name} = {value} outside [{range.Min}, {range.Max}]"
        );
    }

    Assert.True(ranged > 0, "no ranged property was found");
    Assert.Empty(outside);
  }
}
