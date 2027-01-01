using ExpandedLib;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using PipesAndPowerExpanded.BlockNetworkPipe.BlockEntities;
using PipesAndPowerExpanded.BlockNetworkPipe.Blocks;
using PipesAndPowerExpanded.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace PipesAndPowerExpanded.Tests;

/// <summary>
/// The pressure-relief valve's player-set gate: stepping it up/down is clamped to
/// [<see cref="BlockEntityPressureValve.MinGatePressure"/>, the valve's material rating], reports
/// whether it actually moved, and the setting persists across a save/reload (defaulting to 1 atm for
/// valves saved before the gate was configurable).
/// </summary>
public class PressureValveBeTests {
  private static BlockPressureValve ValveBlock(
    string material = "iron",
    string orientation = "ns"
  ) {
    var block = TestBlocks.Configure(
      new BlockPressureValve(),
      $"ppex:pressurevalve-{material}-{orientation}",
      orientation == "ns" ? 40 : 41,
      ("material", material),
      ("type", "pressurevalve"),
      ("orientation", orientation)
    );
    ReflectionHelpers.SetProperty(block, "Type", "pressurevalve");
    ReflectionHelpers.SetProperty(block, "Orientation", orientation);
    return block;
  }

  private static BlockEntityPressureValve Valve(string material = "iron") {
    var world = new TestWorld();
    var be = new BlockEntityPressureValve {
      Pos = new BlockPos(0, 0, 0),
      Block = ValveBlock(material),
    };
    world.Attach(be);
    return be;
  }

  #region Rating

  [Fact]
  public void MaxGatePressure_is_one_step_under_the_burst() {
    var be = Valve("iron");
    Assert.Equal(
      ((BlockPressureValve)be.Block).BurstPressure - 0.25f,
      be.MaxGatePressure
    );
  }

  [Fact]
  public void Steel_valve_has_a_higher_ceiling_than_iron() {
    Assert.True(Valve("steel").MaxGatePressure > Valve("iron").MaxGatePressure);
  }

  #endregion

  #region Adjusting the gate

  [Fact]
  public void Increase_raises_the_gate_by_one_step() {
    var be = Valve();
    float before = be.GatePressure;

    Assert.True(be.AdjustGatePressure(increase: true));
    Assert.Equal(
      before + BlockEntityPressureValve.GatePressureStep,
      be.GatePressure,
      3
    );
  }

  [Fact]
  public void Decrease_lowers_the_gate_by_one_step() {
    var be = Valve();
    be.AdjustGatePressure(increase: true);
    float before = be.GatePressure;

    Assert.True(be.AdjustGatePressure(increase: false));
    Assert.Equal(
      before - BlockEntityPressureValve.GatePressureStep,
      be.GatePressure,
      3
    );
  }

  [Fact]
  public void Raising_clamps_at_the_material_ceiling_and_then_reports_no_change() {
    var be = Valve("iron");

    // Step up until it pins at the ceiling.
    for (int i = 0; i < 100 && be.AdjustGatePressure(true); i++) { }

    Assert.Equal(be.MaxGatePressure, be.GatePressure, 3);
    Assert.False(be.AdjustGatePressure(true)); // already at the rail
  }

  [Fact]
  public void Lowering_clamps_at_the_floor_and_then_reports_no_change() {
    var be = Valve();

    for (int i = 0; i < 100 && be.AdjustGatePressure(false); i++) { }

    Assert.Equal(BlockEntityPressureValve.MinGatePressure, be.GatePressure, 3);
    Assert.False(be.AdjustGatePressure(false));
  }

  // Fails when the gate steps by 0.25 below the outside air, or a gate saved there is moved by a load.
  [Theory]
  [InlineData(1f, false, 0f)]
  [InlineData(0f, true, 1f)]
  [InlineData(0.5f, true, 1f)]
  [InlineData(0.5f, false, 0f)]
  [InlineData(1.1f, false, 1f)]
  public void Below_the_outside_air_the_gate_has_one_step(
    float saved,
    bool raise,
    float then
  ) {
    var be = Loaded(saved);
    Assert.Equal(saved, be.GatePressure, 3);

    Assert.True(be.AdjustGatePressure(raise));

    Assert.Equal(then, be.GatePressure, 3);
  }

