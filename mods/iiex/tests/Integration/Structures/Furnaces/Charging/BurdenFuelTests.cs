using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Burden is a fuel-less charge: a vanilla firepit refuses it.</summary>
public class BurdenFuelTests {
  [Collection(SharedIiex.Name)]
  public class InTheLoadedGame(SharedIiex shared) {
    [Fact]
    public void Burden_has_no_burn_temperature_and_no_burn_duration() {
      Item burden = shared.World.World.GetItem(
        new AssetLocation("iiex:burden")
      );

      Assert.NotNull(burden);
      Assert.Equal(0, burden.CombustibleProps?.BurnTemperature ?? 0);
      Assert.Equal(0f, burden.CombustibleProps?.BurnDuration ?? 0f);
    }
  }
}
