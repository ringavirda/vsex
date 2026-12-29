using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Machines;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The mill's pass clock: its interval, where its <c>dt</c> and speed come from, and the
/// bound on a stalled <c>dt</c>.</summary>
public class RollingMillClockTests {
  private const float RollRadius = 3.7f; // the flat set's rollRadius
  private const int PassTickMs = 250; // BlockEntityRollingMill.PassTickMs

  /// <summary>A mill on a live <c>mpshaft</c> run turning at <paramref name="speed"/>, initialized
  /// through the real placement pipeline.</summary>
  private static (TestWorld World, BlockEntityRollingMill Mill) Mill(
    float speed
  ) {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));

    var block = TestBlocks.Configure(
      new BlockRollingMill(),
      "iiex:forming-rollingmill-n",
      1,
      ("type", "rollingmill"),
      ("orientation", "n")
    );
    block.SetNetworkTypeForTest("rollingmill");
    block.ApplyOrientationForTest("we");

    var pos = new BlockPos(0, 0, 0);
    var mill = new BlockEntityRollingMill();
    world.Place(pos, block, mill);
    // The membership joins the graph here; the mill resolves its own network.
    world.Initialize(mill);

    MpRunSeed.Turn(world, pos, speed);
    return (world, mill);
  }

  // A hot pass long enough that no single clamped tick can finish it.
  private static void Feed(BlockEntityRollingMill mill, float length) =>
    Assert.True(
      mill.BeginPass(
        draft: 0.25f,
        width: 3f,
        length: length,
        tempC: 1100f,
        rollRadius: RollRadius
      )
    );

  #region What the mill publishes

  [Fact]
  public void A_pass_is_what_the_mill_publishes_as_readiness() {
    // Read through the contract, not the class; a bare mill included.
    var mill = new BlockEntityRollingMill();
    Assert.Null(mill.Api);

    Assert.False(ProductionReadiness.IsReady(mill));
    Assert.False(ProductionReadiness.StopsProductionWhenNotReady(mill));

    Assert.True(
      mill.BeginPass(
        draft: 0.25f,
        width: 3f,
        length: 4f,
        tempC: 1100f,
        rollRadius: RollRadius
      )
    );
    Assert.True(ProductionReadiness.IsReady(mill));
  }

  #endregion

  #region The clock itself

  [Fact]
  public void The_mill_draws_its_stock_on_its_own_250_ms_clock() {
    var (world, mill) = Mill(speed: 1f);
    Feed(mill, length: 100f);
    float atRest = mill.Remaining;

    // Movement can only come from a listener registered at 250 ms.
    world.AdvanceBlockEntityTime(PassTickMs - 10);
    Assert.Equal(atRest, mill.Remaining, 4);

    world.AdvanceBlockEntityTime(10);
    Assert.Equal(atRest - RollRadius * PassTickMs / 1000f, mill.Remaining, 4);
  }

  [Fact]
  public void The_clock_draws_the_stock_at_the_speed_the_run_settled_at() {
    // Same elapsed time, twice the shaft speed, twice the travel: the tick reads the live network.
    var (slowWorld, slow) = Mill(speed: 1f);
    var (fastWorld, fast) = Mill(speed: 2f);
    Feed(slow, length: 100f);
    Feed(fast, length: 100f);

    slowWorld.AdvanceBlockEntityTime(1000);
    fastWorld.AdvanceBlockEntityTime(1000);

    Assert.Equal(100f - RollRadius * 1f, slow.Remaining, 3);
    Assert.Equal(100f - RollRadius * 2f, fast.Remaining, 3);
  }

  [Fact]
  public void An_empty_stand_keeps_its_clock_and_draws_the_next_piece() {
    // Nothing else watches the rolls; the mill must keep its own tick when empty.
    var (world, mill) = Mill(speed: 1f);
    world.AdvanceBlockEntityTime(4000); // sixteen ticks with nothing under the rolls
    Assert.False(mill.IsRolling);

    Feed(mill, length: 100f);
    world.AdvanceBlockEntityTime(PassTickMs);

    Assert.Equal(100f - RollRadius * PassTickMs / 1000f, mill.Remaining, 4);
  }

  #endregion

  #region The bound on a stalled server's dt

  [Fact]
  public void A_stalled_server_cannot_push_a_whole_piece_through_the_rolls() {
    // A stalled server hands its listeners one dt covering the whole stall.
    var (world, mill) = Mill(speed: 1f);
    Feed(mill, length: 20f);

    world.FireBlockEntityTicks(dt: 20f);

    Assert.True(
      mill.IsRolling,
      "the pass must not have been finished by one tick"
    );
    Assert.Empty(world.Drops);
    Assert.Equal(20f - RollRadius * 0.5f, mill.Remaining, 4);
  }

  [Fact]
  public void A_stalled_server_cannot_chill_the_piece_in_the_rolls_in_one_step() {
    // Cooling is exponential in dt; an unbounded step must not chill the piece in one step.
    var (world, mill) = Mill(speed: 1f);
    Feed(mill, length: 100f);

    world.FireBlockEntityTicks(dt: 3600f); // an hour of stall in a single tick

    Assert.False(
      mill.IsStalled,
      "the piece must not have gone cold in one step"
    );
    Assert.Equal(100f - RollRadius * 0.5f, mill.Remaining, 4);
  }

  #endregion
}
