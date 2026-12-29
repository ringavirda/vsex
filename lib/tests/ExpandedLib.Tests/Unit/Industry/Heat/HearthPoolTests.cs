using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Heat;
using Vintagestory.API.Datastructures;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The hearth pool: one liquid column, iron under slag, set layers where they froze.</summary>
public class HearthPoolTests {
  private const int Band = 640;
  private const int Floor = 2;

  private static HearthPool NewPool() => new(Band, Floor);

  private static TreeAttribute Serialized(TreeAttribute tree) {
    var read = new TreeAttribute();
    read.FromBytes(tree.ToBytes());
    return read;
  }

  // Fails when SetTemperature writes a set layer or the wrong liquid layer.
  [Fact]
  public void Setting_a_temperature_changes_the_liquid_layer_only() {
    HearthPool pool = NewPool();
    pool.AddLiquid(PoolMaterial.Iron, 1000, 1500f);
    pool.SetLayer(PoolMaterial.Iron);
    pool.AddLiquid(PoolMaterial.Iron, 500, 1500f);

    pool.SetTemperature(PoolMaterial.Iron, 1200f);

    Assert.Equal(1500f, pool.Segments[0].Temperature);
    Assert.Equal(1200f, pool.Segments[1].Temperature);
  }

  // Fails when LiquidSlagAbove returns all the slag, or counts from the wrong band.
  [Fact]
  public void Slag_above_a_notch_is_what_stands_over_it() {
    HearthPool pool = NewPool();
    pool.AddLiquid(PoolMaterial.Iron, 4800, 1500f);
    pool.AddLiquid(PoolMaterial.Slag, 700, 1500f);

    Assert.Equal(380, pool.LiquidSlagAbove(10, 1));

    HearthPool low = NewPool();
    low.AddLiquid(PoolMaterial.Iron, 4000, 1500f);
    low.AddLiquid(PoolMaterial.Slag, 700, 1500f);

    Assert.Equal(0, low.LiquidSlagAbove(10, 1));
  }

  [Fact]
  public void Iron_added_after_slag_ends_below_it() {
    HearthPool pool = NewPool();
    pool.AddLiquid(PoolMaterial.Slag, 1000, 1500f);
    pool.AddLiquid(PoolMaterial.Iron, 2000, 1500f);

    Assert.Equal(PoolMaterial.Iron, pool.Segments[0].Material);
    Assert.Equal(PoolMaterial.Slag, pool.Segments[1].Material);
    Assert.Equal(2000, pool.Segments[0].Units);
  }

  [Fact]
  public void Liquid_of_one_material_joins_and_mixes_heat_by_units() {
    HearthPool pool = NewPool();
    pool.AddLiquid(PoolMaterial.Iron, 1000, 1500f);
    pool.AddLiquid(PoolMaterial.Iron, 3000, 1400f);

    Assert.Single(pool.Segments);
    Assert.Equal(4000, pool.Segments[0].Units);
    Assert.Equal(1425f, pool.Segments[0].Temperature, 0.01f);
  }

  [Fact]
  public void One_cell_of_iron_reaches_the_slag_notch_at_5120_units() {
    HearthPool pool = NewPool();
    pool.AddLiquid(PoolMaterial.Iron, 5120, 1500f);

    Assert.Equal(10d, pool.IronTopBand(1), 6);
    Assert.Equal(10d, pool.TopBand(1), 6);
  }

  [Fact]
  public void Three_cells_of_iron_reach_the_slag_notch_at_15360_units() {
    HearthPool pool = NewPool();
    pool.AddLiquid(PoolMaterial.Iron, 15360, 1500f);

    Assert.Equal(10d, pool.IronTopBand(3), 6);
    Assert.Equal(26d, pool.IronTopBand(1));
  }

  [Fact]
  public void Slag_drain_stops_at_the_notch_and_leaves_slag_under_it() {
    HearthPool pool = NewPool();
    pool.AddLiquid(PoolMaterial.Iron, 4480, 1500f);
    pool.AddLiquid(PoolMaterial.Slag, 1280, 1480f);

    PoolSegment taken = pool.DrainSlagAbove(10, 1, 5000);

    Assert.Equal(640, taken.Units);
    Assert.Equal(PoolMaterial.Slag, taken.Material);
    Assert.Equal(1480f, taken.Temperature);
    Assert.Equal(640, pool.LiquidSlagUnits);
    Assert.Equal(4480, pool.LiquidIronUnits);
    Assert.Equal(0, pool.DrainSlagAbove(10, 1, 5000).Units);
  }

  [Fact]
  public void Iron_drain_empties_the_iron_and_leaves_the_slag() {
    HearthPool pool = NewPool();
    pool.AddLiquid(PoolMaterial.Iron, 3000, 1500f);
    pool.AddLiquid(PoolMaterial.Slag, 500, 1480f);

    PoolSegment taken = pool.DrainIronFromBottom(10000);

    Assert.Equal(3000, taken.Units);
    Assert.Equal(PoolMaterial.Iron, taken.Material);
    Assert.Equal(0, pool.LiquidIronUnits);
    Assert.Equal(500, pool.LiquidSlagUnits);
    Assert.Equal(500, pool.DrainSlagAbove(Floor, 1, 5000).Units);
  }

  [Fact]
  public void Set_layers_raise_the_floor_of_later_liquid() {
    HearthPool pool = NewPool();
    pool.AddLiquid(PoolMaterial.Iron, 1280, 1000f);
    pool.SetAll();
    pool.AddLiquid(PoolMaterial.Iron, 640, 1500f);

    Assert.Equal(5d, pool.IronTopBand(1), 6);
    Assert.Equal(640, pool.LiquidIronUnits);
    Assert.True(pool.Segments[0].Set);
  }

