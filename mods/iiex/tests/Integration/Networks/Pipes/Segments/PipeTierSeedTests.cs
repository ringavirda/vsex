using System;
using ExpandedLib.Testing;
using IronIndustryExpanded.Tests.Setups;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pipe tiers seeded after a harness load, which empties the pipe registries.</summary>
[Collection(SetupsCollection.Name)]
public class PipeTierSeedTests : IDisposable {
  // Mutations: (a) SeedTiers registers cast by its own lambda, failing on the 'cast' replacement warning;
  // (b) SeedTiers skips the rolled burst, failing on the reading (the 5 atm default, not 12).
  [Fact]
  public void Seed_after_a_load_reads_rolled_burst_and_logs_nothing() {
    using TestWorld world = new();
    world.LoadAssets(RepoPaths.Mod("iiex"));
    PipeTestWorld.SeedTiers();

    var pipe = PipeTestWorld.MakePipe("hadfield");

    Assert.Equal(PipeTestWorld.RolledTierBurst, pipe.BurstPressure, 3);
  }

  // The load above empties every per-world registry; the other tests read the ones ModuleInit seeded.
  public void Dispose() {
    MaterialRoleSeeds.SeedIiexDefaults();
    FuelBedSeeds.SeedIiexFuels();
    FuelRoleProbe.Register();
    StockFormSeeds.SeedIiexStockForms();
    ProcessRouteSeeds.SeedIiexRoutes();
    CastingJobSeeds.SeedShared();
    MoldFitSeeds.SeedIiexMoldFits();
    PipeTestWorld.SeedTiers();
  }
}
