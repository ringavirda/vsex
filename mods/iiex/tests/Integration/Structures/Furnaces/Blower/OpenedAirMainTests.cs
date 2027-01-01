using System.Collections.Generic;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Blower;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>An air main that springs a leak while its twin-tub blower blows: the main itself, and the cold blast
/// furnace and the cupola that draw on it.</summary>
public class OpenedAirMainTests {
  private const int WarmSeconds = 30;

  // The furnace reads the last sound stroke over the span after it.
  private const int RunDownSeconds = 5;

  #region Fixtures

  // The rigs stand pipe blocks in the wall and tuyere cells, which the structure monitor would read as breaches.
  private static void Live(
    TestWorld world,
    BlockEntityFurnaceCore furnace,
    int seconds
  ) {
    HashSet<long> ids = world.TickListenerIds();
    ids.Remove(
      (long)
        ReflectionHelpers.GetField(
          furnace.GetBehavior<BEBehaviorMultiblockLayout>()!,
          "_completionTickId"
        )!
    );
    for (int fire = 0; fire < 5 * seconds; fire++) {
      world.Networks.ListenerTick(
        world.Accessor,
        BlockNetworkModSystem.ListenerIntervalMs / 1000f
      );
      world.AdvanceBlockEntityTime(
        BlockNetworkModSystem.ListenerIntervalMs,
        ids
      );
    }
  }

  private static void AssertLosesItsBlast(
    TestWorld world,
    BlockEntityFurnaceCore furnace,
    BlockEntityTwinTubMPBlower blower,
    BlockPos run
  ) {
    var main = (PipeNetwork)world.NetworkAt(run)!;
    Assert.False(main.State!.IsLeaking);
    Assert.True(
      furnace.BlastFlowLps > 200f,
      $"{furnace.BlastFlowLps} L/s on the sound main"
    );
    Assert.True(main.State.Pressure > 1.001f, $"{main.State.Pressure} atm");

    // The rock over the open end of the blower's cell, two cells up the run.
    world.Accessor.SetBlock(0, run.AddCopy(0, 0, -2));
    Live(world, furnace, RunDownSeconds);

    Assert.True(main.State.IsLeaking);
    for (int s = 0; s < 10; s++) {
      Live(world, furnace, 1);
      Assert.Equal(0f, furnace.BlastFlowLps, 3);
      Assert.Equal(1f, main.State.Pressure, 3);
    }
    Assert.True(BlowerTurns(blower));
  }

  private static bool BlowerTurns(BlockEntityTwinTubMPBlower blower) =>
    blower
      .Api.World.BlockAccessor.GetBlockEntity(blower.Pos.UpCopy())
      ?.GetBehavior<Vintagestory.GameContent.Mechanics.BEBehaviorMPBase>()
      is { Network.Speed: > 0f };

  #endregion

  /// <summary>A main of ten pipes at the tubs' 1.051 atm that opens runs down to 1 atm while they go on blowing at
  /// the rated speed.</summary>
  // Fails when the blown litres cover the leak of a main above 1 atm: it stands at 1.023 atm.
  [Fact]
  public void A_main_the_tubs_blow_runs_down_to_one_atm_once_it_opens() {
    var world = new TestWorld();
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    var block = TestBlocks.Configure(
      new BlockTwinTubMPBlower(),
      "iiex:furnace-twintubblower-n",
      120,
      ("type", "twintubblower"),
      ("orientation", "n")
    );
    block.SetNetworkTypeForTest("twintubblower");
    block.ApplyOrientationForTest("n");
    var blower = new BlockEntityTwinTubMPBlower();
    var core = new BlockPos(0, 0, 0);
    world.Place(core, block, blower);
    world.Attach(blower);
    world.AddNode(core, "pipe");
    ReflectionHelpers.SetProperty(
      blower,
      nameof(blower.NetworkSystem),
      world.Networks
    );
    Block rock = TestBlocks.Configure(new Block(), "game:rock-granite", 134);
    world.Place(new BlockPos(0, 1, -1), rock);
    var pipe = PipeTestWorld.MakePipe(orientation: "ns", id: 130);
    for (int z = -2; z >= -11; z--) {
      var at = new BlockPos(0, 1, z);
      var member = new BlockEntityPipe { Pos = at.Copy(), Block = pipe };
      world.Place(at, pipe, member);
      world.Attach(member);
      world.AddNode(at, "pipe");
    }
    var end = new BlockPos(0, 1, -12);
    world.Place(end, rock);
    var main = (PipeNetwork)world.NetworkAt(new BlockPos(0, 1, -2))!;

    void Blow(int seconds) {
      for (int s = 0; s < seconds; s++) {
        blower.ProduceAir(BlockEntityTwinTubMPBlower.RatedSpeed, 1f);
        world.Tick();
      }
    }

    Blow(5);
    Assert.Equal(
      BlockEntityTwinTubMPBlower.CeilingPressure,
      main.State!.Pressure,
      3
    );

    world.Accessor.SetBlock(0, end);
    Blow(5);

    Assert.True(main.State.IsLeaking);
    Assert.Equal(1f, main.State.Pressure, 3);
  }

  /// <summary>A lit cold blast furnace takes its blast off a sound main and none once the main opens, though the
  /// blower still turns.</summary>
  // Fails when a leaking main counts the blower's offer.
  [Fact]
  public void A_cold_blast_furnace_loses_its_blast_when_its_main_opens() {
    var plant = new BlastPlant(wheel: true, charge: 640);
    TestWorld world = plant.Furnace.World;
    BlockEntityFurnaceCore core = plant.Furnace.Core;
    plant.Furnace.PressuriseBlast().CutBlast();
    Live(world, core, WarmSeconds);
    plant.Furnace.BlowIn();
    Live(world, core, WarmSeconds);

    AssertLosesItsBlast(
      world,
      core,
      plant.Blower,
      plant.Furnace.Structure.Cell(0, 2, -4)
    );
  }

  /// <summary>A lit cupola takes its blast off a sound main and none once the main opens, though the blower still
  /// turns.</summary>
  // Fails when a leaking main counts the blower's offer.
  [Fact]
  public void A_cupola_loses_its_blast_when_its_main_opens() {
    var plant = new CupolaPlant();
    TestWorld world = plant.Rig.World;
    Live(world, plant.Rig.Furnace, WarmSeconds);
    plant.Rig.BlowIn();
    Live(world, plant.Rig.Furnace, WarmSeconds);

    AssertLosesItsBlast(
      world,
      plant.Rig.Furnace,
      plant.Blower,
      plant.Rig.Structure.Cell(0, 2, -2)
    );
  }
}
