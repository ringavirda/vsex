using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A belly helve built, propped and reloaded beside a main turning a large flywheel: the run keeps its energy
/// at every moment the helve's ring cell may rebuild the run, less what the joining cells take by momentum.</summary>
public class BellyHelveRunEnergyTests {
  private static BlockBellyHelve HelveBlock() {
    var block = TestBlocks.Configure(
      new BlockBellyHelve(),
      "iiex:forming-bellyhelve-n",
      1,
      ("type", "bellyhelve"),
      ("orientation", "n")
    );
    DeclaredConstruction.On(block);
    return block;
  }

  private static BlockCastIronShaft ShaftBlock() {
    var block = TestBlocks.Configure(
      new BlockCastIronShaft(),
      "iiex:mpenergy-shaft-main-we",
      703,
      ("type", "shaft"),
      ("size", "main"),
      ("orientation", "we")
    );
    block.SetNetworkTypeForTest("shaft");
    block.ApplyOrientationForTest("we");
    return block;
  }

  private sealed class RingMember : BEBehaviorBellyHelveRing {
    public RingMember(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
      Connectors = [BlockFacing.WEST, BlockFacing.EAST];
    }
  }

  private sealed class LoadedRcc(BlockEntity be) : ExRightClickConstructable(be) {
    public override void Initialize(ICoreAPI api, JsonObject properties) { }
  }

  // The breast wheel: a main cell driving the run up to its free speed.
  private sealed class WheelShaft : BlockEntityCastIronShaft, IMpEnergyProducer {
    public float DriveTorque(float speed) =>
      DriveNm * Math.Max(0f, 1f - speed / FreeRadS);

    public float DriveSlope(float speed) =>
      speed >= FreeRadS ? 0f : -DriveNm / FreeRadS;
  }

  // The large flywheel's inertia on one main cell.
  private sealed class FlywheelShaft
    : BlockEntityCastIronShaft,
      IMpEnergyStorage {
    public float Inertia => IiexValues.FlywheelInertiaLarge;
  }

  // A main cell that keeps what the network writes to it.
  private class RecordingShaft : BlockEntityCastIronShaft, IMpEnergySegment {
    public new float RatingNm => 5000f;

    public List<float> Written { get; } = [];

    public new void StoreReading(MpSegmentReading reading) =>
      Written.Add(reading.TorqueNm);
  }

  // The breast wheel's torque on a flywheel's inertia, so the run holds its speed under the helve's pulses.
  private sealed class SteadyDrive
    : RecordingShaft,
      IMpEnergyProducer,
      IMpEnergyStorage {
    public new float Inertia => IiexValues.FlywheelInertiaLarge;

    public float DriveTorque(float speed) => 1700f;
  }

  // A helve that carries its construction as a behaviour, so a reloaded instance finds its stages as the game's does.
  private sealed class BuiltHelve : BlockEntityBellyHelve {
    public override void Initialize(ICoreAPI api) {
      Built(this);
      base.Initialize(api);
    }
  }

  // Gives a placed helve its construction as a behaviour, all stages paid.
  private static void Built(BlockEntity be) {
    var rcc = new LoadedRcc(be);
    ReflectionHelpers.SetField(rcc, "rcc", Construction(Stages - 1));
    be.Behaviors.Add(rcc);
  }

  private const int Stages = 7;
  private const float DriveNm = 100_000f;
  private const float FreeRadS = 2.3f;
  private const float StepS = 0.2f;

  // About 400 kJ in the large flywheel.
  private const float SpeedRadS = 2.27f;

  private static readonly BlockPos Principal = new(0, 0, 0);
  private static readonly BlockPos Ring = new(0, 1, -2);
  private static readonly BlockPos Wheel = new(-3, 1, -2);
  private static readonly BlockPos Flywheel = new(-2, 1, -2);
  private static readonly BlockPos West = new(-1, 1, -2);
  private static readonly BlockPos East = new(1, 1, -2);
  private static readonly BlockPos FarEast = new(2, 1, -2);

