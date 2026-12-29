using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The "mpshaft" run end to end, with the real mill block entity on a real network: pass load,
/// standing torque, hard stall, and flywheel-carried torque.</summary>
public class RollingMillLoadTests {
  // A prime mover with a falling torque curve: Stall at rest, nothing at Free (rad/s).
  private sealed class DriveNode(float stall, float free)
    : BlockEntity,
      IMpEnergyProducer {
    public float Stall { get; set; } = stall;

    public float DriveTorque(float speed) =>
      speed >= free ? 0f : Stall * (1f - speed / free);

    public float DriveSlope(float speed) => speed >= free ? 0f : -Stall / free;
  }

  private const float RollRadius = 3.7f; // the flat set's rollRadius
  private const float WheelFree = 1.5f;

  // A plain storage node stands in for the real flywheel block entity.
  private sealed class FlywheelNode : BlockEntity, IMpEnergyStorage {
    public float Inertia { get; init; }
  }

  private const float NormalWheel = 10_300f; // IiexValues.FlywheelInertiaNormal
  private const float LargeWheel = 155_300f; // IiexValues.FlywheelInertiaLarge

  // The fixture drive: a linear torque curve from 20 kN*m at stall down to zero at WheelFree.
  private const float Wheel = 20_000f;

  private static (
    TestWorld World,
    MpShaftNetwork Net,
    BlockEntityRollingMill Mill,
    DriveNode Drive
  ) Run(
    float inertia = NormalWheel,
    float stall = Wheel,
    float free = WheelFree
  ) {
    var world = new TestWorld();
    var net = new MpShaftNetwork(world.Networks);

    var drive = new DriveNode(stall, free);
    var mill = new BlockEntityRollingMill();

    var millPos = new BlockPos(4, 0, 0);
    var cells = new (BlockPos Pos, BlockEntity? Be)[]
    {
      (new BlockPos(0, 0, 0), new FlywheelNode { Inertia = inertia }),
      (new BlockPos(1, 0, 0), drive),
      (new BlockPos(2, 0, 0), null),
      (new BlockPos(3, 0, 0), null),
      (millPos, mill),
      (new BlockPos(5, 0, 0), null),
      (new BlockPos(6, 0, 0), null),
    };
    int id = 900;
    int group = net.Store.AddGroup();
    foreach (var (pos, be) in cells) {
      if (be is null)
        world.PlaceFiller(pos, principal: millPos);
      else
        world.Place(
          pos,
          TestBlocks.Configure(new Block(), $"iiex:millrun{id}", id),
          be
        );
      net.Nodes.Add(pos);
      net.NodeKeys.Add(NodeKey.Centre(pos));
      net.Store.AddNode(NodeKey.Centre(pos), group, 10f, 0f);
      id++;
    }
    return (world, net, mill, drive);
  }

  // Seconds of the run, stepped at the network's 200 ms.
  private static void Spin(MpShaftNetwork net, TestWorld world, int seconds) {
    for (int i = 0; i < seconds * 5; i++)
      net.OnTick(world.Accessor, 0.2f, world.Networks);
  }

  /// <summary>Spins the line up to its unloaded steady state and returns that speed.</summary>
  private static float Charge(MpShaftNetwork net, TestWorld world) {
    Spin(net, world, 600);
    return net.Speed;
  }

  /// <summary>Runs the line and the pass together, the way the mill's own tick listener does in game.
  /// Returns whether the pass cleared the rolls.</summary>
  private static bool Work(
    MpShaftNetwork net,
    TestWorld world,
    BlockEntityRollingMill mill,
    int seconds
  ) {
    for (int i = 0; i < seconds; i++) {
      Spin(net, world, 1);
      if (mill.AdvancePass(1f, net.Speed))
        return true;
    }
    return false;
  }

  // A drive that cannot hold a working stand: 330 N*m against 2,775 load and 32.5 standing.
  private const float WeakDrive = 330f;

  // The pass, one bar's ordinary round at rolling heat: the reference pass, 3 wide at a 0.25 draft.
  private static bool HotPass(
    BlockEntityRollingMill mill,
    float length = 40f
  ) =>
    mill.BeginPass(
      draft: RollingPass.ReferenceDraft,
      width: RollingPass.ReferenceWidth,
      length: length,
      tempC: 1100f,
      rollRadius: RollRadius
    );

  private static float ReferenceTorque =>
    RollingPass.ReferenceTorque(IiexValues.RollingHotFlowStress, RollRadius);

  // Torque the rest of the run can still deliver to the drive's own cell.
  private static float Headroom(MpShaftNetwork net) =>
    net.Read(NodeKey.Centre(new BlockPos(1, 0, 0))).AvailableTorqueNm;

