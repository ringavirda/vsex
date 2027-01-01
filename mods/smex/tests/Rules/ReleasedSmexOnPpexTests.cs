using System;
using System.IO;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Released;
using PipesAndPowerExpanded;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>A player may update ppex before smex, so what the released smex uses of ppex has to stay as it
/// was: released-smex-uses-ppex.txt lists it.</summary>
public class ReleasedSmexOnPpexTests {
  private static string Record =>
    Path.Combine(
      RepoPaths.Root,
      "mods",
      "smex",
      "tests",
      "Rules",
      "released-smex-uses-ppex.txt"
    );

  // Fails when a member of ppex the released smex calls is renamed or made internal.
  [Fact]
  public void What_the_released_smex_uses_of_ppex_still_resolves() {
    if (Environment.GetEnvironmentVariable("PPEX_RELEASED_MODS") is { } mods)
      ReleasedModsUse.Write(
        mods,
        "PipesAndPowerExpanded",
        nameof(ReleasedSmexOnPpexTests),
        "PPEX_RELEASED_MODS",
        Record
      );

    string[][] lines = ReleasedModsCheck.Read(Record);
    Assert.Contains(lines, l => l[0] == "smex" && l[1] == "method");

    var broken = new ReleasedModsCheck(
      typeof(PipesAndPowerExpandedModSystem).Assembly
    ).Broken(lines);
    Assert.True(broken.Count == 0, string.Join('\n', broken));
  }
}
