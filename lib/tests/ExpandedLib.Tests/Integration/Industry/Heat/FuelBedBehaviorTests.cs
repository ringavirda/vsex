using System;
using System.Linq;
using System.Reflection;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The fuel bed behaviours' class and saved keys, and the values a bed takes where its blocktype
/// states none.</summary>
public class FuelBedBehaviorTests : IDisposable {
  private sealed class Host : BlockEntity { }

  private static readonly FieldInfo[] _defaults =
  [
    .. typeof(BEBehaviorFuelBed)
      .GetFields(BindingFlags.NonPublic | BindingFlags.Static)
      .Where(f => f.Name.StartsWith("_default", StringComparison.Ordinal)),
  ];
  private readonly object?[] _library =
  [
    .. _defaults.Select(f => f.GetValue(null)),
  ];

  public void Dispose() {
    for (int i = 0; i < _defaults.Length; i++)
      _defaults[i].SetValue(null, _library[i]);
  }

  private static BEBehaviorFuelBed Bed(TestWorld world, JObject properties) {
    var bed = new BEBehaviorFuelBed(new Host { Pos = new BlockPos(1, 2, 3) });
    bed.Initialize(world.Api, new JsonObject(properties));
    return bed;
  }

  private static ItemStack Burning(int temperature, int size = 1) =>
    new(
      new Item {
        Code = new AssetLocation("game:fuel"),
        CombustibleProps = new CombustibleProperties {
          BurnTemperature = temperature,
          BurnDuration = 1,
        },
      },
      size
    );

  [Fact]
  public void The_class_key_a_blocktype_names_keeps_its_first_mods_domain() {
    Assert.Equal(
      "iiex.BEBehaviorFirebox",
      EntityRegistry.KeyFor("exlib", typeof(BEBehaviorFuelBed))
    );
  }

  [Fact]
  public void The_second_beds_class_key_keeps_its_first_mods_domain() {
    Assert.Equal(
      "iiex.BEBehaviorFireplaceBed",
      EntityRegistry.KeyFor("exlib", typeof(BEBehaviorSecondFuelBed))
    );
  }

  [Fact]
  public void Two_beds_of_one_entity_save_under_their_own_keys() {
    var world = new TestWorld();
    var host = new Host { Pos = new BlockPos(1, 2, 3) };
    var first = new BEBehaviorFuelBed(host);
    var second = new BEBehaviorSecondFuelBed(host);
    var tree = new TreeAttribute();
    int units = 3;
    foreach (BEBehaviorFuelBed bed in new[] { first, second }) {
      bed.Initialize(world.Api, new JsonObject(new JObject()));
      bed.TryAdd(Burning(1000, units), units);
      bed.ToTreeAttributes(tree);
      units++;
    }

    Assert.Equal(3, tree.GetInt("fireboxUnits"));
    Assert.Equal(4, tree.GetInt("fireplaceUnits"));
  }

  [Theory]
  [InlineData(999, false)]
  [InlineData(1000, true)]
  public void An_unstated_bed_takes_the_library_values(int burns, bool fuel) {
    BEBehaviorFuelBed bed = Bed(new TestWorld(), []);

    Assert.Equal(6, bed.LayersPerCell);
    Assert.Equal(2, bed.UnitsPerLayer);
    Assert.Equal(fuel, bed.Accepts(Burning(burns)));
    Assert.Equal(fuel, BEBehaviorFuelBed.IsFuel(Burning(burns)));
  }

  [Fact]
  public void A_stated_lowest_burn_temperature_outranks_the_default() {
    BEBehaviorFuelBed bed = Bed(new TestWorld(), new() { ["minBurnC"] = 500 });

    Assert.Equal(500f, bed.MinBurnC);
    Assert.True(bed.Accepts(Burning(500)));
    Assert.False(bed.Accepts(Burning(499)));
  }

  [Fact]
  public void A_bed_burns_by_its_own_lowest_temperature_whatever_it_holds() {
    BEBehaviorFuelBed bed = Bed(new TestWorld(), new() { ["minBurnC"] = 500 });
    bed.TryAdd(Burning(600), 1);

    Assert.True(bed.Burns(Burning(500)));
    Assert.False(bed.Burns(Burning(499)));
  }

  [Fact]
  public void A_bed_with_no_lowest_temperature_takes_only_what_burns() {
    BEBehaviorFuelBed bed = Bed(new TestWorld(), new() { ["minBurnC"] = 0 });

    Assert.False(bed.Accepts(null));
    Assert.Equal(0, bed.TryAdd(null, 1));
    Assert.False(bed.Accepts(Burning(0)));
    Assert.True(bed.Accepts(Burning(1)));
  }

  [Fact]
  public void A_default_of_zero_still_reads_only_a_burning_stack_as_fuel() {
    BEBehaviorFuelBed.SetDefaults(() => 6, () => 2, () => 0f);

    Assert.False(BEBehaviorFuelBed.IsFuel(null));
    Assert.False(BEBehaviorFuelBed.IsFuel(Burning(0)));
    Assert.True(BEBehaviorFuelBed.IsFuel(Burning(1)));
  }

  [Fact]
  public void The_set_defaults_reach_a_new_bed_and_the_lowest_temperature_a_placed_one() {
    var world = new TestWorld();
    BEBehaviorFuelBed placed = Bed(world, []);
    float minBurnC = 1000f;
    BEBehaviorFuelBed.SetDefaults(() => 4, () => 3, () => minBurnC);

    BEBehaviorFuelBed made = Bed(world, []);
    Assert.Equal(12, made.CellCapacity);
    Assert.Equal(4, made.LayersPerCell);

    minBurnC = 700f;
    Assert.True(placed.Accepts(Burning(700)));
  }
}
