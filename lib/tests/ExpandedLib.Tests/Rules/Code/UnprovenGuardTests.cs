using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Every guard class in <see cref="LibTree.GuardFolders"/> calls a proven check through
/// <see cref="GuardOfAttribute"/> or proves its own rule with a planted defect.</summary>
[GuardOf(typeof(PlantedDefects), nameof(PlantedDefects.Unproven))]
[GuardOf(typeof(FindingLists), nameof(FindingLists.Assert))]
public class UnprovenGuardTests {
  // Fails when a guard gains neither a [GuardOf] nor a planted test of its own rule.
  [Fact]
  public void No_guard_is_Unproven() {
    FindingLists.Assert(
      [
        .. LibTree.GuardFolders.SelectMany(d =>
          PlantedDefects.Unproven(typeof(UnprovenGuardTests).Assembly, d)
        ),
      ],
      new Dictionary<string, string>(),
      new Dictionary<string, string>()
    );
  }
}
