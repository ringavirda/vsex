using System;
using System.Linq;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The pool's two limits: iron reaching the slag notch runs out of the slag tap, and a pool reaching the
/// tuyeres puts the furnace out.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class HearthOverflowTests {
  private const int Band = 640;

  #region Rig

  private static (TestWorld World, BlockEntityBlastFurnaceCold Furnace) Rig() {
    var world = new TestWorld();
    foreach (string metal in new[] { "pigiron", "castiron", "slag" }) {
      world.RegisterItem(MetalRegistry.MoltenItemOf(metal).ToString(), 1500f);
      world.RegisterItem(
        MetalRegistry.SolidDropOf(MetalRegistry.MoltenItemOf(metal)).ToString()
      );
    }
    world.RegisterItem("iiex:slag", 1500f);
    HearthRig.Register(world, "iiex:hearthmetal-pigiron", 951);
    world.Register(TestBlocks.Configure(new Block(), "game:rock-granite", 953));
    SpillRig.Register(world);

    var furnace = new BlockEntityBlastFurnaceCold {
      Pos = new BlockPos(0, 16, 0),
      Block = TestBlocks.Configure(
        new BlockColdBlastHearth(),
        "iiex:furnace-coldblasthearth-n",
        1,
        ("side", "north")
      ),
    };
    world.Place(furnace.Pos, furnace.Block, furnace);
    world.Attach(furnace);
    StructureRig.Around(
      world,
      furnace,
      BlockColdBlastHearth.Definitions("iiex").Single()
    );
    furnace.ApplyStructureRotation();
    ReflectionHelpers.Invoke(furnace, "CacheAttributes");
    return (world, furnace);
  }

  private static FurnaceTapHole SlagTap(
    TestWorld world,
    BlockEntityBlastFurnaceCold furnace,
    bool withCanal
  ) => TapAt(world, furnace.SlagHole, withCanal);

  private static FurnaceTapHole MetalTap(
    TestWorld world,
    BlockEntityBlastFurnaceCold furnace
  ) => TapAt(world, furnace.IronHole, true);

  private static FurnaceTapHole TapAt(
    TestWorld world,
    FurnaceTapHole tap,
    bool withCanal
  ) {
    if (withCanal) {
      var start = new BlockEntityMoltenCanalStart {
        Block = TestBlocks.Configure(
          new Block(),
          "smex:moltencanalstart-ns",
          3,
          ("type", "start"),
          ("orientation", "ns")
        ),
      };
      world.Place(tap.SpoutPos()!, start.Block, start);
      world.Attach(start);
    }
    return tap;
  }

  private static void Fill(
    BlockEntityShaftFurnace furnace,
    double ironBands,
    double slagBands
  ) {
    int cells = furnace.PoolCells.Count;
    furnace.Pool.AddLiquid(
      PoolMaterial.Iron,
      (int)(ironBands * cells * Band),
      1600f
    );
    furnace.Pool.AddLiquid(
      PoolMaterial.Slag,
      (int)(slagBands * cells * Band),
      1500f
    );
  }

  private static void Drain(BlockEntityShaftFurnace furnace) =>
    ReflectionHelpers.Invoke(furnace, "DrainProducts", false);

  private static void Burn(BlockEntityShaftFurnace furnace) {
    ReflectionHelpers.SetField(furnace, "<BlownIn>k__BackingField", true);
    ReflectionHelpers.SetField(furnace, "_state", FurnaceState.Melting);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1500f);
  }

  #endregion

  #region Iron at the slag notch

  private static BlockEntityMoltenCanalStart CanalUnder(
    TestWorld world,
    FurnaceTapHole tap
  ) =>
    Assert.IsType<BlockEntityMoltenCanalStart>(
      world.GetBlockEntity(tap.SpoutPos()!)
    );

  // Fails when the overflow is read at band 11, not the slag notch's band 10, or the plugged slag tap is left plugged,
  // or the iron above the notch does not go into the canal start under the spout.
  [Fact]
  public void Iron_at_the_notch_unplugs_the_slag_tap_and_pours_into_a_canal_under_it() {
    var (world, furnace) = Rig();
    FurnaceTapHole tap = SlagTap(world, furnace, true);
    Assert.True(tap.IsPlugged);
    Fill(furnace, 9.5, 0);
    int iron = furnace.Pool.LiquidIronUnits;

    Drain(furnace);

    Assert.False(tap.IsPlugged);
    var canal = CanalUnder(world, tap);
    Assert.Equal(
      MetalRegistry.MoltenItemOf("pigiron").ToString(),
      canal.CellMetalType
    );
    Assert.True(canal.CellAmount > 0);
    Assert.Equal(iron - canal.CellAmount, furnace.Pool.LiquidIronUnits);
  }

  // Fails when the overflow draws more than TapDrainPerTick of the iron above the notch in a tick.
  [Fact]
  public void The_overflow_pours_at_most_one_taps_draw_a_tick() {
    var (world, furnace) = Rig();
    FurnaceTapHole tap = SlagTap(world, furnace, true);
    Fill(furnace, 9.5, 0);
    int iron = furnace.Pool.LiquidIronUnits;

    Drain(furnace);

    Assert.Equal(
      IiexValues.TapDrainPerTick,
      iron - furnace.Pool.LiquidIronUnits
    );
  }

  // Fails when the overflow with no canal or ladle under the spout is held back or forms a block at the runner head,
  // not landed as an iron puddle on the floor by the spill rule.
  [Fact]
  public void Iron_at_the_notch_with_nothing_under_the_spout_spills_a_puddle_on_the_floor() {
    var (world, furnace) = Rig();
    FurnaceTapHole tap = SlagTap(world, furnace, false);
    BlockPos spout = tap.SpoutPos()!;
    world.Place(
      spout.DownCopy(),
      world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );
    BlockPos head = spout.UpCopy();
    Fill(furnace, 9.5, 0);
    int iron = furnace.Pool.LiquidIronUnits;

    Drain(furnace);

    Assert.False(tap.IsPlugged);
    Assert.Equal(SpillRig.PuddleId, world.GetBlock(spout).Id);
    Assert.Equal(0, world.GetBlock(head).Id);
    Assert.Equal(
      IiexValues.TapDrainPerTick,
      iron - furnace.Pool.LiquidIronUnits
    );
  }

  // Fails when the slag is not poured before the iron, or the refused iron ends the slag's stream in the same tick
  // (mutant: PourOverflowIron called without the slagPoured test).
  [Fact]
  public void The_slag_above_the_notch_pours_out_of_the_slag_tap_before_the_iron() {
    var (world, furnace) = Rig();
    FurnaceTapHole tap = SlagTap(world, furnace, true);
    Fill(furnace, 8.5, 1);
    int iron = furnace.Pool.LiquidIronUnits;
    int slag = furnace.Pool.LiquidSlagUnits;

    Drain(furnace);

    Assert.True(furnace.Pool.LiquidSlagUnits < slag);
    Assert.Equal(iron, furnace.Pool.LiquidIronUnits);
    Assert.True(tap.Pouring);
    Assert.Equal(
      MetalRegistry.MoltenItemOf("slag").ToString(),
      CanalUnder(world, tap).CellMetalType
    );
  }

  // Fails when the iron under the notch overflows: a pool under band 10 leaves the tap plugged and the canal empty.
  [Fact]
  public void Iron_under_the_notch_pours_nothing() {
    var (world, furnace) = Rig();
    FurnaceTapHole tap = SlagTap(world, furnace, true);
    Fill(furnace, 7.5, 2);
    int iron = furnace.Pool.LiquidIronUnits;

    Drain(furnace);

    Assert.True(tap.IsPlugged);
    Assert.Equal(0, CanalUnder(world, tap).CellAmount);
    Assert.Equal(iron, furnace.Pool.LiquidIronUnits);
  }

  // Fails when the overflow pours iron through a notch that set iron covers.
  [Fact]
  public void Liquid_iron_over_a_set_notch_pours_nothing_and_keeps_the_plug() {
    var (world, furnace) = Rig();
    FurnaceTapHole tap = SlagTap(world, furnace, true);
    Fill(furnace, 11, 0);
    furnace.Pool.SetLayer(PoolMaterial.Iron);
    Fill(furnace, 1, 0);
    int cells = furnace.PoolCells.Count;
    Assert.True(
      furnace.Pool.SetCoversBand(IiexValues.HearthSlagSpoutBand, cells)
    );
    Assert.True(
      furnace.Pool.IronTopBand(cells) >= IiexValues.HearthSlagSpoutBand
    );
    int liquid = furnace.Pool.LiquidIronUnits;
    Assert.True(liquid > 0);

    Drain(furnace);

    Assert.True(tap.IsPlugged);
    Assert.Equal(0, CanalUnder(world, tap).CellAmount);
    Assert.Equal(liquid, furnace.Pool.LiquidIronUnits);
  }

  #endregion

  #region Flooded tuyeres

  // Fails when the chill check is gone, or the chill sets the pool at once: the furnace stays blown in, or the liquid is set.
  [Fact]
  public void A_pool_at_the_tuyeres_puts_the_furnace_out_and_leaves_the_liquid_standing() {
    var (world, furnace) = Rig();
    Burn(furnace);
    Assert.True(furnace.BlownIn);
    Fill(furnace, 15, 0);

    Drain(furnace);

    Assert.False(furnace.BlownIn);
    Assert.Equal(FurnaceState.Idle, furnace.State);
    Assert.True(furnace.Pool.LiquidIronUnits > 0);
    Assert.DoesNotContain(furnace.Pool.Segments, s => s.Set);
  }

  // Fails when a flooded pool is set at once, so an open iron tap draws nothing from it on the idle tick.
  [Fact]
  public void An_open_iron_tap_drains_the_flooded_pool_once_the_furnace_is_out() {
    var (world, furnace) = Rig();
    FurnaceTapHole tap = MetalTap(world, furnace);
    Burn(furnace);
    Fill(furnace, 15, 0);
    Drain(furnace);
    Assert.Equal(FurnaceState.Idle, furnace.State);
    tap.SetPlugged(false);
    int iron = furnace.Pool.LiquidIronUnits;

    ReflectionHelpers.Invoke(furnace, "OnIdleProductionTick", 1f);

    Assert.True(furnace.Pool.LiquidIronUnits < iron);
  }

  #endregion

  #region Out furnace

  // Fails when an out furnace stops draining through an open tap.
  [Fact]
  public void An_out_furnace_drains_through_an_open_tap() {
    var (world, furnace) = Rig();
    FurnaceTapHole tap = SlagTap(world, furnace, true);
    tap.SetPlugged(false);
    Fill(furnace, 6, 6);
    int slag = furnace.Pool.LiquidSlagUnits;
    Assert.Equal(FurnaceState.Idle, furnace.State);

    ReflectionHelpers.Invoke(furnace, "OnIdleProductionTick", 1f);

    Assert.True(furnace.Pool.LiquidSlagUnits < slag);
  }

  // Fails when OnProductionTick stops draining open taps for a lit furnace that is not yet Melting.
  [Fact]
  public void A_firing_furnace_drains_through_an_open_tap() {
    var (world, furnace) = Rig();
    FurnaceTapHole tap = SlagTap(world, furnace, true);
    tap.SetPlugged(false);
    Fill(furnace, 6, 6);
    ReflectionHelpers.SetField(furnace, "<BlownIn>k__BackingField", true);
    ReflectionHelpers.SetField(furnace, "_state", FurnaceState.Firing);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1500f);
    Assert.True(furnace.BlownIn);
    int slag = furnace.Pool.LiquidSlagUnits;

    ReflectionHelpers.Invoke(furnace, "OnProductionTick", 1f);

    Assert.True(furnace.Pool.LiquidSlagUnits < slag);
  }

  // Fails when OnProductionTick drains the open taps a second time on the tick whose own drain chilled the furnace out: the
  // iron tap and the overflow draw one tap's worth each.
  [Fact]
  public void A_tick_that_chills_the_furnace_out_drains_the_taps_once() {
    var scene = ColdBlastFurnaceScenes.Complete();
    Assert.True(
      scene.RunUntil(s => s.State == FurnaceState.Melting, 600) > 0,
      "the furnace should have reached Melting on blast"
    );
    Assert.True(scene.OpenIronTap());
    BlockEntityBlastFurnaceCold core = scene.Core;
    int cells = core.PoolCells.Count;
    core.Pool.AddLiquid(
      PoolMaterial.Iron,
      core.PoolCapacityUnits + 2 * cells * core.Pool.UnitsPerBand,
      1600f
    );
    int before = core.Pool.LiquidIronUnits;

    scene.RunLive(1);

    Assert.NotEqual(FurnaceState.Melting, scene.State);
    int drawn = before - core.Pool.LiquidIronUnits;
    Assert.InRange(drawn, 1, 2 * IiexValues.TapDrainPerTick);
  }

  #endregion
}
