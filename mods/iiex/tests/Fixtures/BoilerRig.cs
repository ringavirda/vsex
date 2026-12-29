using System.Linq;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using IronIndustryExpanded.BlockNetworkPipe.Blocks;
using IronIndustryExpanded.BlockStructures.Boiler;
using IronIndustryExpanded.BlockStructures.Boiler.BlockEntities;
using IronIndustryExpanded.BlockStructures.Boiler.Blocks;
using IronIndustryExpanded.BlockStructures.Furnaces;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using BoilerState = IronIndustryExpanded.BlockStructures.Boiler.BlockEntityBoiler.BoilerState;

namespace IronIndustryExpanded.Tests;

/// <summary>Assembles a fully-constructed, fired Cornish boiler whose production tick runs.</summary>
internal sealed class BoilerRig {
  /// <summary>Fuel the bed is charged with unless a test names another.</summary>
  public const string DefaultFuel = "game:ore-bituminouscoal";

  public readonly TestWorld World;
  public readonly BlockEntityBoilerCornish Be;
  public readonly BlockBoilerCornish Block;

  /// <param name="fuelCode">Fuel the bed is charged with.</param>
  /// <param name="flue">Whether the exhaust port is piped to a chimney (<see cref="WithFlue"/>);
  /// without it the fire has no draught and chokes.</param>
  public BoilerRig(string fuelCode = DefaultFuel, bool flue = true) {
    World = new TestWorld();
    World.RegisterNetwork(
      "pipe",
      sys => new PipeNetwork(
        sys,
        new ChimneyVent(() => IiexValues.ChimneyGasDrawRate)
      )
    );

    Block = TestBlocks.Configure(
      new BlockBoilerCornish(),
      "iiex:boilercornish-n",
      1,
      ("side", "north")
    );
    Be = new BlockEntityBoilerCornish {
      Pos = new BlockPos(0, 8, 0),
      Block = Block,
    };
    World.Place(Be.Pos, Block, Be);
    BoilerFakes.Commission(World, Be, BoilerFakes.CornishDef);

    Assert.IsType<BlockBoilerCornish>(Be.Block);
    Assert.NotNull(Bed);

    if (flue)
      WithFlue(chimney: true);
    ChargeBed(fuelCode);
    RelightFire();
  }

  private const int FlueId = 70;
  private const int ChimneyId = 71;

  /// <summary>
  /// Puts a passthrough bend across the exhaust port, open on top, with a chimney standing on it when
  /// <paramref name="chimney"/> is set. Without the chimney the run is one open end.
  /// </summary>
  public BoilerRig WithFlue(bool chimney) {
    BlockFacing port = Block.ExhaustWorldFace!;
    BlockPos at = Block.ExhaustOutletWorldPos(Be.Pos).AddCopy(port);
    BlockPipePassthrough bend = PipeFittings.PassthroughBend(
      FlueId,
      $"u{port.Opposite.Code[0]}"
    );
    var be = new BlockEntityPipePassthrough { Pos = at.Copy(), Block = bend };
    World.Place(at, bend, be);
    World.AddNode(at, "pipe");
    if (chimney)
      World.Place(
        at.UpCopy(),
        TestBlocks.Configure(new Block(), "game:chimney", ChimneyId)
      );
    return this;
  }

  /// <summary>The boiler's own fuel bed, hosted from its shipped blocktype declaration.</summary>
  public BEBehaviorFuelBed Bed => Be.Bed!;

  /// <summary>Whether the fire is alight.</summary>
  public bool Lit => (bool)ReflectionHelpers.GetField(Be, "_lit")!;

  /// <summary>Runs the production tick directly, bypassing the tick-listener scheduling, then the
  /// pipe networks' tick, so the flue's chimney draws.</summary>
  public void Tick(float dt = 1f, int times = 1) {
    for (int i = 0; i < times; i++) {
      Be.DriveProductionTick(dt);
      World.Networks.ServerTick(World.Accessor, dt);
    }
  }

  public BoilerState State =>
    (BoilerState)ReflectionHelpers.GetField(Be, "_state")!;

  public float WaterVolume =>
    (float)ReflectionHelpers.GetField(Be, "_waterVolume")!;

  public float SteamVolume =>
    (float)ReflectionHelpers.GetField(Be, "_steamVolume")!;

  public BoilerRig SetState(BoilerState state) {
    ReflectionHelpers.SetField(Be, "_state", state);
    return this;
  }

  public BoilerRig SetWater(float litres) {
    ReflectionHelpers.SetField(Be, "_waterVolume", litres);
    return this;
  }

  public BoilerRig SetSteam(float litres) {
    ReflectionHelpers.SetField(Be, "_steamVolume", litres);
    return this;
  }

  public BoilerRig SetHeatingSeconds(float seconds) {
    ReflectionHelpers.SetField(Be, "_heatingSeconds", seconds);
    return this;
  }