  private static ExRightClickConstruction Construction(int completed) =>
    new() {
      Stages = RccFake.Stages(HelveBlock(), Stages),
      CurrentCompletedStage = completed,
    };

  private static void PlantRcc(BlockEntity be, int completed) {
    var rcc = new ExRightClickConstructable(be);
    ReflectionHelpers.SetField(rcc, "rcc", Construction(completed));
  }

  private sealed record Reading(
    float EnergyJ,
    float SpeedRadS,
    float InertiaKgM2
  );

  // The group holding the flywheel's cell: its stored energy, speed and reflected inertia.
  private static Reading Read(TestWorld world) {
    var store = ((MpShaftNetwork)world.NetworkAt(Flywheel)!).Store;
    int group = store.GroupOf(store.IndexOf(NodeKey.Centre(Flywheel)));
    return new Reading(
      store.StoredEnergy(group),
      store.Speed(group),
      store.ReflectedInertia(group)
    );
  }

  private static void Tick(TestWorld world, int times = 1) {
    for (int i = 0; i < times; i++)
      foreach (
        var net in new[] { Wheel, Ring, FarEast }
          .Select(world.NetworkAt)
          .OfType<MpShaftNetwork>()
          .Distinct()
          .ToList()
      )
        net.OnTick(world.Accessor, StepS, world.Networks);
  }

  // The main from the wheel through the flywheel and the ring cell to two free cells east, with the helve's
  // `completed` stages paid, turning at SpeedRadS. A built helve carries its stages as a behaviour.
  private static (TestWorld World, BlockEntityBellyHelve Helve) Scene(
    int completed
  ) {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    bool built = completed == Stages - 1;
    BlockEntityBellyHelve helve = built
      ? new BuiltHelve()
      : new BlockEntityBellyHelve();
    world.Place(Principal, HelveBlock(), helve);
    var ring = new BlockEntityStructureFiller { Principal = Principal };
    ring.Behaviors.Add(new RingMember(ring) { NetworkSystem = world.Networks });
    world.Place(
      Ring,
      TestBlocks.Configure(new Block(), "iiex:bellyhelvering", 702),
      ring
    );
    world.Place(Wheel, ShaftBlock(), new WheelShaft());
    world.Place(Flywheel, ShaftBlock(), new FlywheelShaft());
    world.Place(West, ShaftBlock(), new BlockEntityCastIronShaft());
    world.Place(East, ShaftBlock(), new BlockEntityCastIronShaft());
    world.Place(FarEast, ShaftBlock(), new BlockEntityCastIronShaft());
    if (!built) {
      world.Initialize(helve);
      PlantRcc(helve, completed);
    }
    foreach (
      BlockPos pos in new[] { Ring, Wheel, Flywheel, West, East, FarEast }
    )
      world.AddNode(pos, "mpshaft");
    if (built)
      world.Initialize(helve);
    Tick(world);
    var net = (MpShaftNetwork)world.NetworkAt(Flywheel)!;
    int node = net.Store.IndexOf(NodeKey.Centre(Flywheel));
    net.Store.Mix(net.Store.GroupOf(node), 1e9f, SpeedRadS);
    Tick(world, 5);
    return (world, helve);
  }

  // Momentum carried into the run after the moment: the energy it keeps, less what the joining cells take.
  private static float KeptJ(Reading before, Reading after) {
    float speed = before.SpeedRadS * before.InertiaKgM2 / after.InertiaKgM2;
    return 0.5f * after.InertiaKgM2 * speed * speed;
  }

  private static string Line(string moment, Reading before, Reading after) =>
    $"{moment}: before {before.EnergyJ / 1000f:0.0} kJ at {before.SpeedRadS:0.000} rad/s "
    + $"({before.InertiaKgM2:0} kg m2), after {after.EnergyJ / 1000f:0.0} kJ at {after.SpeedRadS:0.000} rad/s "
    + $"({after.InertiaKgM2:0} kg m2), kept by momentum {KeptJ(before, after) / 1000f:0.0} kJ";

