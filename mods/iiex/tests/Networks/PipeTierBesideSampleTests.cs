using System;
using ExpandedLib.Testing;
using IronIndustryExpanded.Tests.Setups;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>iiex's pipe tier figures with the RivetedPipes sample loaded after it.</summary>
[Collection(SetupsCollection.Name)]
public class PipeTierBesideSampleTests : IDisposable {
  // Mutation: the sample's tier named "riveted", so it replaces iiex's burst (2.5 atm for 3.5) and logs a
  // replacement warning.
  [Fact]
  public void The_sample_tier_leaves_the_riveted_figures_of_iiex() {
    using TestWorld world = new();
    world.LoadAssets([RepoPaths.Mod("iiex"), RepoPaths.Mod("rivetedpipes")]);

    var pipe = PipeTestWorld.MakePipe();

    Assert.Equal(PipeTestWorld.RivetedTierBurst, pipe.BurstPressure, 3);
    Assert.Equal(IiexValues.RivetedPipeThroughput, pipe.MaxThroughput, 3);
  }

  // The load empties every per-world registry; the other tests read the ones ModuleInit seeded.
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
