using System;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using NSubstitute;
using PipesAndPowerExpanded.BlockNetworkPipe.BlockEntities;
using PipesAndPowerExpanded.BlockNetworkPipe.Blocks;
using PipesAndPowerExpanded.BlockStructures.Engine;
using PipesAndPowerExpanded.BlockStructures.Engine.BlockEntities;
using PipesAndPowerExpanded.BlockStructures.Engine.Blocks;
using PipesAndPowerExpanded.BlockStructures.ManualPump.BlockEntities;
using PipesAndPowerExpanded.BlockStructures.MpPump.BlockEntities;
using PipesAndPowerExpanded.BlockStructures.MpPump.Blocks;
using PipesAndPowerExpanded.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;
using Xunit.Abstractions;
using BoilerState = PipesAndPowerExpanded.BlockStructures.Boiler.BlockEntityBoiler.BoilerState;

namespace PipesAndPowerExpanded.Tests;

/// <summary>Apart from the tests that read the echoed lang keys.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RealLangCollection {
  public const string Name = "real lang";
}

/// <summary>What a player reads off a ppex machine that stands still or runs for nothing: the cause,
/// for as long as it lasts.</summary>
[Collection(RealLangCollection.Name)]
public sealed class MachineLookAtTests(ITestOutputHelper output) : IDisposable {
  private static readonly BlockPos At = new(0, 8, 0);

  private const string NoPipe = "No delivery pipe";
  private const string Gas = "The line holds gas";
  private const string Full = "The delivery line is full";
  private const string NoIntake = "No fluid intake on the source line!";

  /// <summary>The line of a mechanical pump at work on an axle at speed 1.</summary>
  private static string Pumping =>
    "Pumping 20.0 L/s against " + ExMeasure.Pressure(0.5f);

  private readonly IDisposable _lang = RealLang.Use("en");
  private readonly Scene _scene = new Scene().Network(
    "pipe",
    s => new PipeNetwork(s)
  );

  public void Dispose() => _lang.Dispose();

  #region Fixtures

  private IBlockAccessor Accessor => _scene.World.Accessor;

  private PipeNetwork Run(BlockPos pos) => _scene.NetworkAt<PipeNetwork>(pos)!;

  /// <summary>A fluid intake over water at <paramref name="pos"/>, opening on <paramref name="orientation"/>.</summary>
  private void Intake(BlockPos pos, string orientation) {
    var block = TestBlocks.Configure(
      new BlockFluidIntake(),
      "ppex:fluidintake",
      60,
      ("orientation", orientation)
    );
    ReflectionHelpers.SetProperty(block, "Orientation", orientation);
    var intake = new BlockEntityFluidIntake { Pos = pos.Copy(), Block = block };
    _scene.Node(pos, block, intake, "pipe");
    ReflectionHelpers.SetProperty(intake, nameof(intake.HasWater), true);
  }

  /// <summary>Puts what <paramref name="line"/> complains of into the run at <paramref name="outlet"/>, or
  /// leaves the run out.</summary>
  private void Deliver(BlockPos outlet, BlockFacing face, string? line) {
    if (line != NoPipe)
      EnginePlant.Pipe(_scene, outlet, EnginePlant.Axis(face), 61);
    _scene.Build();
    if (line == Gas)
      Run(outlet).TryProduceGas(10f, 150f, "Steam", Accessor);
    if (line == Full)
      Run(outlet).TryProduceLiquid(30f, 20f, 1f, Accessor);
  }

  private static void Invoke(BlockEntity be, string tick) =>
    ReflectionHelpers.Invoke(be, tick, 1f);

  #endregion

  #region Pumps

  [Theory]
  [InlineData(null)]
  [InlineData(NoPipe)]
  [InlineData(Gas)]
  [InlineData(Full)]
  public void The_mechanical_pump_names_what_stops_its_delivery(string? line) {
    var (pump, outlet) = MechanicalPump();
    Deliver(outlet, ((BlockMpFluidPump)pump.Block).OutputFace, line);
    var look = new LookAt(_scene.World, pump);

    Invoke(pump, "OnServerTick");

    Assert.Equal([line ?? Pumping], look.Lines());
  }

