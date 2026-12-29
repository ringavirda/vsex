using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The per-cell metal API on <see cref="BlockEntityMoltenCanal"/>: pushing, draining, heat-soaking,
/// the thermal latch, and the solidified-drop recovery.
/// </summary>
public class MoltenCanalMetalApiTests {
  private const string Iron = "game:ingot-iron";
  private const float IronMelt = 1500f;

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    world.RegisterItem(Iron, IronMelt);
    world.RegisterItem("game:metalbit-iron"); // solidified-drop target
    world.RegisterItem("game:ingot-copper", 1084f);
    return world;
  }

  private static BlockEntityMoltenCanal Canal(TestWorld world) {
    var be = new BlockEntityMoltenCanal {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "smex:moltencanal-straight-ns",
        1,
        ("type", "straight"),
        ("orientation", "ns")
      ),
    };
    world.Attach(be);
    return be;
  }

  /// <summary>A temperature-tracked metal stack the way a pouring tap/crucible hands one over.</summary>
  private static ItemStack Metal(TestWorld world, string code, float temp) {
    var stack = MoltenMetal.CreateStack(world.World, code, temp)!;
    Assert.NotNull(stack);
    return stack;
  }

  // Internal, driven by MoltenNetwork.OnTick; reached here by reflection.
  private static bool SoakHeat(
    BlockEntityMoltenCanal be,
    TestWorld world,
    float temp
  ) => (bool)ReflectionHelpers.Invoke(be, "SoakHeat", world.World, temp)!;

  private static void UpdateThermal(
    BlockEntityMoltenCanal be,
    TestWorld world
  ) => ReflectionHelpers.Invoke(be, "UpdateThermal", world.World);

  private static void EnsureMetalStack(
    BlockEntityMoltenCanal be,
    TestWorld world
  ) => ReflectionHelpers.Invoke(be, "EnsureMetalStack", world.World);

  #region PushMetal

  [Fact]
  public void PushMetal_fills_an_empty_cell_with_type_and_temperature() {
    var world = NewWorld();
    var be = Canal(world);

    int accepted = be.PushMetal(20, Metal(world, Iron, 1400f), world.World);

    Assert.Equal(20, accepted);
    Assert.Equal(20, be.CellAmount);
    Assert.Equal(Iron, be.CellMetalType);
    Assert.Equal(1400f, be.CellTemperature, 1);
  }

  [Fact]
  public void PushMetal_clamps_to_capacity_and_reports_only_what_fit() {
    var world = NewWorld();
    var be = Canal(world);
    int cap = be.MaxUnitCapacity;

    int accepted = be.PushMetal(
      cap + 50,
      Metal(world, Iron, 1400f),
      world.World
    );

    Assert.Equal(cap, accepted);
    Assert.Equal(cap, be.CellAmount);
  }

  [Fact]
  public void PushMetal_rejects_a_different_metal_type() {
    var world = NewWorld();
    var be = Canal(world);
    be.PushMetal(10, Metal(world, Iron, 1400f), world.World);

    int accepted = be.PushMetal(
      10,
      Metal(world, "game:ingot-copper", 1200f),
      world.World
    );

    Assert.Equal(0, accepted);
    Assert.Equal(10, be.CellAmount);
    Assert.Equal(Iron, be.CellMetalType);
  }

  [Fact]
  public void PushMetal_volume_weights_the_blended_temperature() {
    var world = NewWorld();
    var be = Canal(world);
    be.PushMetal(10, Metal(world, Iron, 1000f), world.World);
    be.PushMetal(30, Metal(world, Iron, 1400f), world.World);

    // (10*1000 + 30*1400) / 40 = 1300
    Assert.Equal(40, be.CellAmount);
    Assert.Equal(1300f, be.CellTemperature, 0);
  }

  #endregion

  #region DrainMetal

  [Fact]
  public void DrainMetal_removes_a_partial_amount_and_keeps_the_metal() {
    var world = NewWorld();
    var be = Canal(world);
    be.PushMetal(40, Metal(world, Iron, 1400f), world.World);

    int drained = be.DrainMetal(15);

    Assert.Equal(15, drained);
    Assert.Equal(25, be.CellAmount);
    Assert.Equal(Iron, be.CellMetalType);
  }

  [Fact]
  public void DrainMetal_emptying_a_cell_clears_its_metal_type() {
    var world = NewWorld();
    var be = Canal(world);
    be.PushMetal(20, Metal(world, Iron, 1400f), world.World);

    int drained = be.DrainMetal(999);

    Assert.Equal(20, drained);
    Assert.True(be.IsCellEmpty);
    Assert.Equal("", be.CellMetalType);
    Assert.Equal(0, be.GlowLightLevel);
  }

  #endregion

  #region SoakHeat

  [Fact]
  public void SoakHeat_raises_temperature_without_adding_volume() {
    var world = NewWorld();
    var be = Canal(world);
    be.PushMetal(20, Metal(world, Iron, 1300f), world.World);

    bool soaked = SoakHeat(be, world, 1450f);

    Assert.True(soaked);
    Assert.Equal(20, be.CellAmount);
    Assert.Equal(1450f, be.CellTemperature, 0);
  }

  [Fact]
  public void SoakHeat_does_nothing_when_incoming_is_not_hotter() {
    var world = NewWorld();
    var be = Canal(world);
    be.PushMetal(20, Metal(world, Iron, 1400f), world.World);

    Assert.False(SoakHeat(be, world, 1400f));
    Assert.False(SoakHeat(be, world, 1000f));
  }

  [Fact]
  public void SoakHeat_does_nothing_for_an_empty_cell() {
    var world = NewWorld();
    Assert.False(SoakHeat(Canal(world), world, 1500f));
  }

  #endregion

  #region UpdateThermal

  [Fact]
  public void UpdateThermal_latches_solidified_below_the_melting_point() {
    var world = NewWorld();
    var be = Canal(world);
    // Poured in below iron's 1500 melt point -> next thermal tick should latch it solid.
    be.PushMetal(20, Metal(world, Iron, 1400f), world.World);
    Assert.False(be.Solidified);

    UpdateThermal(be, world);

    Assert.True(be.Solidified);
    Assert.True(be.IsConnectionBroken());
  }

  [Fact]
  public void UpdateThermal_keeps_a_cell_above_the_melting_point_liquid() {
    var world = NewWorld();
    var be = Canal(world);
    be.PushMetal(20, Metal(world, Iron, 1600f), world.World);

    UpdateThermal(be, world);

    Assert.False(be.Solidified);
    Assert.True(be.HasMoltenMetal);
  }

  #endregion

  #region CellState / IsHardened

  [Theory]
  [InlineData(1400f, MoltenState.Liquid)] // >= 0.8 * 1500
  [InlineData(900f, MoltenState.Cooling)] // between 0.3 and 0.8
  [InlineData(300f, MoltenState.Hardened)] // < 0.3 * 1500
  public void CellState_classifies_against_the_melting_point(
    float temp,
    MoltenState expected
  ) {
    var world = NewWorld();
    var be = Canal(world);
    be.PushMetal(20, Metal(world, Iron, temp), world.World);

    Assert.Equal(expected, be.CellState);
    Assert.Equal(expected == MoltenState.Hardened, be.IsHardened);
  }

  [Fact]
  public void CellState_reads_liquid_for_an_empty_cell() {
    var world = NewWorld();
    Assert.Equal(MoltenState.Liquid, Canal(world).CellState);
  }

  #endregion

  #region Solidified drop

  [Fact]
  public void GetSolidifiedDrop_yields_metalbits_scaled_by_amount() {
    var world = NewWorld();
    var be = Canal(world);
    be.PushMetal(20, Metal(world, Iron, 300f), world.World);
    UpdateThermal(be, world); // hardens it

    var drop = be.GetSolidifiedDrop(world.World);

    Assert.NotNull(drop);
    Assert.Equal("game:metalbit-iron", drop!.Collectible.Code.ToString());
    Assert.Equal(20 / 5, drop.StackSize); // 1 bit per 5 units
  }

  // Fails when a residue under one bit is paid as a whole bit (mutant: BuildRecovery counts Math.Max(1, ...)).
  [Theory]
  [InlineData(4, 0)]
  [InlineData(5, 1)]
  [InlineData(9, 1)]
  public void A_set_cell_chisels_out_one_bit_to_each_5_units(
    int units,
    int bits
  ) {
    var world = NewWorld();
    var be = Canal(world);
    be.PushMetal(units, Metal(world, Iron, 300f), world.World);
    UpdateThermal(be, world);

    ItemStack? drop = be.ClearSolidified();

    Assert.Equal(bits, drop?.StackSize ?? 0);
    Assert.Equal(0, be.CellAmount);
  }

  [Fact]
  public void GetSolidifiedDrop_is_null_while_still_liquid() {
    var world = NewWorld();
    var be = Canal(world);
    be.PushMetal(20, Metal(world, Iron, 1400f), world.World);

    Assert.Null(be.GetSolidifiedDrop(world.World));
  }

  #endregion

  #region Re-use: refill after chiselling out a plug

  // Pour, harden, chisel out, pour again.
  [Fact]
  public void A_chiselled_out_cell_accepts_a_fresh_pour_and_rejoins_the_run() {
    var world = NewWorld();
    var be = Canal(world);

    be.PushMetal(20, Metal(world, Iron, 300f), world.World);
    UpdateThermal(be, world);
    Assert.True(be.Solidified);
    Assert.True(be.IsConnectionBroken()); // a hardened plug severs the run

    Assert.NotNull(be.ClearSolidified());
    Assert.False(be.Solidified);
    Assert.True(be.IsCellEmpty);

    // No blend against the cleared plug's residue.
    int accepted = be.PushMetal(20, Metal(world, Iron, 1450f), world.World);

    Assert.Equal(20, accepted);
    Assert.Equal(1450f, be.CellTemperature, 0); // fresh temperature, not blended with the old plug
    Assert.False(be.IsConnectionBroken()); // connectivity restored
    Assert.True(be.HasMoltenMetal);
  }

  // Fails when ClearSolidified's side check is dropped and the client clears the plug itself.
  [Fact]
  public void A_client_chisel_leaves_the_plug_to_the_server() {
    var world = NewWorld();
    var be = Canal(world);
    be.PushMetal(20, Metal(world, Iron, 300f), world.World);
    UpdateThermal(be, world);
    be.Api = world.ClientApi;

    Assert.Null(be.ClearSolidified());
    Assert.True(be.Solidified);
    Assert.False(be.IsCellEmpty);
  }

  // Fails when a client canal relights on a glow change (mutant: the Side == Server test out of RelightIfGlowChanged).
  // Fails when it keeps a stale glow (mutant: _lastGlow not set).
  [Fact]
  public void A_client_canal_takes_its_glow_without_a_relight() {
    var world = NewWorld();
    var be = Canal(world);
    be.PushMetal(20, Metal(world, Iron, 1450f), world.World);
    be.Api = world.ClientApi;
    world.ClientApi.World.BlockAccessor.ClearReceivedCalls();

    ReflectionHelpers.Invoke(be, "RelightIfGlowChanged", (byte)0);

    Assert.True(be.GlowLightLevel > 0);
    Assert.Equal(be.GlowLightLevel, be.LitGlow);
    world
      .ClientApi.World.BlockAccessor.DidNotReceive()
      .ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());
  }

  // The type guard keys off live cell content, cleared by the chisel.
  [Fact]
  public void A_chiselled_out_cell_accepts_a_different_metal() {
    var world = NewWorld();
    var be = Canal(world);

    be.PushMetal(20, Metal(world, Iron, 300f), world.World);
    UpdateThermal(be, world);
    be.ClearSolidified();

    int accepted = be.PushMetal(
      20,
      Metal(world, "game:ingot-copper", 1200f),
      world.World
    );

    Assert.Equal(20, accepted);
    Assert.Equal("game:ingot-copper", be.CellMetalType);
  }

  #endregion

  #region EnsureMetalStack (post-load rebuild)

  [Fact]
  public void EnsureMetalStack_rebuilds_the_carrier_so_thermal_runs_after_load() {
    var world = NewWorld();
    var be = Canal(world);

    // Simulate a fresh load: state arrives through the tree, no live carrier yet.
    var tree = new TreeAttribute();
    tree.SetInt("cellAmount", 20);
    tree.SetString("cellMetalType", Iron);
    tree.SetFloat("cellTemperature", 1400f);
    be.FromTreeAttributes(tree, world.World);

    EnsureMetalStack(be, world);
    UpdateThermal(be, world);

    // With the carrier rebuilt, the below-melt cell latches solid on the first tick.
    Assert.True(be.Solidified);
  }

  #endregion
}
