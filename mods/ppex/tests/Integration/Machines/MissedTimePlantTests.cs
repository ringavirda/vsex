using System;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using PipesAndPowerExpanded.BlockNetworkPipe.BlockEntities;
using PipesAndPowerExpanded.BlockNetworkPipe.Blocks;
using PipesAndPowerExpanded.BlockStructures.Engine;
using PipesAndPowerExpanded.BlockStructures.ManualPump.BlockEntities;
using PipesAndPowerExpanded.BlockStructures.MpPump.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace PipesAndPowerExpanded.Tests;

/// <summary>
/// The engines of ppex with their submachines, and the steam condenser, left for a night mid-run or
/// slept beside: they stand as if the night had not been.
/// </summary>
public class MissedTimePlantTests {
  private static readonly BlockPos At = new(0, 8, 0);

  private static Scene NewScene() =>
    new Scene().Network("pipe", s => new PipeNetwork(s));

  internal static LeftPlant Watt(bool pump, string inlet = "iron") {
    Scene scene = NewScene();
    var plant = new WaterPumpPlant(scene, At, inlet);
    scene.Build();
    plant.FillPond(30f).Steam(3f);
    return new LeftPlant {
      World = scene.World,
      Machines = [plant.Engine.Pos, plant.Pump.Pos],
      Step = () => scene.Step(1),
      Returned = () =>
        RccFake.Complete(
          (BlockEntityEngine)scene.World.GetBlockEntity(plant.Engine.Pos)!
        ),
      Figure = () => pump ? plant.OutputVolume : plant.InletVolume,
    };
  }

  private static LeftPlant Cornish(bool generator) {
    Scene scene = NewScene();
    var plant = new MpGeneratorPlant(scene, At);
    scene.Build();
    plant.Steam(7f);
    BlockEntityEngine Engine() =>
      (BlockEntityEngine)scene.World.GetBlockEntity(plant.Engine.Pos)!;
    return new LeftPlant {
      World = scene.World,
      Machines = [plant.Engine.Pos, plant.Generator.Pos],
      Step = () => scene.Step(1),
      Returned = () => RccFake.Complete(Engine()),
      Figure = () => generator ? Engine().MpPowerBudget : plant.InletVolume,
    };
  }

  internal static LeftPlant Production(string machine) =>
    machine switch {
      "enginewatt" => Watt(pump: false),
      "enginefluidpump" => Watt(pump: true),
      "enginecornish" => Cornish(generator: false),
      "enginempgenerator" => Cornish(generator: true),
      _ => throw new ArgumentOutOfRangeException(nameof(machine)),
    };

  // Fails when the blocktype's fastForward "loaded" is taken out.
  [Theory]
  [InlineData("enginewatt", true)]
  [InlineData("enginewatt", false)]
  [InlineData("enginefluidpump", true)]
  [InlineData("enginefluidpump", false)]
  [InlineData("enginecornish", true)]
  [InlineData("enginecornish", false)]
  [InlineData("enginempgenerator", true)]
  [InlineData("enginempgenerator", false)]
  public void An_engine_and_its_submachine_work_no_missed_hour(
    string machine,
    bool away
  ) => MissedTime.NightChangesNothing(() => Production(machine), away);

  /// <summary>A condenser on 120 L of steam; <paramref name="held"/> feeds the steam main what a second
  /// condenses and empties the outlet.</summary>
  internal static LeftPlant Condenser(bool held = false) {
    Scene scene = NewScene();
    var plant = new CondenserPlant(scene, At);
    scene.Build();
    plant.ChargeFeedWater(30f).ChargeSteam(120f);
    return new LeftPlant {
      World = scene.World,
      Machines = [plant.Condenser.Pos],
      Step = () => {
        if (held) {
          plant.ChargeSteam(PpexValues.CondenserSteamPerSecond);
          plant.EmptyRecovered();
        }
        scene.Step(1);
      },
      Figure = () => plant.SteamVolume,
    };
  }

  /// <summary>A hand pump cranked for <paramref name="cranked"/> seconds and then let go. Its figure is what
  /// each second lifts, as standing water also evaporates by the calendar.</summary>
  internal static LeftPlant HandPump(
    System.Func<ManualPumpPlant, BlockPos> left,
    int cranked = int.MaxValue
  ) {
    Scene scene = NewScene();
    var plant = new ManualPumpPlant(scene, At);
    scene.Build();
    Pond(scene, plant.Intake.Pos);
    plant.FillPond(30f);
    float lifted = 0f;
    return new LeftPlant {
      World = scene.World,
      Machines = [left(plant)],
      Step = () => {
        var pump = (BlockEntityManualFluidPump)
          scene.World.GetBlockEntity(plant.Pump.Pos)!;
        if (cranked-- > 0) {
          pump.OnPumpStart();
          pump.OnPumpStep();
        } else
          pump.OnPumpStop();
        scene.World.FireBlockEntityTicks();
        float before = plant.OutputVolume;
        lifted += before;
        plant.Output.TryConsumeLiquid(before, scene.World.Accessor);
        scene.World.Tick(1);
      },
      Figure = () => lifted,
    };
  }

