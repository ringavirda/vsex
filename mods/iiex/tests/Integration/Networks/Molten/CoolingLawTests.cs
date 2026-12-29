using System;
using System.IO;
using System.Reflection;
using ExpandedLib;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cooling law's table for the holders of the molten network: ladles, canals, puddles and the casting bed.</summary>
public class CoolingLawTests {
  private const float SandM2Over9 = 4.5f;

  private static PuddleShapes.Entry Shipped(int mask) {
    string file = Path.Combine(
      AppContext.BaseDirectory,
      "assets",
      "iiex",
      "shapes",
      "molten",
      "puddle",
      $"puddle-{PuddleShapes.CodeOf(mask)}.json"
    );
    Assert.True(File.Exists(file), $"shape asset not found: {file}");
    return PuddleShapes.Parse(
      Newtonsoft.Json.JsonConvert.DeserializeObject<Shape>(
        File.ReadAllText(file)
      )!
    )!;
  }

  // Fails when the full shank ladle is not the anchor at 6, or its depth is read from the bowl's cavity box.
  [Fact]
  public void The_full_shank_ladle_cools_at_exactly_six() {
    Assert.Equal(6f, LadleCooling.ShankRate(600, null), 0.06f);
  }

  // Fails when the bowl's depth is not found from the units: the half-full ladle then reads as the full one.
  [Fact]
  public void The_half_full_shank_ladle_cools_faster() {
    Assert.Equal(8.2f, LadleCooling.ShankRate(300, null), 0.16f);
  }

  // Fails when the cover is not applied to the law's rate.
  [Fact]
  public void A_cover_halves_the_shank_ladle_rate() {
    Assert.Equal(
      LadleCooling.ShankRate(600, null) * IiexValues.LadleCoverCooldownFactor,
      LadleCooling.ShankRate(600, LadleCover.Coke),
      3
    );
  }

  // Fails when the bath's depth term is dropped from the open vessel: a 7 100 u bath then reads as a full one.
  [Theory]
  [InlineData(28400, 1.79f)]
  [InlineData(7100, 4.66f)]
  public void The_stationary_ladle_cools_by_its_depth(int units, float rate) {
    Assert.Equal(rate, LadleCooling.BathRate(units, null), rate * 0.02f);
  }

  // Fails when the wall or depth term is dropped from the channel, or the cell's fill replaces its full section.
  [Fact]
  public void A_canal_cell_cools_at_about_23() {
    Assert.Equal(22.8f, CanalCooling.Rate, 22.8f * 0.02f);
    Assert.Equal(24f, CanalCooling.Rate, 24f * 0.06f);
  }

  // Fails when sand's multiplier is dropped (m = 1): the puddle then cools at a ninth of the design's rate.
  [Fact]
  public void A_small_puddle_on_the_floor_cools_in_sand_contact() {
    float av = PuddleShapes.SurfaceOverVolume(Shipped(0), 4);

    Assert.Equal(2.4286f, av, 0.01f);
    Assert.Equal(
      145.8f,
      MoltenCooling.Rate(av, CoolingContact.Sand),
      145.8f * 0.02f
    );
  }

  // Fails when the puddle's wall faces are counted twice, the footprint is read from another level, or the depth is
  // read from anything but the level's drawn top.
  [Fact]
  public void A_puddle_filling_its_cell_reads_the_flat_slab() {
    float av = PuddleShapes.SurfaceOverVolume(Shipped(15), 6);

    Assert.Equal(2f, av, 0.01f);
    Assert.Equal(
      120.1f,
      MoltenCooling.Rate(av, CoolingContact.Sand),
      120.1f * 0.02f
    );
  }

  // Fails when the puddle block entity does not hand its shape's surface over volume to the cell on its tick.
  [Fact]
  public void A_puddle_stamps_the_rate_of_its_shape_on_its_cell() {
    using var shapes = new ShapeCache(Shipped(0));
    var (be, cell) = LandPuddle(50);

    ExpandedLib.Testing.ReflectionHelpers.Invoke(be, "OnServerTick", 0f);

    Assert.Equal(
      MoltenCooling.Rate(
        PuddleShapes.SurfaceOverVolume(Shipped(0), be.Level),
        CoolingContact.Sand
      ),
      cell.CooldownSpeed,
      2
    );
  }

  // Fails when the rate's depth is not the drawn level's: 20 units then set in about 5 s and go dark in about 26 s.
  [Theory]
  [InlineData(20, 33f, 181f)]
  [InlineData(40, 33f, 181f)]
  [InlineData(80, 33f, 181f)]
  public void Iron_on_the_floor_sets_and_goes_dark_as_the_drawn_slab_does(
    int units,
    float setSeconds,
    float darkSeconds
  ) {
    float av = PuddleShapes.SurfaceOverVolume(
      Shipped(0),
      PuddleShapes.LevelOf(units / 100f)
    );
    float rate = MoltenCooling.Rate(av, CoolingContact.Sand);

    double set = MoltenCooling.HoursToCool(rate, 1500f, 0.8f * 1538f) * 120.0;
    double dark = MoltenCooling.HoursToCool(rate, 1500f, 500f) * 120.0;

    Assert.InRange(set, setSeconds * 0.8, setSeconds * 1.25);
    Assert.InRange(dark, darkSeconds * 0.8, darkSeconds * 1.25);
  }

  private sealed class ShapeCache : IDisposable {
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<
      int,
      PuddleShapes.Entry?
    > Cache = (System.Collections.Concurrent.ConcurrentDictionary<
      int,
      PuddleShapes.Entry?
    >)
      typeof(PuddleShapes)
        .GetField("Cache", BindingFlags.NonPublic | BindingFlags.Static)!
        .GetValue(null)!;

    public ShapeCache(PuddleShapes.Entry mask0) => Cache[0] = mask0;

    public void Dispose() => Cache.TryRemove(0, out _);
  }

  private static (BlockEntityMoltenPuddle, BEBehaviorMoltenCell) LandPuddle(
    int units
  ) {
    var world = new TestWorld();
    world.RegisterItem("game:ingot-iron", 1500f);
    SpillRig.Register(world);
    var at = new BlockPos(16, 16, 16, 0);
    world.Place(new BlockPos(16, 15, 16, 0), SpillRig.CastFloor(961));
    MoltenSpill.Land(world.World, at, "game:ingot-iron", 1450f, units);
    var be = (BlockEntityMoltenPuddle)world.Accessor.GetBlockEntity(at)!;
    return (be, be.Cell!);
  }

  // Fails when each holder's k at M = 9 leaves the design's M = 2 value times 4.5 (within 2%), or a bed cell keeps
  // lined contact.
  [Fact]
  public void The_bed_row_cools_in_sand_at_the_designed_rate() {
    float rate = MoltenCooling.Rate(
      SandBedLayout.RowSurfaceOverVolume,
      CoolingContact.Sand
    );

    Assert.Equal(42f * SandM2Over9, rate, 42f * SandM2Over9 * 0.02f);
  }

  // Fails when the main channel's wall or depth term is dropped, or the pig's surface is left out of a row.
  [Fact]
  public void The_bed_shapes_read_their_drawn_surface() {
    Assert.Equal(2.694f, SandBedLayout.MainSurfaceOverVolume, 0.01f);
    Assert.Equal(3.15f, SandBedLayout.RowSurfaceOverVolume, 0.03f);
  }
}
