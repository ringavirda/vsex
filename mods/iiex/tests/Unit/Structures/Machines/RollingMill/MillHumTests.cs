using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The pitch the rolling mill's rumble takes from the run that drives it.</summary>
public class MillHumTests {
  // Fails when the pitch is a fixed value: the nominal speed would not give 1 and a faster run would not rise.
  [Theory]
  [InlineData(BlockEntityRollingMill.NominalRunRadS, 1f)]
  [InlineData(BlockEntityRollingMill.NominalRunRadS * 1.2f, 1.2f)]
  [InlineData(BlockEntityRollingMill.NominalRunRadS * 0.8f, 0.8f)]
  public void The_rumble_pitch_follows_the_run_speed(
    float speedRadS,
    float pitch
  ) {
    Assert.Equal(pitch, BlockEntityRollingMill.RumblePitch(speedRadS), 3);
  }

  // Fails when the sign is not ignored: a reversed run would drop to the floor.
  [Fact]
  public void A_reversed_run_hums_as_the_forward_run_does() {
    float forward = BlockEntityRollingMill.RumblePitch(3f);

    Assert.Equal(forward, BlockEntityRollingMill.RumblePitch(-3f), 4);
  }

  // Fails when the pitch is not held within the hum's 0.6 to 1.4 range.
  [Fact]
  public void A_stopped_or_racing_run_stays_within_the_hum_range() {
    Assert.Equal(0.6f, BlockEntityRollingMill.RumblePitch(0f), 3);
    Assert.Equal(1.4f, BlockEntityRollingMill.RumblePitch(50f), 3);
  }
}