  // Fails when a gate saved at the burst is moved by a load, or can be raised, or steps down to anything but the highest step.
  [Fact]
  public void A_gate_saved_at_the_burst_stays_until_it_is_lowered() {
    float burst = ((BlockPressureValve)Valve().Block).BurstPressure;
    var be = Loaded(burst);
    Assert.Equal(burst, be.GatePressure, 3);

    Assert.False(be.AdjustGatePressure(true));
    Assert.Equal(burst, be.GatePressure, 3);
    Assert.True(be.AdjustGatePressure(false));
    Assert.Equal(burst - 0.25f, be.GatePressure, 3);
  }

  // Fails when a gate under the outside air reads as a figure, or one at it reads as open.
  [Theory]
  [InlineData(0f, true)]
  [InlineData(0.5f, true)]
  [InlineData(1f, false)]
  public void A_gate_below_the_outside_air_reads_open(float gate, bool open) =>
    Assert.Equal(
      open,
      Readout(Loaded(gate)).Contains("ppex:gaspressurevalve-info-open")
    );

  private static string Readout(BlockEntityPressureValve valve) {
    var dsc = new System.Text.StringBuilder();
    valve.GetBlockInfo(null!, dsc);
    return dsc.ToString();
  }

  /// <summary>An iron valve loaded and started from a save that holds <paramref name="gate"/> atm abs.</summary>
  private static BlockEntityPressureValve Loaded(float gate) {
    var world = new TestWorld();
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    var be = new BlockEntityPressureValve();
    world.Place(new BlockPos(0, 0, 0), ValveBlock(), be);
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    tree.SetFloat("gatePressure", gate);
    be.FromTreeAttributes(tree, world.World);
    world.Initialize(be);
    return be;
  }

  #endregion

  #region Persistence

  [Fact]
  public void Gate_pressure_round_trips_through_the_tree() {
    var src = Valve();
    src.AdjustGatePressure(true);
    src.AdjustGatePressure(true); // 1 -> 1.5
    float expected = src.GatePressure;

    var tree = new TreeAttribute();
    src.ToTreeAttributes(tree);

    var world = new TestWorld();
    var restored = new BlockEntityPressureValve {
      Pos = new BlockPos(0, 0, 0),
      Block = ValveBlock(),
    };
    world.Attach(restored);
    restored.FromTreeAttributes(tree, world.World);

    Assert.Equal(expected, restored.GatePressure, 3);
  }

  [Fact]
  public void A_save_without_a_gate_value_defaults_to_one_atm() {
    var world = new TestWorld();
    var be = new BlockEntityPressureValve {
      Pos = new BlockPos(0, 0, 0),
      Block = ValveBlock(),
    };
    world.Attach(be);

    // A tree with the base pipe keys but no "gatePressure" (a pre-feature save).
    var tree = new TreeAttribute();
    tree.SetString("networkType", "pipe");
    tree.SetString("orientation", "ns");
    tree.SetString("possibleOrientations", "[]");
    be.FromTreeAttributes(tree, world.World);

    Assert.Equal(1f, be.GatePressure, 3);
  }

  #endregion

  #region Overflow venting (network-backed)

