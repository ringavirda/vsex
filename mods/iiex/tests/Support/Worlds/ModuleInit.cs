using System.Runtime.CompilerServices;
using ExpandedLib.Testing;
using Vintagestory.API.Common;

[assembly: FailOnWarnings]
[assembly: IronIndustryExpanded.Tests.RestoreTestMetals]

namespace IronIndustryExpanded.Tests;

/// <summary>Registers the Vintage Story assembly resolver before any test type is touched by the runner's reflection-based discovery.</summary>
internal static class ModuleInit {
  [ModuleInitializer]
  internal static void Init() {
    VsAssemblyResolver.Register();
    TestLang.Init();
    // Seeds the material-role registry that mixer and furnace-core classification read.
    MaterialRoleSeeds.SeedIiexDefaults();
    // The cast iron parts the cupola melts again, which a world reads off its patterns and jobs.
    CastIronPartSeeds.SeedIiexParts();
    FuelBedSeeds.SeedIiexFuels();
    FuelRoleProbe.Register();
    // Seeds the casting machines and jobs a pattern's specs are read from.
    CastingJobSeeds.SeedShared();
    // Seeds the oversize tool moulds.
    MoldFitSeeds.SeedIiexMoldFits();
    // Seeds the stock forms a piece is read by.
    StockFormSeeds.SeedIiexStockForms();
    // Seeds the stage catalogue the mill reads its stopping points from.
    ProcessRouteSeeds.SeedIiexRoutes();
    // Seeds the pipe tiers' burst, throughput and joint registries.
    PipeTestWorld.SeedTiers();
    // The tools iiex's construction stages name, which a hand-built world has no item for.
    TestWorld.DefaultTools["iiex:trowel-iron"] = null;
    TestWorld.DefaultTools["game:crowbar-iron"] = EnumTool.Crowbar;
  }
}
