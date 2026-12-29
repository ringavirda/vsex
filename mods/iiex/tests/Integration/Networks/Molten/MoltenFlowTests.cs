using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Drives the molten network end to end, with a fake ingot item standing in for the resolved game collectible.</summary>
public class MoltenFlowTests {
  private const string Metal = "game:ingot-iron";

  /// <summary>A configured ns molten-canal block, with Type and Orientation set by reflection, OnLoaded skipped.</summary>
  private static BlockMoltenCanal Canal() {
    var block = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanal()),
      "smex:moltencanal-straight-ns",
      1,
      ("type", "straight"),
      ("orientation", "ns")
    );
    block.SetNetworkTypeForTest("straight");
    block.ApplyOrientationForTest("ns");
    return block;
  }

  /// <summary>A two-cell molten run along +Z, both cells in one network, with the world wired to
  /// resolve the fake metal item.</summary>
  private static (
    TestWorld world,
    BlockEntityMoltenCanal a,
    BlockEntityMoltenCanal b
  ) Run() {
    var world = new TestWorld();
    world.RegisterNetwork("molten", sys => new MoltenNetwork(sys));

    var item = new Item { Code = new AssetLocation(Metal) };
    world.World.GetItem(Arg.Any<AssetLocation>()).Returns(item);

    var block = Canal();
    var a = new BlockEntityMoltenCanal {
      Pos = new BlockPos(0, 0, 0),
      Block = block,
    };
    var b = new BlockEntityMoltenCanal {
      Pos = new BlockPos(0, 0, 1),
      Block = block,
    };
    world.Place(a.Pos, block, a);
    world.Place(b.Pos, block, b);
    world.Attach(a);
    world.Attach(b);

    world.AddNode(a.Pos, "molten");
    world.AddNode(b.Pos, "molten");
    return (world, a, b);
  }

  private static ItemStack MetalStack(TestWorld world) =>
    new(world.World.GetItem(new AssetLocation(Metal)), 1);

  [Fact]
  public void Both_cells_join_one_network() {
    var (world, a, b) = Run();
    Assert.Same(world.NetworkAt(a.Pos), world.NetworkAt(b.Pos));
  }

  // Fails when a tap spawned against a run stays off it while the world does not yet answer its entity,
  // as the engine's spawn leaves it during Initialize.
  [Fact]
  public void A_tap_spawned_against_a_run_joins_it() {
    var (world, _, b) = Run();
    world.SpawnInitializesBeforeRegistering = true;
    world.RegisterBlockEntityFactory(
      "MoltenCanalTap",
      () => new BlockEntityMoltenCanalTap()
    );
    var pos = new BlockPos(0, 0, 2);
    var block = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanalTap()),
      "iiex:molten-canal-tap-fire-n",
      3,
      ("type", "tap"),
      ("orientation", "n")
    );
    block.SetNetworkTypeForTest("tap");
    block.ApplyOrientationForTest("n");
    world.Place(pos, block);

    world.Accessor.SpawnBlockEntity("MoltenCanalTap", pos, null);

    Assert.NotNull(world.NetworkAt(pos));
    Assert.Same(world.NetworkAt(b.Pos), world.NetworkAt(pos));
  }

  [Fact]
  public void PushMetal_fills_a_cell_up_to_its_capacity() {
    var (world, a, _) = Run();

    int accepted = a.PushMetal(40, MetalStack(world), world.World);

    Assert.Equal(40, accepted);
    Assert.Equal(40, a.CellAmount);
    Assert.Equal(Metal, a.CellMetalType);
    Assert.True(a.HasMoltenMetal);
  }

  [Fact]
  public void PushMetal_clamps_to_the_cell_capacity() {
    var (world, a, _) = Run();
    // Capacity defaults to 110 units; a 200-unit push tops out there.
    int accepted = a.PushMetal(200, MetalStack(world), world.World);
    Assert.Equal(110, accepted);
    Assert.Equal(110, a.CellAmount);
  }

  [Fact]
  public void DrainMetal_removes_and_empties_the_cell() {
    var (world, a, _) = Run();
    a.PushMetal(30, MetalStack(world), world.World);

    Assert.Equal(20, a.DrainMetal(20));
    Assert.Equal(10, a.CellAmount);

    a.DrainMetal(10);
    Assert.True(a.IsCellEmpty);
    Assert.Equal("", a.CellMetalType);
  }

  [Fact]
  public void A_tick_flows_metal_across_the_connector_and_conserves_the_total() {
    var (world, a, b) = Run();
    a.PushMetal(40, MetalStack(world), world.World);
    Assert.Equal(0, b.CellAmount);

    world.Tick();

    Assert.True(b.CellAmount > 0, "metal should flow into the empty neighbour");
    Assert.True(a.CellAmount < 40, "the giver should lose metal");
    Assert.Equal(40, a.CellAmount + b.CellAmount); // nothing created or destroyed
  }

  #region Levelling converges (it used to oscillate)

  // A levelling edge moves half the difference, never the whole amount.

  [Fact]
  public void A_levelling_tick_never_overshoots_the_midpoint() {
    var (world, a, b) = Run();
    a.PushMetal(40, MetalStack(world), world.World);
    b.PushMetal(20, MetalStack(world), world.World);

    world.Tick();

    // The giver must still be the fuller cell after a tick.
    Assert.True(
      a.CellAmount >= b.CellAmount,
      $"the fuller cell became the emptier one ({a.CellAmount} vs {b.CellAmount}) - this is the oscillation"
    );
    Assert.Equal(60, a.CellAmount + b.CellAmount);
  }

  [Fact]
  public void A_pair_settles_level_and_stays_there() {
    var (world, a, b) = Run();
    a.PushMetal(40, MetalStack(world), world.World);
    b.PushMetal(20, MetalStack(world), world.World);

    for (int i = 0; i < 20; i++)
      world.Tick();

    // Integer halving terminates at a 1-unit difference for an odd total.
    Assert.True(
      System.Math.Abs(a.CellAmount - b.CellAmount) <= 1,
      $"the pair never settled: {a.CellAmount} vs {b.CellAmount}"
    );
    Assert.Equal(60, a.CellAmount + b.CellAmount);

    // At rest: another tick moves nothing.
    int before = a.CellAmount;
    world.Tick();
    Assert.Equal(before, a.CellAmount);
  }

  [Fact]
  public void A_near_level_pair_still_closes_the_gap() {
    // A difference below MoltenMinFlowAmount (10) must still flow, not floor to zero.
    var (world, a, b) = Run();
    a.PushMetal(19, MetalStack(world), world.World);

    world.Tick();

    Assert.True(
      b.CellAmount > 0,
      "a sub-deadband difference must still flow, or a canal stalls short of its destination"
    );
  }

  #endregion

  // Fails when an empty step is exempt from the hold: the emptied cell goes dark at once.
  [Fact]
  public void A_canal_cell_that_empties_removes_its_light_once_the_hold_has_passed() {
    var (world, a, _) = Run();
    a.PushMetalRaw(40, Metal, 1000f, world.World);
    byte lit = a.GlowLightLevel;
    Assert.True(lit > 0);
    world.Accessor.ClearReceivedCalls();

    a.DrainMetal(40);
    world.AdvanceHours(GlowHold.Hours / 2);
    world.FireBlockEntityTicks();

    Assert.Equal(lit, a.LitGlow);
    world
      .Accessor.DidNotReceive()
      .RemoveBlockLight(Arg.Any<byte[]>(), Arg.Any<BlockPos>());

    world.AdvanceHours(GlowHold.Hours);
    world.FireBlockEntityTicks();

    Assert.Equal(0, a.GlowLightLevel);
    Assert.Equal(0, a.LitGlow);
    GlowRelightTests.ReceivedRemoval(world.Accessor, lit, a.Pos);
  }

  // Fails when the hold is gone: a cell metal passes through each tick relights on every fill and drain.
  [Fact]
  public void A_canal_cell_filled_and_drained_every_tick_relights_once_and_stays_lit() {
    var (world, a, _) = Run();
    a.PushMetalRaw(40, Metal, 1000f, world.World);
    byte lit = a.LitGlow;
    Assert.True(lit > 0);
    world.Accessor.ClearReceivedCalls();

    for (int tick = 0; tick < 20; tick++) {
      a.DrainMetal(40);
      world.FireBlockEntityTicks();
      a.PushMetalRaw(40, Metal, 1000f, world.World);
    }

    Assert.Equal(lit, a.LitGlow);
    world
      .Accessor.DidNotReceive()
      .ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());
    world
      .Accessor.DidNotReceive()
      .RemoveBlockLight(Arg.Any<byte[]>(), Arg.Any<BlockPos>());
  }

  // Fails when the pending fall is not saved with the entity: a reloaded cell keeps its light for ever, or loses the
  // wait it had served.
  [Fact]
  public void A_canal_cell_reloaded_while_its_fall_is_held_goes_dark_when_the_hold_ends() {
    var (world, a, _) = Run();
    a.PushMetalRaw(40, Metal, 1000f, world.World);
    byte lit = a.LitGlow;
    a.DrainMetal(40);
    var tree = new TreeAttribute();
    a.ToTreeAttributes(tree);
    var reloaded = new BlockEntityMoltenCanal { Pos = a.Pos, Block = a.Block };
    world.Attach(reloaded);
    reloaded.FromTreeAttributes(tree, world.World);
    world.Initialize(reloaded);
    Assert.Equal(lit, reloaded.LitGlow);

    world.AdvanceHours(GlowHold.Hours + 0.01);
    world.FireBlockEntityTicks();

    Assert.Equal(0, reloaded.LitGlow);
  }

  [Fact]
  public void Different_metals_do_not_mix_across_a_connector() {
    var (world, a, b) = Run();
    a.PushMetal(40, MetalStack(world), world.World);

    // The neighbour holds a different metal; the flow pass must not merge them.
    var brass = new Item { Code = new AssetLocation("game:ingot-brass") };
    b.PushMetal(20, new ItemStack(brass, 1), world.World);

    world.Tick();

    Assert.Equal("game:ingot-iron", a.CellMetalType);
    Assert.Equal("game:ingot-brass", b.CellMetalType);
  }

  // Fails when a broken canal cell leaves its light (mutant: the GlowRelight.Clear call of
  // BlockEntityMoltenCanal.OnBlockRemoved removed).
  [Fact]
  public void A_broken_canal_cell_takes_its_light_out() {
    var (world, a, _) = Run();
    a.PushMetalRaw(40, Metal, 1000f, world.World);
    byte lit = a.LitGlow;
    Assert.True(lit > 0);
    world.Accessor.ClearReceivedCalls();

    a.OnBlockRemoved();

    GlowRelightTests.ReceivedRemoval(world.Accessor, lit, a.Pos);
    Assert.Equal(0, a.LitGlow);
  }
}
