using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The mill's rounds on the normal breast wheel through the disengaging coupling, bare and under the normal
/// flywheel.</summary>
public class RollingMillWheelTests {
  private const float RollRadius = 4f;

  // The normal breast wheel's drive law at the port: constant power to one and a half times the rated speed, then
  // falling to nothing at twice it, and nowhere above the torque of buckets two-thirds full.
  private sealed class WheelShaft
    : BlockEntityCastIronShaft,
      IMpEnergyProducer,
      IMpEnergyStorage,
      IMpEnergyConsumer {
    public const float PowerW = 11023f;
    public const float StallNm = 4921f;
    public const float RatedRadS = 2.24f;
    public const float PortInertia = 5874f;
    public const float PortStandingNm = 432f;

    public float DriveTorque(float speed) =>
      speed <= 0f ? StallNm : System.Math.Min(StallNm, WaterTorque(speed));

    private static float WaterTorque(float speed) {
      if (speed <= 1.5f * RatedRadS)
        return PowerW / speed;
      if (speed < 2f * RatedRadS)
        return PowerW
          / (1.5f * RatedRadS)
          * (2f * RatedRadS - speed)
          / (0.5f * RatedRadS);
      return 0f;
    }

    public float DriveSlope(float speed) =>
      speed <= 0f || WaterTorque(speed) >= StallNm ? 0f
      : speed <= 1.5f * RatedRadS ? -PowerW / (speed * speed)
      : speed < 2f * RatedRadS
        ? -PowerW / (1.5f * RatedRadS) / (0.5f * RatedRadS)
      : 0f;

    float IMpEnergyStorage.Inertia => IiexValues.ShaftInertia + PortInertia;

    float IMpEnergyConsumer.LoadTorque(float speed) => 0f;

    float IMpEnergyConsumer.StandingNm => PortStandingNm;
  }

  private sealed class FlywheelShaft(float inertia, float standingNm)
    : BlockEntityCastIronShaft,
      IMpEnergyStorage,
      IMpEnergyConsumer {
    float IMpEnergyStorage.Inertia => IiexValues.ShaftInertia + inertia;

    float IMpEnergyConsumer.LoadTorque(float speed) => 0f;

    float IMpEnergyConsumer.StandingNm => standingNm;
  }

  // Reads the mill's whole load and standing torque on one cell, which the run's nodes otherwise sum to.
  private sealed class MillCell(BlockEntityRollingMill mill)
    : BlockEntityCastIronShaft,
      IMpEnergyConsumer {
    float IMpEnergyConsumer.LoadTorque(float speed) =>
      mill.LoadTorque(speed) * BlockEntityRollingMill.RunNodes;

    float IMpEnergyConsumer.StandingNm =>
      mill.StandingNm * BlockEntityRollingMill.RunNodes;
  }

  private static BlockCastIronShaft ShaftBlock() {
    var block = TestBlocks.Configure(
      new BlockCastIronShaft(),
      "iiex:mpenergy-shaft-main-ns",
      704,
      ("type", "shaft"),
      ("size", "main"),
      ("orientation", "ns")
    );
    block.SetNetworkTypeForTest("shaft");
    block.ApplyOrientationForTest("ns");
    return block;
  }

  private static readonly BlockPos WheelAt = new(0, 1, 0);
  private static readonly BlockPos CouplingAt = new(0, 1, 1);
  private static readonly BlockPos MillCellAt = new(0, 1, 4);

  // Line north to south: wheel, coupling, a bare main cell, a main cell under a flywheel of `flywheel` kg m^2 when it is
  // above 0, and the mill's cell.
  private static (TestWorld World, BlockEntityRollingMill Mill) OnWheel(
    float flywheel
  ) {
    TestLang.Init();
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    world.Log.Expect(EnumLogType.Warning, "Block or Collectible behavior");

    ExBlockDef coupling = BlockDisengagingCoupling.Definitions("iiex").Single();
    ExBlockDef filler = ExDefinitions
      .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
      .Single();
    foreach (var variant in DefinitionCodes.Expand(filler))
      world.DefineBlock(filler, variant);
    Block couplingBlock = null!;
    foreach (var variant in DefinitionCodes.Expand(coupling)) {
      Block defined = world.DefineBlock(coupling, variant);
      if (variant.Code.EndsWith("-disengagingcoupling-n-drawn"))
        couplingBlock = defined;
    }

    world.Accessor.SetBlock(couplingBlock.Id, CouplingAt);
    var couplingBe = (BlockEntityDisengagingCoupling)
      world.GetBlockEntity(CouplingAt)!;

    var mill = new BlockEntityRollingMill();
    world.Place(
      new BlockPos(0, 1, 6),
      TestBlocks.Configure(new Block(), "iiex:millrun", 905),
      mill
    );
    world.Place(WheelAt, ShaftBlock(), new WheelShaft());
    world.Place(
      CouplingAt.AddCopy(0, 0, 1),
      ShaftBlock(),
      new FlywheelShaft(0f, 0f)
    );
    world.Place(
      CouplingAt.AddCopy(0, 0, 2),
      ShaftBlock(),
      flywheel > 0f
        ? new FlywheelShaft(flywheel, IiexValues.FlywheelStandingNormalNm)
        : new FlywheelShaft(0f, 0f)
    );
    world.Place(MillCellAt, ShaftBlock(), new MillCell(mill));
    world.Initialize(couplingBe);
    foreach (
      BlockPos pos in new[]
      {
        WheelAt,
        CouplingAt.AddCopy(0, 0, 1),
        CouplingAt.AddCopy(0, 0, 2),
        MillCellAt,
      }
    )
      world.AddNode(pos, "mpshaft");
    return (world, mill);
  }

