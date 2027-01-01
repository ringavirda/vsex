using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Released;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>iiex runs on the exlib its <c>modinfo.json</c> asks for: see <see cref="ModFloor"/>.</summary>
[GuardOf(typeof(ModFloor), nameof(ModFloor.Faults))]
public class ModFloorTests {
  // Fails when iiex uses a member newer than its floor, or its floor is neither released nor the tree's version.
  [Fact]
  public void The_floor_has_every_member_of_exlib_iiex_uses() {
    IReadOnlyList<string> faults = ModFloor.Faults(
      "iiex",
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    Assert.True(faults.Count == 0, string.Join('\n', faults));
  }

  private static readonly IReadOnlyList<string> Uses = Premise.NotEmpty(
    ModFloor.Uses(typeof(IronIndustryExpandedModSystem).Assembly),
    "members of exlib iiex uses"
  );

  // Fails when a member the floor lacks is not reported, or a floor that has them all is.
  [Fact]
  [PlantedDefect(typeof(ModFloor), nameof(ModFloor.Faults))]
  public void A_member_the_floor_lacks_is_reported() {
    string lacking = Uses[0];
    Assert.Equal(
      [$"exlib 1.0.0 has no public {lacking}"],
      ModFloor.Faults(
        "1.0.0",
        "1.1.0",
        ["lib/v1.0.0"],
        _ => ModFloor.TreeApi().Where(l => !ModFloor.Keys(l).Contains(lacking)),
        Uses
      )
    );
    Assert.Empty(
      ModFloor.Faults(
        "1.0.0",
        "1.1.0",
        ["lib/v1.0.0"],
        _ => ModFloor.TreeApi(),
        Uses
      )
    );
  }
}