  [Fact]
  public void A_pass_is_demand_the_run_can_actually_see() {
    // A pass in the rolls takes exactly the stand's load off the drive's headroom; cancelling it gives it back.
    var (world, net, mill, _) = Run(stall: Wheel, free: float.MaxValue);
    Spin(net, world, 1);
    float idle = Headroom(net);

    Assert.True(HotPass(mill));
    Spin(net, world, 1);
    Assert.Equal(ReferenceTorque, idle - Headroom(net), 1);

    mill.CancelPass();
    Spin(net, world, 1);
    Assert.Equal(idle, Headroom(net), 1);
  }

  // Fails when the mill's load is the lumped 0.34 of the simple network, or its standing torque is left off the run.
  [Fact]
  public void Mill_cold_pass_and_standing_load_the_run_once() {
    const float main = 17_000f;
    var (world, net, mill, _) = Run(stall: main, free: float.MaxValue);
    Assert.True(HotPass(mill, length: 4000f));
    ReflectionHelpers.SetField(mill, "_tempC", 400f);

    Spin(net, world, 1);

    float cold = RollingPass.FlowStress(
      400f,
      IiexValues.RollingTempC,
      IiexValues.RollingColdStressMultiplier,
      IiexValues.RollingColdSpanC
    );
    Assert.Equal(
      ReferenceTorque * cold + IiexValues.RollingStandingNm,
      main - Headroom(net),
      1
    );
  }

  // Fails when each of the mill's four run nodes reads the whole load and standing torque.
  [Fact]
  public void Mill_on_its_footprint_loads_the_run_once() {
    var (world, net, mill, _) = Run(stall: Wheel, free: float.MaxValue);
    Spin(net, world, 1);
    float idle = Headroom(net);

    Assert.True(HotPass(mill));
    Spin(net, world, 1);

    Assert.Equal(Wheel - IiexValues.RollingStandingNm, idle, 1);
    Assert.Equal(ReferenceTorque, idle - Headroom(net), 1);
  }

  [Fact]
  public void One_water_wheel_carries_a_hot_pass_indefinitely() {
    var (world, net, mill, _) = Run();
    float free = Charge(net, world);
    Assert.True(free > 0f);

    Assert.True(HotPass(mill, length: 4000f));
    Spin(net, world, 100);

    // The 20 kN*m wheel keeps turning under the 2.8 kN*m the pass and the mill's standing ask.
    Assert.True(net.Speed > 0.5f * free, $"{net.Speed} of {free} rad/s");
  }

  [Fact]
  public void A_run_either_carries_the_pass_or_is_wound_to_a_hard_stall() {
    // No intermediate equilibrium: a drive that cannot beat load plus friction winds the shaft down.
    var (world, net, mill, _) = Run(stall: WeakDrive);
    Charge(net, world);

    Assert.True(HotPass(mill, length: 400f));
    Spin(net, world, 400);

    Assert.Equal(0f, net.Speed, 3);
  }

  [Fact]
  public void A_big_flywheel_carries_a_pass_that_stalls_a_small_one() {
    // Both lines are charged, then lose their drive outright; only stored inertia remains.
    var (smallWorld, smallNet, smallMill, smallDrive) = Run(
      inertia: NormalWheel
    );
    var (largeWorld, largeNet, largeMill, largeDrive) = Run(
      inertia: LargeWheel
    );
    Charge(smallNet, smallWorld);
    Charge(largeNet, largeWorld);
    smallDrive.Stall = 0f;
    largeDrive.Stall = 0f;

    Assert.True(HotPass(smallMill, length: 150f));
    Assert.True(HotPass(largeMill, length: 150f));

    Assert.False(
      Work(smallNet, smallWorld, smallMill, 200),
      "the small wheel should bog down"
    );
    Assert.True(
      Work(largeNet, largeWorld, largeMill, 200),
      "the large wheel should carry it through"
    );
  }

  [Fact]
  public void A_cold_pass_too_wide_for_the_wheel_stalls_the_run() {
    // 9 wide at 20 C draws 83 kN*m against the wheel's 20 stall torque, and 100 kg*m^2 of flywheel does not carry it.
    var (world, net, mill, _) = Run(inertia: 100f);
    Assert.True(Charge(net, world) > 0f, "the line spins unloaded");

    Assert.True(
      mill.BeginPass(
        draft: 0.25f,
        width: 9f,
        length: 40f,
        tempC: 20f,
        rollRadius: RollRadius
      )
    );
    Assert.False(Work(net, world, mill, 100));

    Assert.True(mill.IsRolling, "the pass is jammed, not lost");
    Assert.True(mill.IsStalled);
    Assert.True(mill.Remaining > 0f);
    Assert.Equal(0f, net.Speed, 2);
  }

