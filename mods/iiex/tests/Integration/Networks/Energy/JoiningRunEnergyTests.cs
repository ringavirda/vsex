using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;
using IronIndustryExpanded.Networks.Energy.Wheels.Flywheels;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A main turning a large flywheel at speed, driven by a large wheel, that a flywheel's axle stage or a breast
/// wheel's pinion stage joins: the run keeps its energy, less what the joining cells take by momentum.</summary>
public class JoiningRunEnergyTests {
  private const float DriveNm = 100_000f;
  private const float FreeRadS = 2.3f;
  private const float SpeedRadS = 2.27f;
  private const float StepS = 0.2f;

  private sealed class WheelShaft : BlockEntityCastIronShaft, IMpEnergyProducer {
    public float DriveTorque(float speed) =>
      DriveNm * Math.Max(0f, 1f - speed / FreeRadS);

    public float DriveSlope(float speed) =>
      speed >= FreeRadS ? 0f : -DriveNm / FreeRadS;
  }

  private sealed class FlywheelShaft
    : BlockEntityCastIronShaft,
      IMpEnergyStorage {
    public float Inertia => IiexValues.FlywheelInertiaLarge;
  }

  private sealed class HubMember : BEBehaviorFlywheelHub {
    public HubMember(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
      Connectors = [BlockFacing.NORTH, BlockFacing.SOUTH];
    }
  }

  private sealed class PortMember : BEBehaviorBreastWheelPort {
    public PortMember(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
      Connectors = [BlockFacing.NORTH];
    }
  }

  private sealed record Reading(
    float EnergyJ,
    float SpeedRadS,
    float InertiaKgM2
  );

  private static BlockCastIronShaft ShaftBlock() {
    var block = TestBlocks.Configure(
      new BlockCastIronShaft(),
      "iiex:mpenergy-shaft-main-ns",
      703,
      ("type", "shaft"),
      ("size", "main"),
      ("orientation", "ns")
    );
    block.SetNetworkTypeForTest("shaft");
    block.ApplyOrientationForTest("ns");
    return block;
  }

  // The construction of a placed wheel with `completed` of its `stages` paid; a wheel that has not been initialized
  // has no animator to carry it.
  private static void PlantRcc(BlockEntity wheel, int completed, int stages) =>
    RccFake.Plant(wheel, completed, stages);

  private static Reading Read(TestWorld world, BlockPos at) {
    var store = ((MpShaftNetwork)world.NetworkAt(at)!).Store;
    int group = store.GroupOf(store.IndexOf(NodeKey.Centre(at)));
    return new Reading(
      store.StoredEnergy(group),
      store.Speed(group),
      store.ReflectedInertia(group)
    );
  }

  private static void Tick(
    TestWorld world,
    IEnumerable<BlockPos> cells,
    int times = 1
  ) {
    for (int i = 0; i < times; i++)
      foreach (
        var net in cells
          .Select(world.NetworkAt)
          .OfType<MpShaftNetwork>()
          .Distinct()
          .ToList()
      )
        net.OnTick(world.Accessor, StepS, world.Networks);
  }

  // Brings the run holding `flywheel` to SpeedRadS, with its wheel's torque holding it there.
  private static void Spin(TestWorld world, BlockPos flywheel, BlockPos[] cells) {
    Tick(world, cells);
    var net = (MpShaftNetwork)world.NetworkAt(flywheel)!;
    int node = net.Store.IndexOf(NodeKey.Centre(flywheel));
    net.Store.Mix(net.Store.GroupOf(node), 1e9f, SpeedRadS);
    Tick(world, cells, 5);
  }

  // Momentum carried into the run after the join: the energy it keeps, less what the joining cells take.
  private static float KeptJ(Reading before, Reading after) {
    float speed = before.SpeedRadS * before.InertiaKgM2 / after.InertiaKgM2;
    return 0.5f * after.InertiaKgM2 * speed * speed;
  }

  private static string Line(Reading before, Reading after) =>
    $"before {before.EnergyJ / 1000f:0.0} kJ at {before.SpeedRadS:0.000} rad/s ({before.InertiaKgM2:0} kg m2), "
    + $"after {after.EnergyJ / 1000f:0.0} kJ at {after.SpeedRadS:0.000} rad/s ({after.InertiaKgM2:0} kg m2), "
    + $"kept by momentum {KeptJ(before, after) / 1000f:0.0} kJ";

