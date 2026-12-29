using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shipped stage routes, read off the source tree through
/// <see cref="ExpandedLib.Catalogues.ProcessRouteLoader"/>, the same parser the game uses.</summary>
public static class ProcessRouteSeeds {
  /// <summary>Where iiex ships its catalogue.</summary>
  public static string CataloguePath =>
    Path.Combine(RepoPaths.Assets("iiex"), "config", "processroutes");

  /// <summary>Idempotently loads (clearing first) every shipped iiex route into the shared registry, which is what the
  /// mill reads through <c>MillSchedule.For</c>.</summary>
  public static void SeedIiexRoutes() {
    ProcessRouteRegistry.Shared.Clear();
    List<string> errors = ProcessRouteLoader.Load(Files());
    Assert.True(
      errors.Count == 0,
      "The shipped stage catalogue does not load:\n    "
        + string.Join("\n    ", errors)
    );
  }

  /// <summary>Every shipped catalogue file, as the <c>(source, json)</c> pairs the loader takes.</summary>
  public static List<(string Source, string Json)> Files() {
    string root = CataloguePath;
    return
    [
      .. Directory
        .EnumerateFiles(root, "*.json")
        .OrderBy(p => p, System.StringComparer.Ordinal)
        .Select(path =>
          ($"iiex:{Path.GetFileName(path)}", File.ReadAllText(path))
        ),
    ];
  }

  /// <summary>Every shipped route, parsed. Throws if one does not parse.</summary>
  public static List<ProcessRoute> Shipped() {
    List<ProcessRoute> routes = ProcessRouteLoader.Parse(
      Files(),
      out List<string> errors
    );
    Assert.True(
      errors.Count == 0,
      "The shipped stage catalogue does not parse:\n    "
        + string.Join("\n    ", errors)
    );
    return routes;
  }
}