  [Fact]
  public void The_mechanical_pump_stops_naming_a_full_line_once_it_has_room() {
    var (pump, outlet) = MechanicalPump();
    Deliver(outlet, ((BlockMpFluidPump)pump.Block).OutputFace, Full);
    var look = new LookAt(_scene.World, pump);
    Invoke(pump, "OnServerTick");
    Assert.Equal([Full], look.Lines());

    Run(outlet).TryConsumeLiquid(5f, Accessor);
    BlockPos source = ((BlockMpFluidPump)pump.Block)
      .SourceWorldPos(At)
      .AddCopy(BlockMpFluidPump.SourceFace);
    Run(source).TryProduceLiquid(30f, 20f, 1f, Accessor);
    Invoke(pump, "OnServerTick");

    Assert.True(WaterLine.IsFull(Run(outlet)));
    Assert.Equal([Pumping], look.Lines());
  }

  [Fact]
  public void The_mechanical_pump_with_no_intake_names_only_that() {
    var (pump, outlet) = MechanicalPump(intake: false);
    Deliver(outlet, ((BlockMpFluidPump)pump.Block).OutputFace, null);
    var look = new LookAt(_scene.World, pump);

    Invoke(pump, "OnServerTick");

    Assert.Equal([NoIntake], look.Lines());
  }

  /// <summary>A built mechanical pump on an axle at speed 1, and the cell of its delivery pipe.</summary>
  private (BlockEntityMpFluidPump pump, BlockPos outlet) MechanicalPump(
    bool intake = true
  ) {
    var (pump, block) = MpFluidPumpTests.Driven(_scene.World, At, 1f);
    BlockPos source = block
      .SourceWorldPos(At)
      .AddCopy(BlockMpFluidPump.SourceFace);
    if (intake)
      Intake(source, "u");
    return (pump, block.OutletWorldPos(At).AddCopy(block.OutputFace));
  }

  [Theory]
  [InlineData(null)]
  [InlineData(NoPipe)]
  [InlineData(Gas)]
  [InlineData(Full)]
  [InlineData(NoIntake)]
  public void The_hand_pump_names_what_stops_it_while_it_is_cranked(
    string? line
  ) {
    BlockEntityManualFluidPump pump = HandPump(intake: line != NoIntake);
    Deliver(At.NorthCopy(), BlockFacing.NORTH, line);
    var look = new LookAt(_scene.World, pump, constructed: false);
    Assert.Empty(look.Lines());

    pump.OnPumpStart();
    Assert.Empty(look.Lines());

    Invoke(pump, "OnServerTick");
    Assert.Equal(line == null ? [] : [line], look.Lines());

    pump.OnPumpStop();
    Assert.Empty(look.Lines());

    pump.OnPumpStart();
    Assert.Empty(look.Lines());
  }

  private BlockEntityManualFluidPump HandPump(bool intake) {
    var pump = new BlockEntityManualFluidPump {
      Pos = At.Copy(),
      Block = TestBlocks.Configure(
        new Block(),
        "ppex:manualfluidpump-north",
        70,
        ("side", "north")
      ),
    };
    _scene.World.Place(At, pump.Block, pump);
    _scene.World.Attach(pump);
    if (intake)
      Intake(At.SouthCopy(), "n");
    return pump;
  }

  [Theory]
  [InlineData(null, "Pumping 30.0 L/s, up to 1.250 atm")]
  [InlineData(NoPipe, NoPipe)]
  [InlineData(Gas, Gas)]
  [InlineData(Full, Full)]
  [InlineData(
    NoIntake,
    "Idle - no fluid intake on the source line (would pump 30.0 L/s)"
  )]
  public void The_engines_pump_names_what_stops_its_delivery(
    string? fault,
    string line
  ) {
    var (fixture, left) = EnginePump(intake: fault != NoIntake);
    Deliver(fixture.Pump.Pos.AddCopy(left), left, fault);

    Assert.Equal([line], Work(fixture).Lines());
  }