  private static void AssertKept(Reading before, Reading after) {
    Assert.True(
      before.EnergyJ > 350_000f,
      $"the run was not at speed: {Line(before, after)}"
    );
    Assert.True(
      after.EnergyJ >= 0.98f * KeptJ(before, after),
      Line(before, after)
    );
  }

  // Fails when RebuildFromRoot inherits from the root's run alone (exlib at f4119c93): the hub is a lone run, so
  // fitting the axle drops the store of the turning shafts it joins.
  [Fact]
  public void The_run_keeps_its_energy_when_a_flywheel_axle_is_fitted() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    var principal = new BlockPos(0, 0, 0);
    var hub = new BlockPos(0, 1, 0);
    var north = new BlockPos(0, 1, -1);
    var south = new BlockPos(0, 1, 1);
    var large = new BlockPos(0, 1, 2);
    var drive = new BlockPos(0, 1, 3);
    BlockPos[] cells = [hub, north, south, large, drive];

    using (world) {
      var wheel = new BlockEntityFlywheel();
      var block = TestBlocks.Configure(
        new BlockFlywheel(),
        "iiex:mpenergy-flywheel-normal-ns",
        1,
        ("type", "flywheel"),
        ("size", "normal"),
        ("orientation", "ns")
      );
      DeclaredConstruction.On(block);
      world.Place(principal, block, wheel);
      var filler = new BlockEntityStructureFiller { Principal = principal };
      filler.Behaviors.Add(new HubMember(filler));
      world.Place(
        hub,
        TestBlocks.Configure(new Block(), "iiex:flywheelhub", 702),
        filler
      );
      world.Place(north, ShaftBlock(), new BlockEntityCastIronShaft());
      world.Place(south, ShaftBlock(), new BlockEntityCastIronShaft());
      world.Place(large, ShaftBlock(), new FlywheelShaft());
      world.Place(drive, ShaftBlock(), new WheelShaft());
      world.Initialize(wheel);
      PlantRcc(wheel, 0, 4);
      foreach (BlockPos pos in cells)
        world.AddNode(pos, "mpshaft");
      Spin(world, large, cells);
      Reading before = Read(world, large);

      PlantRcc(wheel, 1, 4);
      wheel.MarkDirty(true);
      Tick(world, cells);

      Assert.Same(world.NetworkAt(north), world.NetworkAt(large));
      AssertKept(before, Read(world, large));
    }
  }

  // Fails when RebuildFromRoot inherits from the root's run alone (exlib at f4119c93): the port is a lone run, so
  // the pinion stage drops the store of the turning shafts it joins.
  [Fact]
  public void The_run_keeps_its_energy_when_a_breast_wheel_joins() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    var origin = new BlockPos(64, 64, 64);
    BlockPos port = origin.AddCopy(1, 2, -1);
    BlockPos shaft = port.NorthCopy();
    BlockPos large = shaft.NorthCopy();
    BlockPos drive = large.NorthCopy();
    BlockPos[] cells = [port, shaft, large, drive];

    using (world) {
      var wheel = new BlockEntityBreastWheel();
      var block = TestBlocks.Configure(
        new BlockBreastWheel(),
        "iiex:mpenergy-breastwheel-normal-cream-n",
        1,
        ("type", "breastwheel"),
        ("size", "normal"),
        ("brick", "cream"),
        ("side", "n")
      );
      DeclaredConstruction.On(block);
      world.Place(origin, block, wheel);
      var filler = new BlockEntityStructureFiller { Principal = origin };
      filler.Behaviors.Add(new PortMember(filler));
      world.Place(
        port,
        TestBlocks.Configure(new Block(), "iiex:breastwheelport", 702),
        filler
      );
      world.Place(shaft, ShaftBlock(), new BlockEntityCastIronShaft());
      world.Place(large, ShaftBlock(), new FlywheelShaft());
      world.Place(drive, ShaftBlock(), new WheelShaft());
      world.Initialize(wheel);
      PlantRcc(wheel, 10, 13);
      foreach (BlockPos pos in cells)
        world.AddNode(pos, "mpshaft");
      Spin(world, large, cells);
      Reading before = Read(world, large);

      PlantRcc(wheel, 11, 13);
      wheel.MarkDirty(true);
      Tick(world, cells);

      Assert.Same(world.NetworkAt(port), world.NetworkAt(large));
      AssertKept(before, Read(world, large));
    }
  }
}
