using System.Collections.Generic;
using System.IO;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;

namespace IronIndustryExpanded.Tests;

/// <summary>Seeds <see cref="StockFormRegistry.Shared"/> from <c>assets/iiex/config/stockforms/iiex.json</c>.
/// Called from a test assembly's module initializer and again after anything that empties the registry; idempotent.</summary>
public static class StockFormSeeds {
  /// <summary>The shipped file.</summary>
  public static string FilePath =>
    Path.Combine(RepoPaths.Assets("iiex"), "config", "stockforms", "iiex.json");

  /// <summary>Replaces the shared registry's contents with iiex's forms and feedstock.</summary>
  public static void SeedIiexStockForms() {
    List<string> errors = StockFormLoader.Load([
      ("iiex:config/stockforms/iiex.json", File.ReadAllText(FilePath)),
    ]);
    if (errors.Count > 0)
      throw new InvalidDataException(string.Join("; ", errors));
  }
}