  // Pays the next stage of a helve at `completed`, as a construction click does: the count moves, then MarkDirty(true).
  private static void PayStage(BlockEntityBellyHelve helve, int completed) {
    PlantRcc(helve, completed + 1);
    helve.MarkDirty(true);
  }

  // Unloads the helve and takes its ring out of the graph, then adds the ring cell's node back before its principal is
  // loaded, as a world load that reaches the ring's filler first; returns the helve's saved tree.
  private static TreeAttribute UnloadToRing(
    TestWorld world,
    BlockEntityBellyHelve helve
  ) {
    var tree = new TreeAttribute();
    helve.ToTreeAttributes(tree);
    world.RemoveNode(Ring);
    world.Unload(Principal);
    world.AddNode(Ring, "mpshaft");
    return tree;
  }

  // Loads the helve's principal from its saved tree.
  private static void LoadPrincipal(TestWorld world, TreeAttribute tree) {
    var fresh = new BuiltHelve();
    world.Place(Principal, HelveBlock(), fresh);
    fresh.FromTreeAttributes(tree, world.World);
    world.Initialize(fresh);
  }

  // The moments a helve's ring cell may rebuild the run: each stage paid (stage k names the stage completed, the ring
  // stage is 2), a prop knocked out on the built helve, a reload of its entity, and a cold load.
  private static readonly string[] MomentNames =
  [
    "stage 1",
    "stage 2",
    "stage 2, the main rebuilt from the flywheel first",
    "stage 3",
    "stage 4",
    "stage 5",
    "stage 6",
    "prop",
    "reload",
    "cold load",
  ];

  public static TheoryData<string> Moments() => [.. MomentNames];

  private static (Reading Before, Reading After) Run(string moment) {
    int stage = moment.StartsWith("stage") ? int.Parse(moment[6..7]) : -1;
    var (world, helve) = Scene(stage >= 0 ? stage - 1 : Stages - 1);
    using (world) {
      TreeAttribute? saved =
        moment == "cold load" ? UnloadToRing(world, helve) : null;
      Reading before = Read(world);
      switch (moment) {
        case "stage 2, the main rebuilt from the flywheel first":
          PlantRcc(helve, 2);
          world.Networks.RebuildFromRoot(world.Accessor, Flywheel, "mpshaft");
          helve.MarkDirty(true);
          break;
        case "prop":
          helve.TogglePropped();
          break;
        case "reload":
          world.Reload(Principal);
          break;
        case "cold load":
          LoadPrincipal(world, saved!);
          break;
        default:
          PayStage(helve, stage - 1);
          break;
      }
      Tick(world);
      return (before, Read(world));
    }
  }

  // Fails when a moment drops the run's energy below what momentum carries into the cells it joins: RebuildFromRoot
  // inheriting from the root's run alone drops the store of the turning main the helve's ring cell joins.
  [Theory]
  [MemberData(nameof(Moments))]
  public void The_run_keeps_its_energy_when_the_helve(string moment) {
    var (before, after) = Run(moment);

    Assert.True(
      before.EnergyJ > 350_000f,
      $"the run was not at speed: {Line(moment, before, after)}"
    );
    Assert.True(
      after.EnergyJ >= 0.98f * KeptJ(before, after),
      Line(moment, before, after)
    );
  }

  // Fails when any moment loses the run's energy; the message carries every moment's reading.
  [Fact]
  public void Every_moment_of_the_helve_keeps_the_runs_energy() {
    var lines = new StringBuilder();
    bool lost = false;
    foreach (string moment in MomentNames) {
      var (before, after) = Run(moment);
      bool kept = after.EnergyJ >= 0.98f * KeptJ(before, after);
      lost |= !kept;
      lines.AppendLine(
        (kept ? "kept " : "LOST ") + Line(moment, before, after)
      );
    }

    Assert.False(lost, "\n" + lines);
  }