  public BoilerRig SetShutdownSeconds(float seconds) {
    ReflectionHelpers.SetField(Be, "_shutdownSeconds", seconds);
    return this;
  }

  /// <summary>Fits or blanks the safety valve seat and hangs the ball at <paramref name="notch"/>, through the boiler's own state.</summary>
  public BoilerRig SetSafetyValve(bool fitted, int notch = 0) {
    ReflectionHelpers.SetField(
      Be,
      "<SafetyValveFitted>k__BackingField",
      fitted
    );
    ReflectionHelpers.SetField(Be, "<SafetyValveNotch>k__BackingField", notch);
    return this;
  }

  /// <summary>Runs the safety valve's blow-off for <paramref name="dt"/> seconds without the rest of the tick.</summary>
  public void BlowSafetyValve(float dt) =>
    ReflectionHelpers.Invoke(Be, "BlowSafetyValve", dt);

  /// <summary>Whether the safety valve is lifted.</summary>
  public bool SafetyValveOpen =>
    (bool)ReflectionHelpers.GetField(Be, "_safetyValveOpen")!;

  /// <summary>Steam (L/s) the safety valve blew off on the last tick.</summary>
  public float SafetyValveRate =>
    (float)ReflectionHelpers.GetField(Be, "_safetyValveRate")!;

  /// <summary>Ends the steam port's run in one capped vertical pipe, so nothing leaves the boiler once the pipe is full.</summary>
  public BoilerRig WithClosedRun() {
    BlockPos at = Block
      .SteamPipeWorldPos(Be.Pos)
      .AddCopy(Block.SteamWorldFace!);
    BlockPipe pipe = PipeTestWorld.MakePipe(orientation: "ud", id: 80);
    World.Place(
      at,
      pipe,
      new BlockEntityPipe { Pos = at.Copy(), Block = pipe }
    );
    World.AddNode(at, "pipe");
    World.Place(at.UpCopy(), IiexScenes.Cap(81));
    return this;
  }

  /// <summary>Puts a pipe across the steam port that sits on no network, so the boiler's steam goes nowhere.</summary>
  public BoilerRig WithSealedPort() {
    BlockPos at = Block
      .SteamPipeWorldPos(Be.Pos)
      .AddCopy(Block.SteamWorldFace!);
    BlockPipe pipe = PipeTestWorld.MakePipe(orientation: "ud", id: 80);
    ReflectionHelpers.SetField(pipe, "api", World.Api);
    World.Place(
      at,
      pipe,
      new BlockEntityPipe { Pos = at.Copy(), Block = pipe }
    );
    return this;
  }

  /// <summary>Whether the boiler has burst and left its cell.</summary>
  public bool Burst => World.Accessor.GetBlock(Be.Pos).Id == 0;

  /// <summary>Charges the bed with <paramref name="fuelCode"/>. <paramref name="units"/> defaults to filling the bed.</summary>
  public BoilerRig ChargeBed(string fuelCode, int units = 0) {
    Item fuel = World.RegisterItem(fuelCode);
    int want = units > 0 ? units : Bed.CellCapacity;
    Bed.Clear();
    Bed.TryAdd(new ItemStack(fuel, want), want);
    return this;
  }

  /// <summary>Empties the bed, leaving the vessel charged with nothing.</summary>
  public BoilerRig EmptyBed() {
    Bed.Clear();
    return this;
  }

  /// <summary>The element set the shipped construction stages raise, one <c>elem/*</c> selector per element added.</summary>
  public static string[] BuiltElements =>
    [
      .. DefinitionStages
        .Of(BoilerFakes.CornishDef)
        .SelectMany(stage => stage["addElements"] ?? new JArray())
        .Select(e => (string?)e + "/*")
        .Distinct(),
    ];

  /// <summary>Plants <paramref name="built"/> as the raised element set, defaulting to what the shipped stages raise.</summary>
  public BoilerRig Raise(string[]? built = null) {
    object animator = ReflectionHelpers.GetField(Be, "_animator")!;
    object rcc = ReflectionHelpers.GetField(animator, "_rcc")!;
    ReflectionHelpers.SetProperty(
      rcc,
      "shape",
      new CompositeShape { SelectiveElements = built ?? BuiltElements }
    );
    return this;
  }

  /// <summary>Snuffs the fire so the next tick sees no flame; the bed keeps its fuel.</summary>
  public BoilerRig ExtinguishFire() {
    ReflectionHelpers.SetField(Be, "_lit", false);
    return this;
  }

  /// <summary>Lights the bed again for a re-fire cycle.</summary>
  public BoilerRig RelightFire() {
    ReflectionHelpers.SetField(Be, "_lit", true);
    ReflectionHelpers.SetField(Be, "_fuelSeconds", 0f);
    return this;
  }
}
