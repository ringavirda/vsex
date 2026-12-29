using System.Diagnostics;
using ExpandedLib.FastForwarding;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>A member that takes part in a plant's group by reading its core, and counts the base steps it is given.</summary>
internal sealed class StepCounter : BlockEntity {
  private readonly BlockPos _reads;

  public int Steps;

  public StepCounter(BlockPos reads) {
    _reads = reads;
    Behaviors.Add(new BEBehaviorFastForward(this, Step, 1000));
  }

  private void Step(float dt) {
    this.BlockEntityAt<BlockEntity>(_reads);
    Steps++;
  }
}

/// <summary>What one base step of a plant's group costs in a replay: a measurement the report reads, not a gate.</summary>
public class ReplayCostTests(ITestOutputHelper output) {
  private const double Hours = 1;
  private const int StepsPerHour = 120;

  private double MsPerStep(string group, TestWorld world, BlockPos core) {
    var counter = new StepCounter(core) { Pos = core.AddCopy(7, 0, 7) };
    world.Place(
      counter.Pos,
      TestBlocks.Configure(new Block(), "test:stepcounter", 91),
      counter
    );
    world.Initialize(counter);
    world.FireBlockEntityTicks();
    world.Tick();

    world.AdvanceHours(Hours / 4);
    world.Tick();
    int before = counter.Steps;

    world.AdvanceHours(Hours);
    var clock = Stopwatch.StartNew();
    world.Tick();
    clock.Stop();

    int steps = counter.Steps - before;
    Assert.InRange(
      steps,
      (int)(Hours * StepsPerHour) - 1,
      (int)(Hours * StepsPerHour) + 1
    );
    double ms = clock.Elapsed.TotalMilliseconds / steps;
    output.WriteLine($"replay cost: {group} {ms:F3} ms/step");
    return ms;
  }

  // Fails when the replay does not give the group's members their steps, so the cost divides by a count of nothing.
  [Fact]
  public void The_steam_plants_base_step_is_measured() {
    var plant = new PlantGroupTests.SteamPlant();
    plant.Scene.Step(6);

    double ms = MsPerStep(
      "steam plant",
      plant.Scene.World,
      plant.Boiler.Be.Pos
    );

    Assert.True(ms > 0);
  }

  // Fails when the replay does not give the group's members their steps, so the cost divides by a count of nothing.
  [Fact]
  public void The_cold_blast_plants_base_step_is_measured() {
    var plant = new BlastPlant();
    plant.Run(5);

    double ms = MsPerStep(
      "cold blast plant",
      plant.Furnace.World,
      plant.Furnace.Core.Pos
    );

    Assert.True(ms > 0);
  }
}
