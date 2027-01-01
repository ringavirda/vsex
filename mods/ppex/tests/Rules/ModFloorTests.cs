using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Released;
using Xunit;

namespace PipesAndPowerExpanded.Tests;

/// <summary>ppex runs on the exlib its <c>modinfo.json</c> asks for: see <see cref="ModFloor"/>.</summary>
[GuardOf(typeof(ModFloor), nameof(ModFloor.Faults))]
public class ModFloorTests {
  // Fails when ppex uses a member newer than its floor, or its floor is neither released nor the tree's version.
  [Fact]
  public void The_floor_has_every_member_of_exlib_ppex_uses() {
    IReadOnlyList<string> faults = ModFloor.Faults(
      "ppex",
      typeof(PipesAndPowerExpandedModSystem).Assembly
    );
    Assert.True(faults.Count == 0, string.Join('\n', faults));
  }

  private static readonly IReadOnlyList<string> Uses = Premise.NotEmpty(
    ModFloor.Uses(typeof(PipesAndPowerExpandedModSystem).Assembly),
    "members of exlib ppex uses"
  );

  // Fails when a released floor is read from the tree's records in place of its tag's.
  [Fact]
  [PlantedDefect(typeof(ModFloor), nameof(ModFloor.Faults))]
  public void A_member_a_released_floor_lacks_is_reported() {
    IEnumerable<string> Before(string tag) {
      Assert.Equal("lib/v1.0.0", tag);
      return ModFloor
        .TreeApi()
        .Where(l =>
          !l.Contains("ExOrientation.RotateFacing(", StringComparison.Ordinal)
        );
    }

    Assert.Equal(
      [
        "exlib 1.0.0 has no public ExpandedLib.Helpers.ExOrientation.RotateFacing(BlockFacing,Int32):BlockFacing",
      ],
      ModFloor.Faults("1.0.0", "1.1.0-dev.1", ["lib/v1.0.0"], Before, Uses)
    );
    Assert.Empty(
      ModFloor.Faults(
        "1.1.0-dev.1",
        "1.1.0-dev.1",
        ["lib/v1.0.0"],
        Before,
        Uses
      )
    );
  }

  // Fails when a floor without a tag is not held to the version of the tree, or a clone without tags passes.
  [Theory]
  [InlineData("1.0.1", "lib/v1.0.0", "neither released nor the tree's 1.1.0")]
  [InlineData("1.1.0", "", "no tag lib/v*")]
  public void A_floor_that_cannot_be_read_is_reported(
    string floor,
    string tag,
    string fault
  ) =>
    Assert.Contains(
      fault,
      Assert.Single(
        ModFloor.Faults(
          floor,
          "1.1.0",
          tag.Split(' ', StringSplitOptions.RemoveEmptyEntries),
          _ => [],
          Uses
        )
      )
    );
}
