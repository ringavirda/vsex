using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every step a machine does on a gear blank or one of its intermediates has a bench route from the same
/// input to the same output.</summary>
[Collection(ItemViewsCollection.Name)]
public class GearChainTests : IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  private readonly WorkbenchSequenceTests.BenchWorld _shared;

  public GearChainTests(WorkbenchSequenceTests.BenchWorld shared) {
    _shared = shared;
  }

  private static IEnumerable<(
    string Machine,
    string Input,
    string Output
  )> Jobs() =>
    MachiningJobFiles.All.Select(j => (j.Machine, j.Input, j.Output));

  private static bool OfGearChain(string code) =>
    code.Contains("gear") || code.Contains("pinion");

  private bool HasBenchRoute(string input, string output) {
    IWorldAccessor world = _shared.World.World;
    Item? item = world.GetItem(new AssetLocation(input));
    if (item == null)
      return false;
    return ViceRoutes
      .Offered(world, new ItemStack(item))
      .Any(r => r.Output.Code.ToString() == output);
  }

  // Fails when a machine job on a gear blank or an intermediate of a gear chain has no bench route from the same input
  // to the same output (mutant: the cast L16 blank's eye route removed).
  [Fact]
  public void Every_machine_step_of_a_gear_chain_has_a_bench_route() {
    List<string> missing =
    [
      .. Jobs()
        .Where(j => OfGearChain(j.Input) || OfGearChain(j.Output))
        .Where(j => !HasBenchRoute(j.Input, j.Output))
        .Select(j => $"{j.Machine}: {j.Input} -> {j.Output}"),
    ];

    Assert.True(missing.Count == 0, string.Join("; ", missing));
  }

  // Fails when the gear chain jobs found are fewer than the chains drawn: a guard that matches no job passes on
  // nothing (mutant: the name filter narrowed to "pinion").
  [Fact]
  public void The_guard_reaches_every_gear_chain_job() {
    Assert.True(
      Jobs().Count(j => OfGearChain(j.Input) || OfGearChain(j.Output)) >= 12
    );
  }
}
