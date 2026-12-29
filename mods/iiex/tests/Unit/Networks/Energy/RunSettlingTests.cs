using IronIndustryExpanded.BlockNetworkEnergy;
using Xunit;

namespace IronIndustryExpanded.Tests;

public class RunSettlingTests {
  // Fails when Shows compares signed speeds: a coast-down through the other sense reads as a gap or as none.
  [Fact]
  public void Shows_CoastDownAboveTheGap() {
    Assert.True(RunSettling.Shows(-3.13f, -1.85f));
    Assert.False(RunSettling.Shows(1.86f, 1.85f));
    Assert.False(RunSettling.Shows(1.85f, float.NaN));
    Assert.True(RunSettling.Shows(1.0f, 1.21f));
    Assert.False(RunSettling.Shows(1.0f, 1.20f));
  }
}
