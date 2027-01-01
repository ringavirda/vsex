using System;
using System.Collections.Generic;
using System.IO;
using ExpandedLib.Testing;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>Apart from the tests that hold registries of their own, which a setup's load empties.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SetupCollection {
  public const string Name = "setups";
}

/// <summary>Runs every setup file under <c>tests/EndToEnd/live/setups</c> in the harness and compares its
/// recording with the one under <c>tests/EndToEnd/Recordings</c>.</summary>
[Collection(SetupCollection.Name)]
public class SmexSetupTests : IDisposable {
  private static readonly string Mods = Path.Combine(RepoPaths.Root, "mods");

  private static readonly string Tests = Path.Combine(
    Mods,
    "smex",
    "tests",
    "EndToEnd"
  );

  private static readonly string Folder = Path.Combine(Tests, "live", "setups");

  private static readonly SetupRunOptions Options = new() {
    ModFolder = id =>
      id is "ppex" or "smex"
        ? Path.Combine(Mods, id)
        : throw new KeyNotFoundException(id),
    Recordings = Path.Combine(Tests, "Recordings"),
    ExlibVersion = "0.9.1",
  };

  public static IEnumerable<object[]> Rows() => SetupCases.In(Folder);

  [SetupTheory, MemberData(nameof(Rows))]
  public void Case(SetupCaseRow row) => SetupCases.Run(row, Options);

  // A setup's load empties the registries the loaded game of the other tests holds.
  public void Dispose() {
    GameWorlds.Release();
    GC.SuppressFinalize(this);
  }
}