  /// <summary>
  /// A valve at (0,0,1) facing "ns": its input face (north) butts against a sealed 2-cell pipe run
  /// at (0,0,0)/(0,0,-1) (capped by rock to the north and by the valve block to the south), and its
  /// output face (south) is open air - so any overflow vents to atmosphere. Returns the live input
  /// network so the test can pressurise it.
  /// </summary>
  private static (
    TestWorld world,
    BlockEntityPressureValve valve,
    PipeNetwork inNet
  ) VentRig() {
    var world = new TestWorld();
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));

    var pipe = PipeTestWorld.MakePipe(orientation: "ns");
    world.Place(new BlockPos(0, 0, -1), pipe);
    world.Place(new BlockPos(0, 0, 0), pipe);

    var valveBlock = ValveBlock();
    var valve = new BlockEntityPressureValve {
      Pos = new BlockPos(0, 0, 1),
      Block = valveBlock,
    };
    world.Place(valve.Pos, valveBlock); // caps the run's south end (non-air)
    world.Attach(valve);
    ReflectionHelpers.SetProperty(
      valve,
      nameof(valve.NetworkSystem),
      world.Networks
    );

    var rock = TestBlocks.Configure(new Block(), "game:rock", 99);
    world.Place(new BlockPos(0, 0, -2), rock); // caps the north end

    world.AddNode(new BlockPos(0, 0, -1), "pipe");
    world.AddNode(new BlockPos(0, 0, 0), "pipe");

    var inNet = (PipeNetwork)world.NetworkAt(new BlockPos(0, 0, 0))!;
    return (world, valve, inNet);
  }

  private static float Tick(BlockEntityPressureValve valve) =>
    (float)ReflectionHelpers.GetField(valve, "_lastVentVolume")!;

  private static void RunTick(BlockEntityPressureValve valve) =>
    ReflectionHelpers.Invoke(valve, "OnTick", 1f);

  [Theory]
  [InlineData("Air", "Steam", false)]
  [InlineData("Steam", "Steam", true)]
  [InlineData("Air", "Air", true)]
  [InlineData("Steam", "Air", true)]
  public void Only_a_run_that_holds_steam_takes_no_air(
    string from,
    string into,
    bool passes
  ) {
    var (world, valve, _) = VentRig();
    var inNet = PipeTestWorld.LooseNet(world.Networks, 4);
    var outNet = PipeTestWorld.LooseNet(world.Networks, 4);
    inNet.TryProduceGas(
      240f,
      20f,
      from,
      world.Accessor,
      maxOutputPressure: 20f
    );
    outNet.TryProduceGas(10f, 20f, into, world.Accessor);
    inNet.Settle();
    outNet.Settle();

    float moved = (float)
      ReflectionHelpers.Invoke(
        valve,
        "OverflowGas",
        inNet,
        outNet,
        BlockFacing.NORTH
      )!;

    Assert.Equal(passes, moved > 0f);
    Assert.Equal(240f - moved, inNet.State!.Volume, 2);
    Assert.Equal(10f + moved, outNet.State!.Volume, 2);
  }

  [Fact]
  public void Above_the_gate_an_open_face_vents_gas_to_atmosphere() {
    var (world, valve, inNet) = VentRig();

    // MaxVolume = 2 pipes * 30 L = 60; gate is 1 atm, so >60 L is overflow.
    inNet.TryProduceGas(
      120f,
      150f,
      "Steam",
      world.Accessor,
      maxOutputPressure: 10f
    );
    inNet.OnTick(world.Accessor, 1f, world.Networks);
    float before = inNet.State!.Volume;

    RunTick(valve);

    Assert.True(Tick(valve) > 0f); // something vented
    Assert.True(inNet.State!.Volume < before); // drawn out of the run
  }

  // Fails when what the valve vents, or its name, is left out of what the server sends, or stays after the venting ends.
  [Theory]
  [InlineData("Steam")]
  [InlineData("Water")]
  public void What_the_valve_vents_reaches_the_player(string medium) {
    var (world, valve, inNet) = VentRig();
    if (medium == "Water") {
      inNet.TryProduceLiquid(50f, 20f, 1f, world.Accessor);
      Gate(valve, 0f);
    } else {
      inNet.TryProduceGas(
        120f,
        150f,
        medium,
        world.Accessor,
        maxOutputPressure: 10f
      );
      inNet.OnTick(world.Accessor, 1f, world.Networks);
    }
    RunTick(valve);
    Assert.True(Tick(valve) > 0f);

    var seen = Valve();
    Send(valve, seen, world);
    string line = Assert.Single(
      Readout(seen).Split('\n'),
      l => l.Contains("ppex:gaspressurevalve-info-overflow")
    );
    Assert.Equal(Tick(valve), Tick(seen), 3);
    Assert.Equal(medium, ReflectionHelpers.GetField(seen, "_lastVentMedium"));

    inNet.State!.Volume = 0f;
    inNet.Settle();
    RunTick(valve);
    Send(valve, seen, world);
    Assert.DoesNotContain("info-overflow", Readout(seen));
  }

  private static void Send(
    BlockEntityPressureValve server,
    BlockEntityPressureValve client,
    TestWorld world
  ) {
    var tree = new TreeAttribute();
    server.ToTreeAttributes(tree);
    client.FromTreeAttributes(tree, world.World);
  }

  [Fact]
  public void At_or_below_the_gate_nothing_vents() {
    var (world, valve, inNet) = VentRig();

    // 30 L is below the 60 L gate allowance, so the valve stays shut.
    inNet.TryProduceGas(
      30f,
      150f,
      "Steam",
      world.Accessor,
      maxOutputPressure: 10f
    );
    inNet.OnTick(world.Accessor, 1f, world.Networks);

    RunTick(valve);

    Assert.Equal(0f, Tick(valve), 3);
  }

  #endregion

  #region Water relief

  // Fails when a valve keeps holding its line down once the line no longer tops its gate (the
  // release at the head of BlockEntityPressureValve.OnTick): the line would still read 0.5 atm.
  [Fact]
  public void A_relief_turned_up_past_its_line_lets_the_line_go_to_its_fill() {
    var (world, valve, inNet) = VentRig();
    world.Place(valve.Pos, valve.Block, valve);
    inNet.TryProduceLiquid(50f, 20f, 1f, world.Accessor);
    Gate(valve, 0.5f);
    RunTick(valve);
    Assert.Equal(0.5f, WaterLine.Pressure(inNet), 3);

    while (valve.GatePressure < 1f - 0.001f && valve.AdjustGatePressure(true)) { }
    RunTick(valve);

    Assert.Equal(
      inNet.State!.Volume / (inNet.Nodes.Count * ExlibValues.LitresPerPipe),
      WaterLine.Pressure(inNet),
      3
    );
  }

  /// <summary>
  /// <see cref="VentRig"/> with the rock at its north end swapped for a second valve, input south,
  /// both outputs open; the run brim-full and fed at 2 atm by a machine off the line.
  /// </summary>
  private static (
    TestWorld World,
    BlockEntityPressureValve South,
    BlockEntityPressureValve North,
    PipeNetwork Line
  ) TwoValveRig() {
    var (world, south, line) = VentRig();
    world.Place(south.Pos, south.Block, south);
    var north = new BlockEntityPressureValve();
    world.Place(new BlockPos(0, 0, -2), ValveBlock(orientation: "sn"), north);
    world.Attach(north);
    ReflectionHelpers.SetProperty(
      north,
      nameof(north.NetworkSystem),
      world.Networks
    );
    return (world, south, north, line);
  }

  /// <summary>A machine off the line that brims <paramref name="line"/> and feeds it at
  /// <paramref name="head"/> atm.</summary>
  private static BlockEntity Feeder(
    TestWorld world,
    PipeNetwork line,
    float head
  ) {
    var feeder = new BlockEntityPressureValve();
    world.Place(new BlockPos(5, 0, 5), ValveBlock(), feeder);
    world.Attach(feeder);
    Brim(world, line, feeder, head);
    return feeder;
  }

  private static void Brim(
    TestWorld world,
    PipeNetwork line,
    BlockEntity feeder,
    float head
  ) {
    line.TryProduceLiquid(
      line.Nodes.Count * ExlibValues.LitresPerPipe,
      20f,
      head,
      world.Accessor
    );
    WaterLine.Hold(feeder, line, head);
  }

  // A gate under 1 atm abs, which no step reaches, stands as an older save left it.
  private static void Gate(BlockEntityPressureValve valve, float gate) {
    if (gate < 1f) {
      ReflectionHelpers.SetField(valve, "_gatePressure", gate);
      return;
    }
    while (
      valve.GatePressure > gate + 0.001f && valve.AdjustGatePressure(false)
    ) { }
    while (valve.GatePressure < gate - 0.001f && valve.AdjustGatePressure(true)) { }
  }

  // Fails when a valve opens on the line's head and not its held pressure (WaterLine.Pressure in
  // BlockEntityPressureValve.OverflowLiquid): the 1.5 atm valve would spill beside the 0.5.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Of_two_reliefs_on_one_line_only_the_lower_gate_spills(
    bool lowFirst
  ) {
    var (world, low, high, line) = TwoValveRig();
    Gate(low, 0.5f);
    Gate(high, 1.5f);
    BlockEntity feeder = Feeder(world, line, 2f);

    for (int second = 0; second < 4; second++) {
      Brim(world, line, feeder, 2f);
      RunTick(lowFirst ? low : high);
      RunTick(lowFirst ? high : low);
    }

    Assert.True(Tick(low) > 0f, "the 0.5 atm valve spilled nothing");
    Assert.Equal(0f, Tick(high), 3);
    Assert.Equal(0.5f, WaterLine.Pressure(line), 3);
  }

  // Fails when a valve records its relief before it knows it can discharge (WaterLine.Relieve
  // ahead of the gas check in BlockEntityPressureValve.OverflowLiquid): the line would read 0.5.
  [Fact]
  public void A_relief_into_a_gas_run_does_not_hold_its_line_down() {
    var (world, valve, line, output) = OutputRig();
    output.TryProduceGas(
      30f,
      150f,
      "Steam",
      world.Accessor,
      maxOutputPressure: 10f
    );
    Gate(valve, 0.5f);
    Feeder(world, line, 2f);

    RunTick(valve);

    Assert.Equal(0f, Tick(valve), 3);
    Assert.Equal(2f, WaterLine.Pressure(line), 3);
  }

  // Fails when a valve whose output takes no water still records its relief (WaterLine.Relieve
  // outside the drawn branch in BlockEntityPressureValve.OverflowLiquid): the line would read 0.5.
  [Fact]
  public void A_relief_into_a_full_water_run_does_not_hold_its_line_down() {
    var (world, valve, line, output) = OutputRig();
    output.TryProduceLiquid(
      output.Nodes.Count * ExlibValues.LitresPerPipe,
      20f,
      1f,
      world.Accessor
    );
    Gate(valve, 0.5f);
    Feeder(world, line, 2f);

    RunTick(valve);

    Assert.Equal(0f, Tick(valve), 3);
    Assert.Equal(2f, WaterLine.Pressure(line), 3);
  }

  // Fails when a valve feeds its output at its input's pressure and not its gate (_gatePressure in
  // the Hold of BlockEntityPressureValve.OverflowLiquid): the output would read 2 atm.
  [Fact]
  public void A_relief_feeds_its_output_at_its_gate() {
    var (world, valve, line, output) = OutputRig();
    Gate(valve, 1.5f);
    Feeder(world, line, 2f);

    RunTick(valve);

    Assert.True(Tick(valve) > 0f, "the valve spilled nothing");
    Assert.Equal(1.5f, WaterLine.Head(output), 3);
  }

  /// <summary><see cref="VentRig"/> with a one-pipe run on the valve's output, capped south.</summary>
  private static (
    TestWorld World,
    BlockEntityPressureValve Valve,
    PipeNetwork Line,
    PipeNetwork Output
  ) OutputRig() {
    var (world, valve, line) = VentRig();
    world.Place(valve.Pos, valve.Block, valve);
    world.Place(
      new BlockPos(0, 0, 2),
      PipeTestWorld.MakePipe(orientation: "ns")
    );
    world.Place(
      new BlockPos(0, 0, 3),
      TestBlocks.Configure(new Block(), "game:rock", 99)
    );
    world.AddNode(new BlockPos(0, 0, 2), "pipe");
    var output = (PipeNetwork)world.NetworkAt(new BlockPos(0, 0, 2))!;
    return (world, valve, line, output);
  }

  #endregion
}