  /// <summary>An engine with a pump in its slot, and the face the pump delivers on.</summary>
  private (EngineFixture fixture, BlockFacing left) EnginePump(bool intake) {
    var fixture = new EngineFixture(_scene, At);
    if (intake)
      Intake(fixture.Pump.Pos.DownCopy(), "u");
    return (
      fixture,
      (BlockFacing)ReflectionHelpers.GetProperty(fixture.Pump, "LeftFace")!
    );
  }

  /// <summary>Works the pump for a second with the engine on steam in its band.</summary>
  private LookAt Work(EngineFixture fixture) {
    fixture.SetInletPressure(3f);
    Invoke(fixture.Engine, "OnProductionTick");
    var look = new LookAt(_scene.World, fixture.Pump, constructed: false);
    ReflectionHelpers.Invoke(
      fixture.Pump,
      "DoWork",
      fixture.Engine.AvailablePower,
      1f
    );
    return look;
  }

  #endregion

  #region Engine

  /// <summary>The lines of a Watt engine above its operating band, which stands last.</summary>
  private static string[] EngineLines(LookAt look) {
    string[] lines = look.Lines();
    Assert.StartsWith("Operating band ", lines[^1]);
    return lines[..^1];
  }

  [Theory]
  [InlineData("Air", "Air in the steam pipe")]
  [InlineData("Exhaust", "Flue gas in the steam pipe")]
  [InlineData("Water", "Water in the steam pipe")]
  public void An_engine_names_what_stands_in_its_steam_pipe(
    string medium,
    string line
  ) {
    var fixture = new EngineFixture(_scene, At);
    _scene.Build();
    var look = new LookAt(_scene.World, fixture.Engine);
    PipeNetwork inlet = Run(At.SouthCopy());
    if (medium == "Water")
      inlet.TryProduceLiquid(20f, 20f, 1f, Accessor);
    else
      inlet.TryProduceGas(60f, 100f, medium, Accessor, maxOutputPressure: 2f);

    Invoke(fixture.Engine, "OnProductionTick");
    Assert.Equal([line], EngineLines(look));

    Accessor.SetBlock(0, fixture.Block.SubmachinePos(At));
    Assert.Equal([line, "No machine in the slot"], EngineLines(look));

    inlet.TryConsumeGas(100f, Accessor);
    inlet.TryConsumeLiquid(100f, Accessor);
    Invoke(fixture.Engine, "OnProductionTick");
    Assert.Equal(["No machine in the slot"], EngineLines(look));
  }

  [Fact]
  public void An_engine_with_an_empty_slot_says_so() {
    var fixture = new EngineFixture(_scene, At);
    _scene.Build();
    fixture.SetInletPressure(3f);
    var look = new LookAt(_scene.World, fixture.Engine);
    Invoke(fixture.Engine, "OnProductionTick");
    Assert.Equal(["Nominal", "Draws steam 30 L/s"], EngineLines(look));

    Accessor.SetBlock(0, fixture.Block.SubmachinePos(At));
    Invoke(fixture.Engine, "OnProductionTick");
    Assert.Equal(["No machine in the slot"], EngineLines(look));

    ReflectionHelpers.Invoke(fixture.Engine, "Break");
    Assert.Equal(["Broken! Repair with a wrench."], look.Lines());
  }

  [Fact]
  public void A_standing_engine_shows_its_steam_as_it_comes_up() {
    var fixture = new EngineFixture(_scene, At);
    _scene.Build();
    var look = new LookAt(_scene.World, fixture.Engine);
    Assert.Equal(["Idle"], EngineLines(look));

    fixture.SetInletPressure(1f);
    Invoke(fixture.Engine, "OnProductionTick");

    Assert.Equal(["Not enough pressure"], EngineLines(look));
  }