  // Fresh water under the intake as deep and wide as it scans.
  private static void Pond(Scene scene, BlockPos intake) {
    var water = TestBlocks.Configure(
      new BlockForFluidsLayer(),
      "game:water-still-7",
      9100
    );
    water.LiquidCode = "water";
    int depth = PpexValues.FluidIntakeWaterDepth;
    for (int dx = -depth / 2; dx <= depth / 2; dx++)
      for (int dy = -depth; dy < 0; dy++)
        for (int dz = -depth / 2; dz <= depth / 2; dz++) {
          BlockPos at = intake.AddCopy(dx, dy, dz);
          if (scene.World.GetBlock(at).Id == 0)
            scene.World.Place(at, water);
        }
  }

  // Slow enough that the intake line holds more than a second of the pump's work.
  private const float PumpSpeed = 0.5f;

  private static LeftPlant PowerPump() {
    Scene scene = NewScene();
    var (pump, block) = MpFluidPumpTests.Driven(scene.World, At, PumpSpeed);
    BlockPos source = block
      .SourceWorldPos(At)
      .AddCopy(BlockMpFluidPump.SourceFace);
    BlockPos main = block.OutletWorldPos(At).AddCopy(block.OutputFace);
    var intake = TestBlocks.Configure(
      new BlockFluidIntake(),
      "ppex:fluidintake",
      60,
      ("orientation", "u")
    );
    ReflectionHelpers.SetProperty(intake, "Orientation", "u");
    scene.Node(
      source,
      intake,
      new BlockEntityFluidIntake { Pos = source.Copy(), Block = intake },
      "pipe"
    );
    EnginePlant.Pipe(scene, main, EnginePlant.Axis(block.OutputFace), 61);
    scene.Block(main.AddCopy(block.OutputFace), PpexScenes.Cap(62));
    scene.Build();
    Pond(scene, source);
    scene
      .NetworkAt<PipeNetwork>(source)!
      .TryProduceLiquid(30f, 20f, 1f, scene.World.Accessor);
    float lifted = 0f;
    return new LeftPlant {
      World = scene.World,
      Machines = [pump.Pos.Copy(), source],
      Returned = () => {
        BlockEntity loaded = scene.World.GetBlockEntity(At)!;
        RccFake.Complete(loaded);
        MpFluidPumpTests.Drive(loaded, PumpSpeed);
      },
      Step = () => {
        scene.World.FireBlockEntityTicks();
        var line = scene.NetworkAt<PipeNetwork>(main)!;
        float held = line.State?.Volume ?? 0f;
        lifted += held;
        line.TryConsumeLiquid(held, scene.World.Accessor);
        scene.World.Tick(1);
      },
      Figure = () => lifted,
    };
  }

  private static LeftPlant Valve() {
    Scene scene = NewScene();
    var plant = new RegulatedEnginePlant(scene, At, 2f);
    scene.Build();
    BlockPos drain = plant.Valve.Pos.AddCopy(plant.EngineBlock.SteamInletFace);
    float spilt = 0f;
    return new LeftPlant {
      World = scene.World,
      Machines = [plant.Valve.Pos],
      Step = () => {
        plant.Charge(3f);
        scene.Step(1);
        spilt += plant.DrainVolume;
        scene
          .NetworkAt<PipeNetwork>(drain)!
          .TryConsumeGas(plant.DrainVolume, scene.World.Accessor);
      },
      Figure = () => spilt,
    };
  }

  internal static LeftPlant OwnTick(string machine) =>
    machine switch {
      "steamcondenser" => Condenser(),
      "manualfluidpump" => HandPump(p => p.Pump.Pos),
      "fluidintake" => HandPump(p => p.Intake.Pos),
      "pressurevalve" => Valve(),
      "mpfluidpump" => PowerPump(),
      _ => throw new ArgumentOutOfRangeException(nameof(machine)),
    };

  // Fails when the machine's tick is given the calendar's hours for its seconds.
  [Theory]
  [InlineData("steamcondenser", true)]
  [InlineData("steamcondenser", false)]
  [InlineData("manualfluidpump", true)]
  [InlineData("manualfluidpump", false)]
  [InlineData("fluidintake", true)]
  [InlineData("fluidintake", false)]
  [InlineData("pressurevalve", true)]
  [InlineData("pressurevalve", false)]
  [InlineData("mpfluidpump", true)]
  [InlineData("mpfluidpump", false)]
  public void A_machine_with_a_tick_of_its_own_works_no_missed_hour(
    string machine,
    bool away
  ) => MissedTime.NightOfOwnTicksChangesNothing(() => OwnTick(machine), away);

  // The engines and submachines stand in the rows above under their own blocks; the boilers run from their save
  // goldens in smex's MissedTimeTests.
  private static readonly string[] Elsewhere =
  [
    "BlockEntityBoiler",
    "BlockEntityEngine",
    "BlockEntityEngineSubmachine",
  ];

  // Fails when a source file of ppex takes a tick or reads the calendar with no row here and no entry above.
  [Fact]
  public void Every_timekeeper_of_ppex_has_a_row_or_is_tested_elsewhere() =>
    MissedTime.EveryTimekeeper("ppex", typeof(MissedTimePlantTests), Elsewhere);
}
