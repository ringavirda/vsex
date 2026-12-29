using System;
using System.Collections.Generic;
using System.IO;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests.Setups;

/// <summary>Resolves every name of every setup file under <c>tests/EndToEnd/live/setups</c>, parked ones included,
/// against one loaded world; plays nothing.</summary>
[Collection(SetupsCollection.Name)]
public class SetupStartTests(SetupStartTests.Loaded loaded)
  : IClassFixture<SetupStartTests.Loaded> {
  private static readonly string Folder = Path.Combine(
    RepoPaths.Root,
    "mods",
    "iiex",
    "tests",
    "EndToEnd",
    "live",
    "setups"
  );

  /// <summary>The world the rows share.</summary>
  public sealed class Loaded : IDisposable {
    internal SetupStarts Starts { get; } =
      SetupStarts.Load(Folder, IiexSetupTests.Options);

    /// <summary>Re-seeds the registries the load emptied, which the other tests read.</summary>
    public void Dispose() {
      Starts.Dispose();
      ItemViewsCollection.Reseed();
    }
  }

  public static IEnumerable<object[]> Rows() => SetupStarts.Rows(Folder);

  [Theory, MemberData(nameof(Rows))]
  public void Setup_can_start(string setup) {
    IReadOnlyList<string> faults = loaded.Starts.Faults(
      Path.Combine(Folder, setup + ".json")
    );
    Assert.True(faults.Count == 0, string.Join("\n", faults));
  }
}