  [Fact]
  public void A_cold_bar_rolls_slower_than_a_hot_one_on_the_fixture_drive() {
    var (hotWorld, hotNet, hotMill, _) = Run();
    Charge(hotNet, hotWorld);
    Assert.True(HotPass(hotMill, length: 4000f));
    Spin(hotNet, hotWorld, 5);
    float hotSpeed = hotNet.Speed;

    var (world, net, mill, _) = Run();
    Charge(net, world);
    Assert.True(
      mill.BeginPass(
        draft: 0.125f,
        width: 2f,
        length: 40f,
        tempC: 20f,
        rollRadius: RollRadius
      )
    );
    Spin(net, world, 5);
    float coldSpeed = net.Speed;

    Assert.True(coldSpeed > 0f);
    Assert.True(
      coldSpeed < 0.8f * hotSpeed,
      $"cold {coldSpeed} rad/s against hot {hotSpeed}"
    );
    Assert.True(Work(net, world, mill, 200), "the cold bar completes");
  }

  [Fact]
  public void A_stalled_line_leaves_the_piece_stuck_mid_bite_and_resumes_on_more_power() {
    var (world, net, mill, drive) = Run(inertia: NormalWheel / 4f);
    Charge(net, world);
    drive.Stall = 0f; // the drive drops out with a charged wheel and a piece to draw
    Assert.True(HotPass(mill, length: 200f));
    Work(net, world, mill, 30); // stalls on torque well inside the heat window

    float stuckAt = mill.Remaining;
    Assert.True(mill.IsRolling, "the pass is jammed, not lost");
    mill.AdvancePass(1f, net.Speed);
    Assert.Equal(stuckAt, mill.Remaining, 4);
    Assert.True(mill.IsStalled);

    // More drive torque and the same piece moves again, from where it jammed.
    drive.Stall = Wheel;
    Spin(net, world, 20);
    mill.AdvancePass(1f, net.Speed);
    Assert.True(mill.Remaining < stuckAt);
    Assert.False(mill.IsStalled);
  }

  [Fact]
  public void The_line_recovers_its_speed_once_the_stock_clears_the_rolls() {
    var (world, net, mill, _) = Run(stall: WeakDrive);
    float free = Charge(net, world);

    Assert.True(HotPass(mill, length: 400f));
    Spin(net, world, 100);
    Assert.True(net.Speed < free);

    mill.CancelPass();
    Charge(net, world);
    Assert.Equal(free, net.Speed, 3);
  }

  [Fact]
  public void A_stopped_run_cannot_draw_the_stock_through_at_all() {
    // With no drive the shaft never turns and the bite never advances: AdvancePass multiplies by omega.
    var (world, net, mill, _) = Run(stall: 0f);
    Spin(net, world, 20);
    Assert.Equal(0f, net.Speed, 4);

    Assert.True(HotPass(mill, length: 4f));
    float before = mill.Remaining;
    Assert.False(Work(net, world, mill, 20));

    Assert.Equal(before, mill.Remaining, 4);
    Assert.True(mill.IsStalled);
  }

  [Fact]
  public void A_jam_is_self_worsening_because_the_stuck_piece_keeps_cooling() {
    // The piece cools whether or not it is moving: a stall compounds.
    var (world, net, mill, _) = Run(stall: 0f);
    Assert.True(HotPass(mill, length: 4f));
    float atEntry = mill.LoadTorque(1f);

    Work(net, world, mill, 60); // jammed in a dead mill for a minute

    Assert.True(
      mill.LoadTorque(1f) > atEntry,
      "a piece stuck in the rolls should stiffen as it loses heat"
    );
  }

  [Fact]
  public void Stock_left_on_a_dead_line_goes_cold_and_rolls_on_when_the_run_returns() {
    // A piece survives a normal spin-up; charging the line first is a convenience, not a requirement.
    var (world, net, mill, drive) = Run(stall: 0f);
    Assert.True(
      mill.BeginPass(
        draft: 0.125f,
        width: 2f,
        length: 4f,
        tempC: 1100f,
        rollRadius: RollRadius
      )
    );

    Work(net, world, mill, 400); // a long wait on a dead line
    Assert.True(
      (float)ReflectionHelpers.GetField(mill, "_tempC")!
        < IiexValues.RollingTempC,
      "the piece has gone cold on the dead line"
    );
    drive.Stall = Wheel; // then ample drive torque
    Spin(net, world, 50);

    Assert.True(
      Work(net, world, mill, 100),
      "a cold piece rolls on once the run is back"
    );
    Assert.False(mill.IsRolling);
  }
}