  // Fails when MeanLoadTorque gives the pulsing LoadTorque in place of the cam profile's mean, or draws a load propped.
  [Fact]
  public void MeanLoad_IsTheCamMean() {
    var (world, helve) = Scene(Stages - 1);
    helve.TogglePropped();
    Tick(world);
    float speed = Read(world).SpeedRadS;

    float mean = helve.MeanLoadTorque(speed);
    helve.MeanLoadTorque(speed);
    float after = helve.LoadTorque(speed);
    var (twin, twinHelve) = Scene(Stages - 1);
    twinHelve.TogglePropped();
    Tick(twin);
    float untouched = twinHelve.LoadTorque(speed);

    Assert.Equal(1532.7f, mean, 0.1f);
    Assert.Equal(untouched, after);
    helve.TogglePropped();
    Assert.Equal(0f, helve.MeanLoadTorque(speed));
  }

  // Fails when the declared reading torque is the cam mean or the standing figure alone instead of the lift's energy over its arc plus the standing torque, or keeps the lift propped.
  [Fact]
  public void ReadingTorque_IsTheLiftTorqueWhileWorking() {
    var (world, helve) = Scene(Stages - 1);
    helve.TogglePropped();
    Tick(world);

    Assert.Equal(
      BlockEntityBellyHelve.BlowEnergyJ / BlockEntityBellyHelve.LiftArc
        + BlockEntityBellyHelve.StandingTorqueNm,
      helve.ReadingTorqueNm,
      0.1f
    );
    helve.TogglePropped();
    Assert.Equal(BlockEntityBellyHelve.StandingTorqueNm, helve.ReadingTorqueNm);
  }

  // Fails when a cell between the drive and the helve shows its sampled joint torque instead of the declared lift: at 33 rpm the 0.2 s steps alias against the three lifts. Each cell reads the lift, the ring's standing torque and the standing of the cells past it.
  [Theory]
  [InlineData(1f)]
  [InlineData(33f * MathF.Tau / 60f)]
  public void Every_cell_of_the_line_reads_the_declared_lift(float speed) {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    var helve = new BuiltHelve();
    world.Place(Principal, HelveBlock(), helve);
    var ring = new BlockEntityStructureFiller { Principal = Principal };
    ring.Behaviors.Add(new RingMember(ring) { NetworkSystem = world.Networks });
    world.Place(
      Ring,
      TestBlocks.Configure(new Block(), "iiex:bellyhelvering", 702),
      ring
    );
    var cells = new RecordingShaft[]
    {
      new SteadyDrive(),
      new RecordingShaft(),
      new RecordingShaft(),
      new RecordingShaft(),
    };
    var line = new BlockPos[]
    {
      new(-4, 1, -2),
      new(-3, 1, -2),
      new(-2, 1, -2),
      new(-1, 1, -2),
    };
    for (int i = 0; i < cells.Length; i++)
      world.Place(line[i], ShaftBlock(), cells[i]);
    world.Initialize(helve);
    foreach (BlockPos pos in line.Append(Ring))
      world.AddNode(pos, "mpshaft");
    var net = (MpShaftNetwork)world.NetworkAt(Ring)!;
    net.OnTick(world.Accessor, StepS, world.Networks);
    helve.TogglePropped();
    int node = net.Store.IndexOf(NodeKey.Centre(Ring));
    net.Store.Mix(net.Store.GroupOf(node), 1e9f, speed);

    for (int i = 0; i < 100; i++)
      net.OnTick(world.Accessor, StepS, world.Networks);

    float lift =
      BlockEntityBellyHelve.BlowEnergyJ / BlockEntityBellyHelve.LiftArc
      + BlockEntityBellyHelve.StandingTorqueNm;
    float standing = cells[1].StandingNm;
    int[] beyond = [3, 3, 2, 1];
    for (int i = 0; i < cells.Length; i++) {
      float expected = lift + beyond[i] * standing;
      var written = cells[i].Written.Skip(1).ToList();
      Assert.True(
        written.Count > 0,
        $"cell {i}: {cells[i].Written.Count} writes"
      );
      Assert.All(
        written,
        w => Assert.InRange(w, 0.99f * expected, 1.01f * expected)
      );
    }
  }

