using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shipped dies and their jobs, for a world that loads no assets.</summary>
internal static class BenchDies {
  public static void Register(TestWorld world) {
    Register(
      world,
      "iiex:nailcutters",
      BenchDieItemDefinitions.NailMachine,
      "iiex:nailplate"
    );
    Register(
      world,
      "iiex:die-rivet",
      BenchDieItemDefinitions.RivetMachine,
      "iiex:headingrod"
    );
    Register(
      world,
      "iiex:die-bolt",
      BenchDieItemDefinitions.RivetMachine,
      "iiex:smallsquare",
      "iiex:stock-smallsquare"
    );
    Register(
      world,
      "iiex:threaddie-steel",
      BenchDieItemDefinitions.BoltCutterMachine,
      "iiex:boltblank"
    );
  }

  /// <summary>Registers the die item <paramref name="die"/>, and in <see cref="JobRegistry.Shared"/>, which
  /// <see cref="BlockEntityFastenerBench.PartWorkedBench"/> reads, a job for each of <paramref name="inputs"/> no job of
  /// the bench takes yet: the shipped one, else one that names <paramref name="die"/>.</summary>
  public static void Register(
    TestWorld world,
    string die,
    string machine,
    params string[] inputs
  ) {
    world.RegisterItem(die);
    string key = BenchDieItemDefinitions.JobMachineKey(machine);
    JobRegistry shipped = BenchJobs.Shipped();
    JobRegistry shared = JobRegistry.Shared;
    shared.ReplaceSchema(new StrokesWork());
    if (shared.Machine(key) == null)
      Assert.Null(shared.DefineMachine(shipped.Machine(key)!));
    foreach (string input in inputs) {
      if (shared.JobsOf(key).Any(j => j.Inputs[0].Code == input))
        continue;
      if (
        shipped.JobsOf(key).FirstOrDefault(j => j.Inputs[0].Code == input) is { } job
      )
        Assert.Empty(shared.Contribute([job]));
      else
        BenchJobs.Add(shared, die, machine, input, "iiex:product");
    }
  }
}
