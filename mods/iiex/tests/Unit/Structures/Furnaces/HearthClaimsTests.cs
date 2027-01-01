using System;
using System.Linq;
using IronIndustryExpanded.Structures.Furnaces;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The register of cells hearth parts claim.</summary>
public class HearthClaimsTests {
  private const EnumAppSide Side = EnumAppSide.Server;

  private static BlockPos Site(int n) => new(100 * n, 10, 0);

  private static (Vec3i At, int Value)[] Row(int from, int count) =>
    [.. Enumerable.Range(from, count).Select(x => (new Vec3i(x, 0, 0), x))];

  // Fails when a hearth claimed again keeps the cells its new claim leaves out, or loses those it still names.
  [Fact]
  public void A_second_claim_replaces_the_first() {
    var claims = new HearthClaims<int>();
    claims.Claim(Side, Site(1), Row(0, 3));
    claims.Claim(Side, Site(1), Row(2, 3));

    Assert.Equal(
      ["", "", "2", "3", "4"],
      Enumerable
        .Range(0, 5)
        .Select(x =>
          string.Join(",", claims.At(Side, Site(1).AddCopy(x, 0, 0)))
        )
    );
  }

  // Fails when a release takes another hearth's claim of the cell, or names no cell it held.
  [Fact]
  public void A_shared_cell_stays_the_other_hearths() {
    var claims = new HearthClaims<int>();
    BlockPos second = Site(1).AddCopy(1, 0, 0);
    claims.Claim(Side, Site(1), Row(0, 2));
    claims.Claim(Side, second, Row(0, 2));
    Assert.Equal([1, 0], claims.At(Side, second));

    Assert.Equal(2, claims.Release(Side, Site(1)).Count);

    Assert.Equal([0], claims.At(Side, second));
    Assert.Empty(claims.At(Side, Site(1)));
    Assert.Empty(claims.Release(Side, Site(1)));
  }

  // Fails when a claim or a release writes the cells of the hearths already claimed.
  [Fact]
  public void A_claim_costs_the_same_beside_many_hearths() {
    var claims = new HearthClaims<int>();
    long alone = Cost();
    for (int n = 1; n <= 500; n++)
      claims.Claim(Side, Site(n), Row(0, 96));

    Assert.InRange(Cost(), 1, 2 * alone);

    // The least of several: a claim that grows the register pays for that once.
    long Cost() =>
      Enumerable
        .Range(0, 5)
        .Min(_ => {
          long before = GC.GetAllocatedBytesForCurrentThread();
          claims.Claim(Side, Site(0), Row(0, 96));
          claims.Release(Side, Site(0));
          return GC.GetAllocatedBytesForCurrentThread() - before;
        });
  }
}