  [Fact]
  public void A_running_engine_reads_nominal_on_the_dip_of_its_own_draw() {
    var fixture = new EngineFixture(_scene, At);
    _scene.Build();
    fixture.SetInletPressure(2f);
    var look = new LookAt(_scene.World, fixture.Engine);
    Invoke(fixture.Engine, "OnProductionTick");
    Run(At.SouthCopy()).Settle();
    Invoke(fixture.Engine, "OnProductionTick");

    Assert.True(fixture.Engine.InletPressure < 2f);
    Assert.Equal(["Nominal", "Draws steam 30 L/s"], EngineLines(look));
  }

  [Theory]
  [InlineData(
    "Watt",
    "4x Железная пластина / Стальная пластина, 2x Стержень из железа / Стержень из стали"
  )]
  [InlineData("Cornish", "4x Стальная пластина, 2x Стержень из стали")]
  public void The_repair_bill_is_in_the_players_language(
    string engine,
    string bill
  ) {
    BlockEngine block =
      engine == "Watt" ? new BlockEngineWatt() : new BlockEngineCornish();
    TestBlocks.Configure(block, "ppex:engine-north", 20, ("side", "north"));
    BlockEntityEngine be =
      engine == "Watt"
        ? new BlockEntityEngineWatt()
        : new BlockEntityEngineCornish();
    be.Pos = At.Copy();
    be.Block = block;
    _scene.World.Place(At, block, be);
    _scene.World.Attach(be);
    ReflectionHelpers.SetField(be, "<IsBroken>k__BackingField", true);
    var player = Substitute.For<IServerPlayer>();
    player.LanguageCode.Returns("ru");

    ITranslationService english = Lang.AvailableLanguages["en"];
    using var russian = RealLang.Use("ru");
    Lang.AvailableLanguages["en"] = english;
    Lang.ChangeLanguage("en");
    block.OnBlockInteractStart(
      _scene.World.World,
      player,
      new BlockSelection { Position = At.Copy(), Face = BlockFacing.UP }
    );

    player
      .Received(1)
      .SendLocalisedMessage(
        Arg.Any<int>(),
        "ppex:engine-repair-materials",
        Arg.Is<object[]>(a => a.Length == 1 && (string)a[0] == bill)
      );
  }

  #endregion

  #region Condenser

  [Theory]
  [InlineData(true, 30f, "The water outlet is full")]
  [InlineData(true, 10f, "Condensing steam")]
  [InlineData(false, 30f, "Idle")]
  public void A_condenser_names_its_full_outlet_while_steam_waits(
    bool steam,
    float outlet,
    string line
  ) => AssertCondenser(steam, 30f, outlet, loop: false, line);

  [Theory]
  [InlineData(true, 210f, "The water outlet is full")]
  [InlineData(true, 60f, "Condensing steam")]
  [InlineData(false, 210f, "Idle")]
  public void A_condenser_on_a_loop_names_the_full_run(
    bool steam,
    float water,
    string line
  ) => AssertCondenser(steam, water, 0f, loop: true, line);

  private void AssertCondenser(
    bool steam,
    float inlet,
    float outlet,
    bool loop,
    string line
  ) => Assert.Equal([line], Condenser(steam, inlet, outlet, loop).Lines());