  private static float SpeedAt(TestWorld world, BlockPos pos) {
    var store = ((MpShaftNetwork)world.NetworkAt(pos)!).Store;
    return store.Nodes.TryGetValue(NodeKey.Centre(pos), out int node)
      ? store.NodeSpeed(node)
      : 0f;
  }

  private static (float Idle, float Least, bool Done, bool Held) Round(
    float flywheel,
    float width,
    float draft,
    float length,
    float tempC
  ) {
    (TestWorld world, BlockEntityRollingMill mill) = OnWheel(flywheel);
    using (world) {
      var wheelNet = (MpShaftNetwork)world.NetworkAt(WheelAt)!;
      for (int i = 0; i < 3000; i++)
        wheelNet.OnTick(world.Accessor, 0.2f, world.Networks);
      float idle = SpeedAt(world, MillCellAt);

      Assert.True(
        mill.BeginPass(
          draft: draft,
          width: width,
          length: length,
          tempC: tempC,
          rollRadius: RollRadius
        )
      );
      float least = idle;
      for (int i = 0; i < 1200 && mill.IsRolling; i++) {
        for (int step = 0; step < 5; step++)
          wheelNet.OnTick(world.Accessor, 0.05f, world.Networks);
        float speed = SpeedAt(world, MillCellAt);
        mill.AdvancePass(0.25f, speed);
        least = System.MathF.Min(least, speed);
      }
      return (idle, least, !mill.IsRolling, mill.IsRolling && mill.IsStalled);
    }
  }

  // Fails when the flow stress is too low for the pile's broadside round (20 wide, 0.25 draft, 4 long) to slip the bare
  // coupling and stop the run, or so high the normal flywheel cannot carry it.
  [Fact]
  public void A_hot_plate_pile_round_slips_the_bare_coupling_and_runs_on_the_flywheel() {
    var bare = Round(0f, 20f, 0.25f, 4f, 900f);
    var carried = Round(IiexValues.FlywheelInertiaNormal, 20f, 0.25f, 4f, 900f);

    Assert.False(bare.Done);
    Assert.Equal(0f, bare.Least, 2);
    Assert.True(carried.Done);
    Assert.True(
      carried.Least > 0.5f * carried.Idle,
      $"{carried.Least} of {carried.Idle}"
    );
  }

  // Fails when the cold ramp is left at x1, so the merchant bar's last round (2 wide, 0.125 draft, 20 long, 20 C) no
  // longer drags the bare wheel under half its idle.
  [Fact]
  public void A_cold_merchant_bar_last_round_drags_the_bare_wheel_and_runs_on_the_flywheel() {
    var bare = Round(0f, 2f, 0.125f, 20f, 20f);
    var carried = Round(IiexValues.FlywheelInertiaNormal, 2f, 0.125f, 20f, 20f);

    Assert.True(bare.Least < 0.5f * bare.Idle, $"{bare.Least} of {bare.Idle}");
    Assert.True(
      carried.Least > 0.5f * carried.Idle,
      $"{carried.Least} of {carried.Idle}"
    );
  }

  // Fails when the width term leaves the load, so the cold pile (20 wide, 0.25 draft, 20 C, 200 kN*m) rolls on the
  // flywheel.
  [Fact]
  public void A_cold_plate_pile_stops_the_normal_flywheel() {
    var carried = Round(IiexValues.FlywheelInertiaNormal, 20f, 0.25f, 4f, 20f);

    Assert.False(carried.Done);
    Assert.True(carried.Held, "the bite is held in the rolls");
  }
}
