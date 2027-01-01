using ExpandedLib.Testing;
using SteelmakingExpanded.BlockStructures.BlastFurnace;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>Anything but air at one tuyere while the other has its blast.</summary>
public class WrongGasTests {
  // Fails when only exhaust counts as a disruption.
  [Theory]
  [InlineData("Steam")]
  [InlineData("Water")]
  [InlineData("Exhaust")]
  public void Another_fluid_at_a_tuyere_puts_the_furnace_out_on_the_grace(
    string medium
  ) {
    var rig = Melting().FeedTuyere(0, medium);

    rig.Tick((int)SmexValues.BfDisruptionGraceSeconds - 1);
    Assert.Equal(BlastFurnaceState.Melting, rig.State);

    rig.Tick();
    Assert.Equal(BlastFurnaceState.Idle, rig.State);
  }

  // Fails when a tuyere is drawn from whatever its run holds.
  [Theory]
  [InlineData("Steam")]
  [InlineData("Exhaust")]
  public void Only_air_is_drawn_into_the_melt(string medium) {
    var rig = Melting().FeedTuyere(0, medium);

    rig.Tick(3);

    Assert.Equal(rig.AirRequested / 2f, rig.AirDrawn, 2);
  }

  // Fails when an empty run counts as a wrong gas.
  [Fact]
  public void An_empty_tuyere_is_no_disruption() {
    var rig = Melting().FeedTuyere(0, "");

    rig.Tick(3);

    Assert.Equal(0f, rig.ExtinguishSeconds);
  }

  private static BlastFurnaceRig Melting() =>
    new BlastFurnaceRig()
      .FeedBlast()
      .SetState(BlastFurnaceState.Melting)
      .SetTemp(SmexValues.BfBoostedMaxTemp);
}
