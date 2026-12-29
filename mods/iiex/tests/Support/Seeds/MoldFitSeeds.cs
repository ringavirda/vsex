using System.Collections.Generic;
using System.IO;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;

namespace IronIndustryExpanded.Tests;

/// <summary>Seeds <see cref="MoldFitRegistry.Shared"/> from <c>assets/iiex/config/moldfits/iiex.json</c>.
/// Called from a test assembly's module initializer and again after anything that empties the registry; idempotent.</summary>
public static class MoldFitSeeds {
  /// <summary>Clears the shared registry and contributes iiex's oversize moulds as the shipped file declares them.</summary>
  public static void SeedIiexMoldFits() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "config",
      "moldfits",
      "iiex.json"
    );
    MoldFitRegistry.Shared.Clear();
    List<string> errors = MoldFitLoader.Load([
      ("iiex.json", File.ReadAllText(path)),
    ]);
    if (errors.Count > 0)
      throw new InvalidDataException(string.Join("; ", errors));
  }
}