  private LookAt Condenser(bool steam, float inlet, float outlet, bool loop) {
    var block = TestBlocks.Configure(
      new BlockSteamCondenser(),
      "ppex:steamcondenser-north",
      65,
      ("side", "north")
    );
    var be = new BlockEntitySteamCondenser { Pos = At.Copy(), Block = block };
    _scene.World.Place(At, block, be);
    _scene.World.Attach(be);
    BlockPos west = At.WestCopy();
    BlockPos east = At.EastCopy();
    EnginePlant.Pipe(_scene, At.NorthCopy(), "ns", 70);
    EnginePlant.Pipe(_scene, west, loop ? "es" : "we", 71);
    EnginePlant.Pipe(_scene, east, loop ? "ws" : "we", 72);
    if (loop) {
      EnginePlant.Pipe(_scene, west.SouthCopy(), "ns", 73);
      EnginePlant.Pipe(_scene, west.SouthCopy(2), "ne", 74);
      EnginePlant.Pipe(_scene, At.SouthCopy(2), "we", 75);
      EnginePlant.Pipe(_scene, east.SouthCopy(2), "nw", 76);
      EnginePlant.Pipe(_scene, east.SouthCopy(), "ns", 77);
    }
    _scene.Build();
    Assert.Equal(loop, ReferenceEquals(Run(west), Run(east)));
    if (steam)
      Run(At.NorthCopy()).TryProduceGas(30f, 150f, "Steam", Accessor);
    Run(west).TryProduceLiquid(inlet, 20f, 1f, Accessor);
    if (outlet > 0f)
      Run(east).TryProduceLiquid(outlet, 20f, 1f, Accessor);
    var look = new LookAt(_scene.World, be, constructed: false);

    Invoke(be, "OnTick");
    return look;
  }

  #endregion

  #region Boiler

  /// <summary>A fired Cornish boiler under a chimney, boiling, with a steam pipe capped at its far end.</summary>
  private (BoilerFixture boiler, PipeNetwork exhaust, PipeNetwork steam) Boiler(
    float water = 300f,
    float steam = 0f,
    bool chimney = true
  ) {
    var boiler = new BoilerFixture(_scene, At);
    BlockPos outlet = boiler.Block.ExhaustOutletWorldPos(At);
    var pipe = new BlockEntityPipeOutlet();
    _scene.World.Place(outlet, PpexScenes.UpOutlet(96), pipe);
    _scene.World.Initialize(pipe);
    if (chimney)
      _scene.Block(outlet.UpCopy(), PpexScenes.Chimney(97));
    EnginePlant.Pipe(_scene, boiler.SteamPipeAttachPos, "ud", 98);
    _scene.Build();
    boiler.Prime(BoilerState.Boiling, water, steam);
    return (boiler, Run(outlet), Run(boiler.SteamPipeAttachPos));
  }

  private string[] BoilerLines(BoilerFixture boiler) {
    var look = new LookAt(_scene.World, boiler.Be);
    Invoke(boiler.Be, "OnProductionTick");
    return look.Lines()[2..];
  }

  [Fact]
  public void A_boiler_shows_the_steam_it_made_in_the_last_second() {
    var (boiler, _, _) = Boiler();

    Assert.StartsWith("Boiling 32 L/s steam at ", BoilerLines(boiler)[0]);

    boiler.Prime(BoilerState.Boiling, 300f, 500f * 6f);
    string[] lines = BoilerLines(boiler);

    Assert.StartsWith("Boiling 0 L/s steam at ", lines[0]);
    Assert.StartsWith("Over-pressure!", lines[1]);
  }

