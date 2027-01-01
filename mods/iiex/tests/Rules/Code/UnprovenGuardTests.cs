using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every guard class in the rule folders of iiex's tests calls a proven check through
/// <see cref="GuardOfAttribute"/> or proves its own rule with a planted defect.</summary>
[GuardOf(typeof(PlantedDefects), nameof(PlantedDefects.Unproven))]
[GuardOf(typeof(FindingLists), nameof(FindingLists.Assert))]
public class UnprovenGuardTests {
  /// <summary>Guard file, and why it names no type in this build.</summary>
  private static readonly Dictionary<string, string> Allowed = new() {
    ["MegablockBoxGuards.Refits"] =
      "holds the refit half of MegablockBoxGuards",
  };

  // Fails when a guard gains neither a [GuardOf] nor a planted test of its own rule.
  [Fact]
  public void No_guard_is_Unproven() {
    FindingLists.Assert(
      [
        .. HarnessUseGuards
          .RuleFolders.SelectMany(folder =>
            PlantedDefects.Unproven(typeof(UnprovenGuardTests).Assembly, folder)
          )
          .Where(f =>
            !HarnessUseGuards.NotGuards.Contains(f.Split(':')[0] + ".cs")
          ),
      ],
      Allowed,
      new Dictionary<string, string>(),
      f => f.Split(':')[0]
    );
  }
}
