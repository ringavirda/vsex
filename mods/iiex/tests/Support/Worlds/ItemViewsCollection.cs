using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Serializes the tests that load the whole game, whose asset load empties every
/// per-world registry for the process.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class ItemViewsCollection {
  public const string Name = "ItemViews";

  /// <summary>Loads the game with iiex as <see cref="TestWorld.LoadAsGame"/>, clears the metals the load
  /// registered and re-seeds the registries it emptied, so the other tests read what <c>ModuleInit</c>
  /// seeded. The caller disposes the world.</summary>
  internal static TestWorld LoadIiex() {
    var world = new TestWorld();
    var watch = Stopwatch.StartNew();
    try {
      world.LoadAsGame([RepoPaths.Mod("iiex")]);
    } finally {
      Reseed();
    }
    LogLoad("load", watch.Elapsed.TotalSeconds);
    return world;
  }

  /// <summary>Appends <c>pid, what, seconds, caller</c> as a tab-separated line to the file named by
  /// <c>IIEX_LOAD_LOG</c>; does nothing when it is unset. The caller is the type of the first frame
  /// outside this class and the recipe loader.</summary>
  internal static void LogLoad(string what, double seconds) {
    string? path = Environment.GetEnvironmentVariable("IIEX_LOAD_LOG");
    if (string.IsNullOrEmpty(path))
      return;
    string caller =
      new StackTrace()
        .GetFrames()
        .Select(f => f.GetMethod())
        .Where(m => m?.DeclaringType != null)
        .Select(m => (m!.DeclaringType!.DeclaringType ?? m.DeclaringType)!)
        .FirstOrDefault(t =>
          t != typeof(ItemViewsCollection) && t.Name != "CraftWalkGuards"
        )
        ?.Name
      ?? "?";
    File.AppendAllText(
      path,
      $"{Environment.ProcessId}\t{what}\t{seconds:F2}\t{caller}\n"
    );
  }

  /// <summary>Appends <c>dirty, class, code, field</c>, separated by spaces, as a line to the file named by
  /// <c>IIEX_LOAD_LOG</c>; does nothing when it is unset.</summary>
  internal static void LogDirty(string user, string what) {
    string? path = Environment.GetEnvironmentVariable("IIEX_LOAD_LOG");
    if (!string.IsNullOrEmpty(path))
      File.AppendAllText(path, $"dirty {user} {what}\n");
  }

  /// <summary>Clears the metals a harness load registered and re-seeds the registries it emptied.</summary>
  internal static void Reseed() {
    MetalRegistry.Clear();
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
