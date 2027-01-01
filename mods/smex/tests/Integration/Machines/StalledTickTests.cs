using System.Linq;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using PipesAndPowerExpanded.Tests;
using SteelmakingExpanded.BlockStructures.BlastFurnace;
using SteelmakingExpanded.BlockStructures.BlastFurnace.BlockEntities;
using SteelmakingExpanded.BlockStructures.CowperStove.BlockEntities;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// The game hands a server's stall whole to the next tick. No machine of smex bursts, breaks, goes out or jumps in
/// one tick of <see cref="StalledPlant.Seconds"/> s: it ends within what as many ticks of a second give.
/// </summary>
public sealed class StalledTickTests(ITestOutputHelper output) {
  private static BlastFurnaceRig Melting() =>
    new BlastFurnaceRig(burden: 608, pileSize: 16)
      .WithStove()
      .FeedBlast()
      .SetState(BlastFurnaceState.Melting)
      .SetTemp(1600f);

  /// <summary>A melting furnace whose blast stops, its main empty, for the one second that stalls.</summary>
  private static LeftPlant FurnaceMissingABlast() {
    BlastFurnaceRig rig = Melting();
    LeftPlant plant = StalledPlant.Loaded(rig.Left());
    return StalledPlant.Mishap(
      plant,
      () => {
        rig.CutBlast();
        foreach (
          PipeNetwork run in plant.World.Networks.AllNetworks.OfType<PipeNetwork>()
        )
          if (run.State?.MediumType == "Air")
            run.TryConsumeGas(float.MaxValue, plant.World.Accessor);
      },
      () => rig.FeedBlast()
    );
  }

  // Slow enough that two seconds of air leave the main under the blower's ceiling.
  private const float BlowerSpeed = 0.06f;

  /// <summary>A blower whose main gives each second what a second blows.</summary>
  private static LeftPlant DrawnBlower() =>
    StalledPlant.Loaded(
      MissedTimeSmallTests.Blower(
        BlowerSpeed,
        BlockEntityMpBlower.OutputAt(BlowerSpeed)
      )
    );

  private static LeftPlant ChargingStove() =>
    StalledPlant.Loaded(new CowperRig().Left(900f));

  /// <summary>A hot stove on charge whose brickwork stands open for the one second that stalls.</summary>
  private static LeftPlant OpenedStove() {
    LeftPlant plant = StalledPlant.Loaded(
      new CowperRig().Left(SmexValues.CowperMaxTemperature, core: 600f)
    );
    void Complete(bool complete) =>
      ReflectionHelpers.SetProperty(
        plant.Machine<BlockEntityCowperStove>(),
        "StructureComplete",
        complete
      );
    return StalledPlant.Mishap(
      plant,
      () => Complete(false),
      () => Complete(true)
    );
  }

  private static LeftPlant AirBlower() =>
    StalledPlant.Steamed(MissedTimeTests.AirBlower(), 7f);

  private static LeftPlant Plant(string machine, string case_) =>
    (machine, case_) switch {
      ("engineairblower", _) => AirBlower(),
      ("blastfurnace", "blast missed") => FurnaceMissingABlast(),
      ("blastfurnace", _) => StalledPlant.Loaded(Melting().Left()),
      ("cowperstove", "on charge") => ChargingStove(),
      ("cowperstove", "opened") => OpenedStove(),
      ("mpblower", "main drawn") => DrawnBlower(),
      ("cowperstove", _) => StalledPlant.Golden("smex-cowperstove-heating"),
      ("convertercontrol" or "smokestack", _) => StalledPlant.Loaded(
        MissedTimeSmallTests.Production(machine)
      ),
      _ => StalledPlant.Loaded(MissedTimeSmallTests.OwnTick(machine)),
    };

  // Fails when the shared tick of a production machine, or StalledTick.Cap in a tick of its own, gives the whole dt.
  [Theory]
  [InlineData("engineairblower", "at work")]
  [InlineData("blastfurnace", "at work")]
  [InlineData("blastfurnace", "blast missed")]
  [InlineData("cowperstove", "at work")]
  [InlineData("cowperstove", "on charge")]
  [InlineData("cowperstove", "opened")]
  [InlineData("convertercontrol", "at work")]
  [InlineData("smokestack", "at work")]
  [InlineData("mpblower", "at work")]
  [InlineData("mpblower", "main drawn")]
  [InlineData("hopperbell", "at work")]
  [InlineData("moltencanalmoldpedestal", "at work")]
  [InlineData("moltencanaltap", "at work")]
  [InlineData("moltencanalstart", "at work")]
  public void A_stalled_tick_ends_within_what_short_ones_give(
    string machine,
    string case_
  ) => StalledPlant.Holds(output, machine, case_, () => Plant(machine, case_));

  /// <summary>The files that take a tick and are no machine by themselves.</summary>
  private static readonly string[] Rowless =
  [
    "BlockEntityMoltenBarrel",
    "CoalPileBurdenPatches",
    "SteelmakingExpandedModSystem",
  ];

  // Fails when a machine of smex that ticks has no row here.
  [Fact]
  public void Every_machine_of_smex_has_a_row() =>
    StalledPlant.EveryMachine("smex", typeof(StalledTickTests), Rowless);
}