  [Fact]
  public void Water_that_flashes_in_the_boiler_counts_as_steam_made() {
    var (boiler, _, _) = Boiler();
    BlockPos feed = At.DownCopy();
    EnginePlant.Pipe(_scene, feed, "ud", 99);
    _scene.Build();
    Run(feed).TryProduceLiquid(30f, 20f, 2f, Accessor);
    WaterLine.Hold(Accessor.GetBlockEntity(feed), Run(feed), 2f);

    Assert.StartsWith("Boiling 42 L/s steam at ", BoilerLines(boiler)[0]);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_boiler_names_the_water_in_its_steam_line(bool water) {
    var (boiler, _, steam) = Boiler();
    if (water)
      steam.TryProduceLiquid(5f, 20f, 1f, Accessor);
    else
      steam.TryProduceGas(5f, 150f, "Steam", Accessor);

    string[] lines = BoilerLines(boiler);

    if (water)
      Assert.Equal("The steam line holds water", lines[1]);
    else
      Assert.Single(lines);
  }

  [Theory]
  [InlineData(true, "Choked: the exhaust line is full")]
  [InlineData(
    false,
    "Choked: no draught! The exhaust needs a chimney or a smoke stack."
  )]
  public void A_choked_boiler_tells_a_full_run_from_one_with_no_draught(
    bool chimney,
    string line
  ) {
    var (boiler, exhaust, _) = Boiler(chimney: chimney);
    exhaust.TryProduceGas(
      30f,
      150f,
      "Exhaust",
      Accessor,
      maxOutputPressure: PpexValues.ExhaustMaxOutputPressure
    );
    exhaust.Settle();

    Assert.Equal(line, BoilerLines(boiler)[1]);
  }

  #endregion

  #region Whole texts

  [Theory]
  [InlineData(
    "boiler",
    new[]
    {
      "Water: 298 / 500 L",
      "Steam: 974 L (95.2 kPa)",
      "Boiling 32 L/s steam at 131 °C",
    }
  )]
  [InlineData(
    "boiler in trouble",
    new[]
    {
      "Water: 300 / 500 L",
      "Steam: 3000 L (5.000 atm)",
      "Boiling 0 L/s steam at 163 °C",
      "Choked: the exhaust line is full",
      "The steam line holds water",
    }
  )]
  [InlineData(
    "engine",
    new[] { "Nominal", "Draws steam 30 L/s", "Operating band 1.0 / 3.0 atm" }
  )]
  [InlineData(
    "engine in trouble",
    new[]
    {
      "Draws steam 30 L/s",
      "Over-pressure! Will break in 59s",
      "Operating band 1.0 / 3.0 atm",
    }
  )]
  [InlineData("mechanical pump", new[] { "Pumping 20.0 L/s against 50.7 kPa" })]
  [InlineData(
    "mechanical pump in trouble",
    new[] { "No fluid intake on the source line!" }
  )]
  [InlineData("hand pump", new string[0])]
  [InlineData(
    "hand pump in trouble",
    new[] { "No fluid intake on the source line!" }
  )]
  [InlineData("engine pump", new[] { "Pumping 30.0 L/s, up to 1.250 atm" })]
  [InlineData(
    "engine pump in trouble",
    new[] { "Idle - no fluid intake on the source line (would pump 30.0 L/s)" }
  )]
  [InlineData("condenser", new[] { "Condensing steam" })]
  [InlineData("condenser in trouble", new[] { "The water outlet is full" })]
  [InlineData("pressure valve", new[] { "Gate pressure: 0.5 / 3.8 atm" })]
  [InlineData(
    "pressure valve in trouble",
    new[] { "Gate pressure: 0.5 / 3.8 atm", "Venting: 8 L, Steam" }
  )]
  public void A_machine_says_each_thing_once(string machine, string[] lines) {
    const string Trouble = " in trouble";
    bool troubled = machine.EndsWith(Trouble);
    LookAt look = machine.Replace(Trouble, "") switch {
      "boiler" => LookAtBoiler(troubled),
      "engine" => LookAtEngine(troubled),
      "mechanical pump" => LookAtMechanicalPump(troubled),
      "hand pump" => LookAtHandPump(troubled),
      "engine pump" => LookAtEnginePump(troubled),
      "condenser" => LookAtCondenser(troubled),
      _ => LookAtPressureValve(troubled),
    };

    string[] shown = look.Lines();
    output.WriteLine(machine + "\n  " + string.Join("\n  ", shown));

    Assert.Equal(lines, shown);
  }

  private LookAt LookAtBoiler(bool troubled) {
    var (boiler, exhaust, steam) = Boiler(steam: troubled ? 3000f : 1000f);
    if (troubled) {
      exhaust.TryProduceGas(
        30f,
        150f,
        "Exhaust",
        Accessor,
        maxOutputPressure: PpexValues.ExhaustMaxOutputPressure
      );
      exhaust.Settle();
      steam.TryProduceLiquid(5f, 20f, 1f, Accessor);
    }
    var look = new LookAt(_scene.World, boiler.Be);
    Invoke(boiler.Be, "OnProductionTick");
    return look;
  }

  private LookAt LookAtEngine(bool troubled) {
    var fixture = new EngineFixture(_scene, At);
    _scene.Build();
    fixture.SetInletPressure(troubled ? 5f : 3f);
    var look = new LookAt(_scene.World, fixture.Engine);
    Invoke(fixture.Engine, "OnProductionTick");
    return look;
  }

  private LookAt LookAtMechanicalPump(bool troubled) {
    var (pump, outlet) = MechanicalPump(intake: !troubled);
    Deliver(
      outlet,
      ((BlockMpFluidPump)pump.Block).OutputFace,
      troubled ? NoPipe : null
    );
    var look = new LookAt(_scene.World, pump);
    Invoke(pump, "OnServerTick");
    return look;
  }

  private LookAt LookAtHandPump(bool troubled) {
    BlockEntityManualFluidPump pump = HandPump(intake: !troubled);
    Deliver(At.NorthCopy(), BlockFacing.NORTH, troubled ? NoPipe : null);
    var look = new LookAt(_scene.World, pump, constructed: false);
    pump.OnPumpStart();
    Invoke(pump, "OnServerTick");
    return look;
  }

  private LookAt LookAtEnginePump(bool troubled) {
    var (fixture, left) = EnginePump(intake: !troubled);
    Deliver(fixture.Pump.Pos.AddCopy(left), left, troubled ? NoPipe : null);
    return Work(fixture);
  }

  private LookAt LookAtCondenser(bool troubled) =>
    Condenser(steam: true, 30f, troubled ? 30f : 10f, loop: false);

  /// <summary>A valve with its gate at 0.5 atm and its output open to the air, over a run at 1 atm,
  /// or at 3 atm in trouble.</summary>
  private LookAt LookAtPressureValve(bool troubled) {
    var block = TestBlocks.Configure(
      new BlockPressureValve(),
      "ppex:pressurevalve-iron-ns",
      80,
      ("material", "iron"),
      ("type", "pressurevalve"),
      ("orientation", "ns")
    );
    ReflectionHelpers.SetProperty(block, "Type", "pressurevalve");
    ReflectionHelpers.SetProperty(block, "Orientation", "ns");
    var valve = new BlockEntityPressureValve { Pos = At.Copy(), Block = block };
    _scene.World.Place(At, block);
    _scene.World.Attach(valve);
    ReflectionHelpers.SetProperty(
      valve,
      nameof(valve.NetworkSystem),
      _scene.World.Networks
    );
    valve.AdjustGatePressure(increase: true);
    valve.AdjustGatePressure(increase: true);
    EnginePlant.Pipe(_scene, At.NorthCopy(), "ns", 81);
    _scene.Block(At.NorthCopy(2), PpexScenes.Cap(82));
    _scene.Build();
    PipeNetwork run = Run(At.NorthCopy());
    float atm = troubled ? 3f : 1f;
    run.TryProduceGas(
      atm * 30f,
      150f,
      "Steam",
      Accessor,
      maxOutputPressure: atm
    );
    run.Settle();
    var look = new LookAt(_scene.World, valve, constructed: false);
    Invoke(valve, "OnTick");
    return look;
  }

  #endregion

  [Fact]
  public void The_recipe_costs_list_the_mechanical_pump_and_its_stages() {
    var entries = PpexRecipeConfig.DefaultCatalogue();

    Assert.Equal("grid", entries["mpfluidpump-grid"].Type);
    Assert.Equal("rcc", entries["mpfluidpump-rcc"].Type);
    Assert.Equal("ppex:mpfluidpump-*", entries["mpfluidpump-grid"].Match);
    Assert.Equal("ppex:mpfluidpump-*", entries["mpfluidpump-rcc"].Match);
  }
}
