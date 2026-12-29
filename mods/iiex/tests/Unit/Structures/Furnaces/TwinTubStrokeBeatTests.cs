using ExpandedLib.Industry.MechanicalPower;
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The twin-tub blower puffs once each time the drawn cycle crosses a delivery frame, in either direction.</summary>
public class TwinTubStrokeBeatTests {
  private const int Frames = 60;
  private static readonly float[] Deliveries = [0f, 30f];

  private static int Puffs(
    float from,
    float to,
    float stepFrames,
    float[] deliveries
  ) {
    int puffs = 0;
    float last = from;
    int steps = (int)System.Math.Round(System.Math.Abs(to - from) / stepFrames);
    float sign = to >= from ? 1f : -1f;
    for (int i = 1; i <= steps; i++) {
      float cur = ((from + sign * stepFrames * i) % Frames + Frames) % Frames;
      if (
        BlockEntityTwinTubMPBlower.CrossedDelivery(
          last,
          cur,
          Frames,
          deliveries
        )
      )
        puffs++;
      last = cur;
    }
    return puffs;
  }

  // Fails when the helper tests forward sweeps only.
  [Theory]
  [InlineData(10f, 70f)]
  [InlineData(70f, 10f)]
  public void A_turn_puffs_once_a_delivery_either_way(float from, float to) =>
    Assert.Equal(2, Puffs(from, to, 3f, Deliveries));

  // Fails when StrokesPerTurn differs from the number of delivery frames in the clip.
  [Fact]
  public void A_turn_puffs_as_often_as_the_strokes_a_turn() {
    float oneRpm = 2f * (float)System.Math.PI / 60f / NetworkUnit.RadPerSecond;
    int strokes = (int)
      System.Math.Round(BlockEntityTwinTubMPBlower.StrokesPerMinute(oneRpm));
    Assert.Equal(strokes, BlockEntityTwinTubMPBlower.DeliveryFrames.Length);
    Assert.Equal(
      strokes,
      Puffs(5f, 65f, 1f, BlockEntityTwinTubMPBlower.DeliveryFrames)
    );
  }

  // Fails when the two delivery frames are not half a cycle apart, so the puffs fall unevenly through a turn.
  [Fact]
  public void The_deliveries_are_half_a_turn_apart() =>
    Assert.Equal(
      [13f, 13f + Frames / 2f],
      BlockEntityTwinTubMPBlower.DeliveryFrames
    );

  // Fails when the beat plays on an interval and not on a crossing.
  [Theory]
  [InlineData(5f, 20f)]
  [InlineData(20f, 5f)]
  [InlineData(32f, 58f)]
  public void A_step_clear_of_the_deliveries_is_silent(float last, float cur) =>
    Assert.False(
      BlockEntityTwinTubMPBlower.CrossedDelivery(last, cur, Frames, Deliveries)
    );

  [Theory]
  [InlineData(59f, 1f)]
  [InlineData(1f, 59f)]
  public void A_step_over_the_wrap_crosses_a_delivery_at_zero(
    float last,
    float cur
  ) =>
    Assert.True(
      BlockEntityTwinTubMPBlower.CrossedDelivery(last, cur, Frames, Deliveries)
    );

  // Fails when a step that sweeps two deliveries is not a crossing.
  [Fact]
  public void A_step_over_two_deliveries_is_one_crossing() =>
    Assert.True(
      BlockEntityTwinTubMPBlower.CrossedDelivery(5f, 20f, Frames, [10f, 12f])
    );

  [Fact]
  public void A_step_that_does_not_move_is_silent() =>
    Assert.False(
      BlockEntityTwinTubMPBlower.CrossedDelivery(30f, 30f, Frames, Deliveries)
    );
}
