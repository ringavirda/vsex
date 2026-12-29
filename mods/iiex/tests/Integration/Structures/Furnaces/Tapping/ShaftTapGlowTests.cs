using System.Linq;
using System.Reflection;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A shaft furnace's open tap-hole shows the glow of the liquid metal in its hearth; a plugged one stays
/// dark.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class ShaftTapGlowTests {
  private const float PoolC = 1600f;

  private static ColdBlastFurnaceRig Pooled(float iron = 5) {
    var rig = new ColdBlastFurnaceRig(charge: -1);
    int cells = rig.Core.PoolCells.Count;
    rig.Core.Pool.AddLiquid(
      PoolMaterial.Iron,
      (int)(iron * cells * 640),
      PoolC
    );
    return rig;
  }

  private static void Tick(ColdBlastFurnaceRig rig) =>
    ReflectionHelpers.Invoke(rig.Core, "OnIdleProductionTick", 1f);

  private static byte FillerLight(ColdBlastFurnaceRig rig, BlockPos cell) =>
    FillerLight(rig.World, rig.Core, cell);

  // Fails when a set pool cooling within one tap-light step is not sent to the client (mutant: `|| rebanded` out of
  // CoolPool's sync test).
  [Fact]
  public void A_set_pool_cooling_across_a_band_is_sent_to_the_client() {
    ColdBlastFurnaceRig rig = Pooled();
    rig.Core.Pool.SetSegmentTemperature(0, 1200f);
    rig.Core.Pool.SetAll();
    ReflectionHelpers.SetProperty(rig.Core, "_internalTemp", 1149f);
    rig.World.Accessor.ClearReceivedCalls();

    ReflectionHelpers.Invoke(rig.Core, "CoolPool");

    Assert.True(rig.Core.Pool.Segments[0].Set);
    Assert.Equal(1149f, rig.Core.Pool.Segments[0].Temperature);
    rig.World.Accessor.Received().MarkBlockEntityDirty(rig.Core.Pos);
  }

  // Fails when an open tap stays dark over a liquid pool (mutants: the RelightGlow call of OnIdleProductionTick removed;
  // BlockColdBlastHearth.GetFillerLightHsv returning the base light) or a plugged one lights (mutant: OpenTaps all set).
  [Fact]
  public void An_open_tap_lights_its_cell_over_a_liquid_pool_and_a_plugged_one_stays_dark() {
    ColdBlastFurnaceRig rig = Pooled();
    Assert.True(rig.OpenIronTap());

    Tick(rig);

    Assert.Equal(24, rig.Core.LitGlow);
    Assert.Equal(24, FillerLight(rig, rig.IronTap.Pos));
    Assert.Equal(0, FillerLight(rig, rig.SlagTap.Pos));
  }

  // Fails when the pool's glow shows through a plugged tap (mutant: GlowLightLevel not asking whether a tap is open).
  [Fact]
  public void A_plugged_tap_shows_no_glow_over_a_liquid_pool() {
    ColdBlastFurnaceRig rig = Pooled();

    Tick(rig);

    Assert.Equal(0, rig.Core.LitGlow);
    Assert.Equal(0, FillerLight(rig, rig.IronTap.Pos));
  }

  // Fails when a set pool leaves an open tap dark (mutant: PoolGlowLevel skips set layers).
  [Fact]
  public void An_open_tap_lights_over_a_set_pool_that_is_still_hot() {
    ColdBlastFurnaceRig rig = Pooled();
    Assert.True(rig.OpenIronTap());
    rig.Core.Pool.SetAll();

    Assert.Equal(24, rig.Core.GlowLightLevel);
  }

  // Fails when the glow stays once the pool is gone (mutant: RelightGlow reached only while the pool holds metal).
  [Fact]
  public void An_emptied_pool_puts_the_open_tap_out() {
    ColdBlastFurnaceRig rig = Pooled();
    Assert.True(rig.OpenIronTap());
    Tick(rig);
    Assert.Equal(24, rig.Core.LitGlow);

    rig.DrainPool();
    Tick(rig);
    rig.World.AdvanceHours(GlowHold.Hours + 0.01);
    Tick(rig);

    Assert.Equal(0, rig.Core.LitGlow);
    Assert.Equal(0, FillerLight(rig, rig.IronTap.Pos));
  }

  // Fails when a steady furnace relights or syncs on each tick (mutants: the equal-level return of
  // GlowRelight.Apply removed; a MarkDirty at the end of RelightGlow).
  [Fact]
  public void A_steady_furnace_relights_and_syncs_nothing_over_sixty_ticks() {
    ColdBlastFurnaceRig rig = Pooled();
    Assert.True(rig.OpenIronTap());
    Tick(rig);
    Assert.Equal(24, rig.Core.LitGlow);
    rig.World.Accessor.ClearReceivedCalls();

    for (int i = 0; i < 60; i++)
      Tick(rig);

    Assert.Equal(24, rig.Core.LitGlow);
    rig.World.Accessor.DidNotReceive()
      .ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());
    rig.World.Accessor.DidNotReceive()
      .RemoveBlockLight(Arg.Any<byte[]>(), Arg.Any<BlockPos>());
    Assert.InRange(
      rig.World.Accessor.ReceivedCalls()
        .Count(c => c.GetMethodInfo().Name == "MarkBlockEntityDirty"),
      0,
      59
    );
  }

  // Fails when plugging the tap leaves its cell lit (mutants: GlowLightLevel not asking whether a tap is open;
  // GetFillerLightHsv of BlockColdBlastHearth returning the base light).
  [Fact]
  public void A_tap_plugged_while_the_pool_glows_puts_its_cell_out() {
    ColdBlastFurnaceRig rig = Pooled();
    Assert.True(rig.OpenIronTap());
    Tick(rig);
    Assert.Equal(24, FillerLight(rig, rig.IronTap.Pos));
    rig.IronTap.SetPlugged(true);

    Tick(rig);
    rig.World.AdvanceHours(GlowHold.Hours + 0.01);
    Tick(rig);

    Assert.Equal(0, rig.Core.LitGlow);
    Assert.Equal(0, FillerLight(rig, rig.IronTap.Pos));
    GlowRelightTests.ReceivedRemoval(rig.World.Accessor, 24, rig.IronTap.Pos);
  }

  // Fails when the client's furnace takes the glow from its tree without lighting its open tap cell (mutant: the
  // Follow call of BlockEntityShaftFurnace.ApplyGlow removed).
  [Fact]
  public void A_glow_from_the_tree_lights_the_clients_open_tap_cell() {
    ColdBlastFurnaceRig rig = Pooled();
    Assert.True(rig.OpenIronTap());
    var dark = new TreeAttribute();
    rig.Core.ToTreeAttributes(dark);
    var lit = (TreeAttribute)dark.Clone();
    lit.SetInt("glow", 24);
    rig.Core.Api = rig.World.ClientApi;
    IBlockAccessor client = rig.World.ClientApi.World.BlockAccessor;
    int id = client.GetBlock(rig.IronTap.Pos).BlockId;
    client.ClearReceivedCalls();

    rig.Core.FromTreeAttributes(lit, rig.World.ClientApi.World);

    client.Received(1).ExchangeBlock(id, rig.IronTap.Pos);
    client.DidNotReceive().ExchangeBlock(Arg.Any<int>(), rig.SlagTap.Pos);
  }

  // Fails when a broken furnace leaves its tap light in the cell (mutant: OnBlockRemoved of BlockEntityShaftFurnace
  // taking out nothing).
  [Fact]
  public void A_broken_furnace_takes_the_light_out_of_its_open_tap_cell() {
    ColdBlastFurnaceRig rig = Pooled();
    Assert.True(rig.OpenIronTap());
    Tick(rig);
    rig.World.Accessor.ClearReceivedCalls();

    rig.Core.OnBlockRemoved();

    GlowRelightTests.ReceivedRemoval(rig.World.Accessor, 24, rig.IronTap.Pos);
    Assert.Equal(0, rig.Core.LitGlow);
    Assert.Equal(0, FillerLight(rig, rig.IronTap.Pos));
  }

  // Fails when a save without the glow keys does not load as dark, or one with them does not keep its level (mutants:
  // GlowHold.Load leaving the level it had; the glow save removed).
  [Fact]
  public void A_save_loads_with_or_without_the_glow_keys() {
    ColdBlastFurnaceRig rig = Pooled();
    Assert.True(rig.OpenIronTap());
    Tick(rig);
    var tree = new TreeAttribute();
    rig.Core.ToTreeAttributes(tree);
    Assert.True(tree.HasAttribute("glow"));

    rig.Core.FromTreeAttributes(tree, rig.World.World);
    Assert.Equal(24, rig.Core.LitGlow);

    tree.RemoveAttribute("glow");
    tree.RemoveAttribute("glowLowerSince");
    rig.Core.FromTreeAttributes(tree, rig.World.World);
    Assert.Equal(0, rig.Core.LitGlow);
  }

  // Fails when the cupola's open tap stays dark over its pool (mutants: its TapGlowCells override removed;
  // BlockCupolaHearth.GetFillerLightHsv returning the base light) or its plugged slag hole lights.
  [Fact]
  public void An_open_cupola_tap_lights_its_cell_and_the_plugged_slag_hole_stays_dark() {
    var rig = new CupolaRig(charge: -1);
    rig.Furnace.Pool.AddLiquid(PoolMaterial.Iron, 2000, PoolC);
    rig.Furnace.IronHole.SetPlugged(false);

    ReflectionHelpers.Invoke(rig.Furnace, "OnIdleProductionTick", 1f);

    Assert.Equal(24, rig.Furnace.LitGlow);
    Assert.Equal(
      24,
      FillerLight(rig.World, rig.Furnace, rig.Furnace.IronHole.Pos)
    );
  }

  private static byte FillerLight(
    TestWorld world,
    BlockEntityShaftFurnace furnace,
    BlockPos cell
  ) =>
    ((IFillerLightSource)furnace.Block).GetFillerLightHsv(
      world.Accessor,
      furnace.Pos,
      cell,
      null
    )[2];
}
