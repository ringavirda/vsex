using System;
using System.Collections.Generic;
using System.IO;
using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>Runs every setup file under <c>tests/EndToEnd/live/setups</c> in the harness and compares its
/// recording with the one under <c>tests/EndToEnd/Recordings</c>.</summary>
[Collection(LoadedGame.Name)]
public class BaggeSetupTests : IDisposable {
  private static readonly string Tests = Path.Combine(
    RepoPaths.Root,
    "mods",
    "bbm",
    "tests",
    "EndToEnd"
  );

  private static readonly string Folder = Path.Combine(Tests, "live", "setups");

  private static readonly SetupRunOptions Options = new() {
    ModFolder = id =>
      id is "iiex" or "bbm"
        ? Path.Combine(RepoPaths.Root, "mods", id)
        : throw new KeyNotFoundException(id),
    Recordings = Path.Combine(Tests, "Recordings"),
    ExlibVersion = "0.9.0",
    // Without the roles the furnace's charging box refuses every fuel.
    AfterLoad = world => MaterialRoleLoader.Load(world.Api),
  };

  public static IEnumerable<object[]> Rows() => SetupCases.In(Folder);

  [SetupTheory, MemberData(nameof(Rows))]
  public void Case(SetupCaseRow row) => SetupCases.Run(row, Options);

  [Fact]
  public void Every_live_only_setup_says_why_it_runs_live() =>
    Assert.Empty(SetupLiveTags.Untagged(Folder));

  // A setup's load empties the registries the loaded game of the other tests holds.
  public void Dispose() {
    GameWorlds.Release();
    GC.SuppressFinalize(this);
  }
}
