using IronIndustryExpanded.Tests;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the pipe-tier constants that <c>PipeTestWorld</c> restates, independent of iiex config.</summary>
public class PipeBurstParityTests {
  [Fact]
  public void The_shared_fixture_seeds_the_shipped_cast_tier_burst_rating() {
    // The fixture constant is the expected side; it must track the config.
    Assert.Equal(
      PipeTestWorld.CastTierBurst,
      1f + IiexValues.CastPipeBurstPressure,
      3
    );
  }

  [Fact]
  public void The_shared_fixture_seeds_the_shipped_cast_tier_throughput() {
    Assert.Equal(
      PipeTestWorld.CastTierThroughput,
      IiexValues.CastPipeThroughput,
      3
    );
  }
}