  private static (int Group, MpShaftStore Store, int Node) RingRun(
    TestWorld world
  ) {
    var store = ((MpShaftNetwork)world.NetworkAt(Ring)!).Store;
    int node = store.IndexOf(NodeKey.Centre(Ring));
    return (store.GroupOf(node), store, node);
  }

  private static void Halt(MpShaftStore store, int node) {
    store.SetJam(node, true);
    store.StopJammed();
    store.SetJam(node, false);
  }

  // Fails when a jump of the phase without a turn of the shaft lands a blow, as a second helve meets one after a load
  // (mutant: the stroke is not noted anew when the angle moves past the turned radians).
  [Theory]
  [InlineData(0f, 0.0, 2.5)]
  [InlineData(SpeedRadS, 0.0, 0.0)]
  [InlineData(0f, 1.0, 1.0)]
  public void A_reloaded_standing_run_takes_the_helve_s_ring_angle_back(
    float speed,
    double stoodAt,
    double expected
  ) {
    var (world, helve) = Scene(Stages - 1);
    var (group, store, node) = RingRun(world);
    Halt(store, node);
    store.SetNodeAngle(node, 2.5);
    helve.AdvanceStroke(0.25f);
    var tree = new TreeAttribute();
    helve.ToTreeAttributes(tree);

    store.SetNodeAngle(node, stoodAt);
    if (speed != 0f)
      store.Mix(group, 1e9f, speed);
    helve.FromTreeAttributes(tree, world.World);
    helve.AdvanceStroke(0.25f);

    Assert.Equal(expected, store.NodeAngle(node), 3);
  }

  // Fails when a helve that loads before its ring cell is on a run drops the saved angle (mutant: the angle is due
  // no more after the first try, or the run's 0 is saved over it).
  [Fact]
  public void The_ring_angle_waits_for_the_run() {
    var (world, helve) = Scene(Stages - 1);
    var (_, store, node) = RingRun(world);
    Halt(store, node);
    store.SetNodeAngle(node, 2.5);
    helve.AdvanceStroke(0.25f);
    var tree = new TreeAttribute();
    helve.ToTreeAttributes(tree);
    foreach (var pos in new[] { Ring, Wheel, Flywheel, West, East, FarEast })
      world.RemoveNode(pos);
    helve.FromTreeAttributes(tree, world.World);
    helve.AdvanceStroke(0.25f);
    var again = new TreeAttribute();
    helve.ToTreeAttributes(again);
    Assert.Equal(2.5, again.GetDouble("helveRunAngle"), 3);

    world.AddNode(Ring, "mpshaft");
    Tick(world);
    var (_, rejoined, joined) = RingRun(world);
    Halt(rejoined, joined);
    helve.AdvanceStroke(0.25f);

    var (_, after, at) = RingRun(world);
    Assert.Equal(2.5, after.NodeAngle(at), 3);
  }

  // Fails when the ring's phase jumping without a turn of the shaft lands a blow, as when another helve's saved angle
  // is restored between two ticks (mutant: the stroke is not noted anew when the angle moves past the turned radians).
  [Fact]
  public void An_angle_the_run_did_not_turn_to_lands_no_blow() {
    var (world, helve) = Scene(Stages - 1);
    var (group, store, node) = RingRun(world);
    helve.TogglePropped();
    Halt(store, node);
    store.SetNodeAngle(node, 0.5);
    helve.AdvanceStroke(0.25f);
    store.Mix(group, 1e9f, SpeedRadS);
    store.SetNodeAngle(node, 1.5);
    Assert.Equal(1.5f, helve.Phase, 3);

    Assert.Equal(0, helve.AdvanceStroke(0.25f));

    int turned = 0;
    for (int i = 0; i < 20; i++) {
      Tick(world);
      turned += helve.AdvanceStroke(StepS);
    }
    Assert.NotEqual(0, turned);
  }
}