  // Fails when ThawLayer leaves the layer set, drops its units, or keeps it apart from the liquid of its material.
  [Fact]
  public void A_thawed_layer_joins_the_liquid_of_its_material_by_units() {
    HearthPool pool = NewPool();
    pool.AddLiquid(PoolMaterial.Iron, 1000, 1000f);
    pool.SetAll();
    pool.AddLiquid(PoolMaterial.Iron, 1000, 1600f);

    pool.ThawLayer(0);

    Assert.Single(pool.Segments);
    Assert.False(pool.Segments[0].Set);
    Assert.Equal(2000, pool.LiquidIronUnits);
    Assert.Equal(1300f, pool.Segments[0].Temperature, 1);
  }

  // Fails when ThawLayer ignores a layer that is not set, or lets a lone set layer stay set.
  [Fact]
  public void A_lone_set_layer_thaws_in_place_and_a_liquid_one_is_left_alone() {
    HearthPool pool = NewPool();
    pool.AddLiquid(PoolMaterial.Iron, 1000, 1000f);
    pool.ThawLayer(0);
    Assert.Equal(1000, pool.LiquidIronUnits);

    pool.SetAll();
    pool.ThawLayer(0);
    Assert.False(pool.Segments[0].Set);
    Assert.Equal(1000, pool.LiquidIronUnits);
    pool.ThawLayer(7);
    Assert.Single(pool.Segments);
  }

  // Fails when a use takes from the floor up, takes the whole of a layer, or touches a liquid layer.
  [Fact]
  public void A_break_out_use_takes_320_units_from_the_top_set_layer_down() {
    HearthPool pool = NewPool();
    pool.AddLiquid(PoolMaterial.Iron, 1000, 1000f);
    pool.AddLiquid(PoolMaterial.Slag, 100, 1000f);
    pool.SetAll();
    pool.AddLiquid(PoolMaterial.Iron, 900, 1500f);

    List<PoolSegment> taken = pool.SpliceSetUse();

    Assert.Equal(
      [(PoolMaterial.Iron, 220), (PoolMaterial.Slag, 100)],
      taken.Select(t => (t.Material, t.Units))
    );
    Assert.Equal(780, pool.Segments[0].Units);
    Assert.Equal(PoolMaterial.Iron, pool.Segments[0].Material);
    Assert.Equal(900, pool.LiquidIronUnits);
    Assert.Equal(1680, pool.TotalUnits);
  }

  // Fails when a use leaves an emptied set layer in the pool, or takes more than the set layers hold.
  [Fact]
  public void A_break_out_use_on_a_thin_set_pool_takes_what_is_there() {
    HearthPool pool = NewPool();
    pool.AddLiquid(PoolMaterial.Iron, 200, 1000f);
    pool.SetAll();

    List<PoolSegment> taken = pool.SpliceSetUse();

    Assert.Equal(200, Assert.Single(taken).Units);
    Assert.True(pool.IsEmpty);
    Assert.Empty(pool.SpliceSetUse());
  }

  // Fails when SetCoversBand counts a liquid layer, or counts the top edge of a set layer as covered.
  [Fact]
  public void A_set_layer_covers_the_bands_it_spans_from_its_bottom_up_to_its_top() {
    HearthPool pool = NewPool();
    pool.AddLiquid(PoolMaterial.Iron, 4 * Band, 1000f);
    pool.SetAll();
    pool.AddLiquid(PoolMaterial.Iron, 4 * Band, 1500f);

    Assert.True(pool.SetCoversBand(Floor, 1));
    Assert.True(pool.SetCoversBand(Floor + 3, 1));
    Assert.False(pool.SetCoversBand(Floor + 4, 1));
    Assert.False(pool.SetCoversBand(Floor - 1, 1));
  }

  [Fact]
  public void Band_runs_start_with_the_sand_bottom_then_draw_each_layer() {
    HearthPool pool = NewPool();
    pool.AddLiquid(PoolMaterial.Iron, 1280, 1000f);
    pool.SetAll();
    pool.AddLiquid(PoolMaterial.Iron, 640, 1500f);
    pool.AddLiquid(PoolMaterial.Slag, 320, 1480f);

    List<PoolBandRun> runs = pool.BandRuns(1);

    Assert.Equal(
      [
        PoolLayer.Sand,
        PoolLayer.SetIron,
        PoolLayer.LiquidIron,
        PoolLayer.LiquidSlag,
      ],
      runs.ConvertAll(r => r.Layer)
    );
    Assert.Equal([2d, 2d, 1d, 0.5d], runs.ConvertAll(r => r.Bands));
  }

  [Fact]
  public void Tree_round_trip_keeps_every_layer() {
    HearthPool pool = NewPool();
    pool.AddLiquid(PoolMaterial.Iron, 1280, 1000f);
    pool.SetAll();
    pool.AddLiquid(PoolMaterial.Iron, 700, 1500f);
    pool.AddLiquid(PoolMaterial.Slag, 300, 1480f);

    var tree = new TreeAttribute();
    pool.ToTree(tree);
    HearthPool read = NewPool();
    read.AddLiquid(PoolMaterial.Slag, 9, 9f);
    read.FromTree(Serialized(tree));

    Assert.Equal(pool.Segments, read.Segments);
  }
}
