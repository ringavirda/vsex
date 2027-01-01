using ExpandedLib.Testing;
using SteelmakingExpanded.BlockStructures.BlastFurnace;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>The melt near a full reservoir: a cycle runs only while all its iron and slag fit.</summary>
public class LastMeltCycleTests {
  private static BlastFurnaceRig AtTheCycle(float iron, float slag) =>
    new BlastFurnaceRig()
      .FeedBlast()
      .SetState(BlastFurnaceState.Melting)
      .SetTemp(SmexValues.BfBoostedMaxTemp)
      .SetMoltenIron(iron)
      .SetMoltenSlag(slag)
      .SetMeltSeconds(SmexValues.BfMeltIntervalSec);

  // Fails when the stop is the full reservoir alone, for the iron or for the slag.
  [Theory]
  [InlineData(1f, 0f)]
  [InlineData(0f, 1f)]
  public void A_cycle_that_does_not_fit_waits_and_the_readout_says_so(
    float ironOver,
    float slagOver
  ) {
    float iron =
      SmexValues.BfMaxMoltenIron - SmexValues.BfIronPerMeltCycle + ironOver;
    float slag =
      SmexValues.BfMaxMoltenSlag - SmexValues.BfSlagPerMeltCycle + slagOver;
    var rig = AtTheCycle(iron, slag);
    int burden = rig.HearthBurden;

    rig.Tick(5);

    Assert.Equal(burden, rig.HearthBurden);
    Assert.Equal(iron, rig.MoltenIron);
    Assert.Equal(slag, rig.MoltenSlag);
    Assert.Contains("smex:bf-info-reservoirfull", rig.Info());
  }

  // Fails when a cycle that fills the reservoir to the brim waits too.
  [Fact]
  public void A_cycle_that_just_fits_runs() {
    var rig = AtTheCycle(
      SmexValues.BfMaxMoltenIron - SmexValues.BfIronPerMeltCycle,
      SmexValues.BfMaxMoltenSlag - SmexValues.BfSlagPerMeltCycle
    );

    rig.Tick();

    Assert.Equal(SmexValues.BfMaxMoltenIron, rig.MoltenIron);
    Assert.Equal(SmexValues.BfMaxMoltenSlag, rig.MoltenSlag);
  }
}
