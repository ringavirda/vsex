using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using PipesAndPowerExpanded.BlockStructures.Boiler;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace PipesAndPowerExpanded.Tests;

/// <summary>
/// The game hands a server's stall whole to the next tick. No machine of ppex bursts, breaks, goes out or jumps in
/// one tick of <see cref="StalledPlant.Seconds"/> s: it ends within what as many ticks of a second give.
/// </summary>
public sealed class StalledTickTests(ITestOutputHelper output) {
  private static LeftPlant Boiler() {
    var plant = new BoilerChunkEdgeTests.Plant(new BlockPos(5, 8, 5));
    return new LeftPlant {
      World = plant.Scene.World,
      Machines = [plant.Boiler.Be.Pos],
      Step = () => plant.Scene.Step(1),
      Figure = () => 0f,
    };
  }

  /// <summary>The Lancashire boiler of its save golden, with a fire laid under it.</summary>
  private static LeftPlant Lancashire() {
    LeftPlant plant = StalledPlant.Golden("ppex-boilerlancashire-heating");
    BlockPos at = plant.Machines[0];
    BlockPos fuel = ((BlockBoiler)plant.World.GetBlock(at)).FuelWorldPos(at);
    var pile = BoilerFakes.BurningPile(fuel);
    plant.World.Place(
      fuel,
      TestBlocks.Configure(new Block(), "game:coalpile", 9001),
      pile
    );
    plant.World.Attach(pile);
    return plant;
  }

  private static float Band(string engine) =>
    engine == "enginewatt" || engine == "enginefluidpump" ? 3f : 7f;

  // Seconds over the band before the stall: short of the break by less than the stall lasts.
  private const int Strained = 25;

  /// <summary>An engine fed <paramref name="atm"/>, over its band, up to the second that stalls and its band
  /// after.</summary>
  private static LeftPlant Overpressed(string engine, float atm) {
    LeftPlant plant = StalledPlant.Loaded(
      engine == "enginewatt"
        ? MissedTimePlantTests.Watt(pump: false, inlet: "steel")
        : MissedTimePlantTests.Production(engine)
    );
    int second = 0;
    LeftPlant strained = plant.Stepping(() => {
      bool over = second++ <= Strained + StalledPlant.Warm;
      StalledPlant.Feed(plant, over ? atm : Band(engine));
      plant.Step();
    });
    for (int i = 0; i < Strained; i++)
      strained.Step();
    return strained;
  }

  private static LeftPlant Plant(string machine, string case_) =>
    (machine, case_) switch {
      ("boilercornish", _) => Boiler(),
      ("boilerlancashire", _) => Lancashire(),
      ("enginewatt", "overpressed") => Overpressed(machine, 6.5f),
      ("enginecornish", "overpressed") => Overpressed(machine, 9.5f),
      ("manualfluidpump", "let go") => StalledPlant.Loaded(
        MissedTimePlantTests.HandPump(p => p.Pump.Pos, StalledPlant.Warm + 1)
      ),
      ("steamcondenser", "main held") => StalledPlant.Loaded(
        MissedTimePlantTests.Condenser(held: true)
      ),
      _ when machine.StartsWith("engine") => StalledPlant.Steamed(
        MissedTimePlantTests.Production(machine),
        Band(machine)
      ),
      _ => StalledPlant.Loaded(MissedTimePlantTests.OwnTick(machine)),
    };

  // Fails when the shared tick of a production machine, or StalledTick.Cap in a tick of its own, gives the whole dt.
  [Theory]
  [InlineData("boilercornish", "at work")]
  [InlineData("boilerlancashire", "at work")]
  [InlineData("enginewatt", "at work")]
  [InlineData("enginewatt", "overpressed")]
  [InlineData("enginecornish", "at work")]
  [InlineData("enginecornish", "overpressed")]
  [InlineData("enginefluidpump", "at work")]
  [InlineData("enginempgenerator", "at work")]
  [InlineData("steamcondenser", "at work")]
  [InlineData("steamcondenser", "main held")]
  [InlineData("manualfluidpump", "at work")]
  [InlineData("manualfluidpump", "let go")]
  [InlineData("fluidintake", "at work")]
  [InlineData("pressurevalve", "at work")]
  [InlineData("mpfluidpump", "at work")]
  public void A_stalled_tick_ends_within_what_short_ones_give(
    string machine,
    string case_
  ) => StalledPlant.Holds(output, machine, case_, () => Plant(machine, case_));

  /// <summary>The files that take a tick and are no machine by themselves.</summary>
  private static readonly string[] Rowless =
  [
    "BlockEntityBoiler",
    "BlockEntityEngine",
    "BlockEntityEngineSubmachine",
  ];

  // Fails when a machine of ppex that ticks has no row here.
  [Fact]
  public void Every_machine_of_ppex_has_a_row() =>
    StalledPlant.EveryMachine("ppex", typeof(StalledTickTests), Rowless);
}
