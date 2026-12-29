using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The progress a client draws between two syncs of a cut.</summary>
public class FeedCarryTests {
  private const float Frame = 0.05f;

  private static float Run(FeedCarry carry, int frames) {
    float drawn = 0f;
    for (int i = 0; i < frames; i++) {
      carry.Tick(Frame);
      drawn = carry.Advance();
    }
    return drawn;
  }

  // Fails when the carry does not move with the rate: two frames after a sync draw the same progress (mutant: the rate
  // term dropped from Advance).
  [Fact]
  public void Frames_between_syncs_draw_further_each_time() {
    var carry = new FeedCarry();
    carry.Synced(0.2f, 0.1f);

    float first = Run(carry, 1);
    float second = Run(carry, 1);

    Assert.Equal(0.2f + 0.1f * Frame, first, 4);
    Assert.Equal(0.2f + 0.1f * 2 * Frame, second, 4);
  }

  // Fails when the drawing runs on past the lead two cut ticks allow (mutant: the ahead cap dropped from Advance).
  [Fact]
  public void The_carry_stops_a_half_second_ahead_of_the_sync() {
    var carry = new FeedCarry();
    carry.Synced(0.2f, 0.1f);

    Assert.Equal(0.2f + 0.1f * FeedCarry.DrawAheadSeconds, Run(carry, 100), 4);
  }

  // Fails when a sync that reads under what was drawn pulls the drawing back (mutant: the max with the last drawn
  // progress dropped from Advance).
  [Fact]
  public void A_sync_under_the_drawn_progress_does_not_pull_it_back() {
    var carry = new FeedCarry();
    carry.Synced(0.2f, 0.4f);
    float ahead = Run(carry, 100);

    carry.Synced(0.3f, 0.4f);

    Assert.Equal(0.4f, ahead, 4);
    Assert.Equal(ahead, Run(carry, 1), 4);
  }

  // Fails when the release of the lever, which syncs the rate as 0, draws the progress back to the synced one (mutant:
  // Advance returns the synced progress while the rate is 0).
  [Fact]
  public void A_release_does_not_jump_back() {
    var carry = new FeedCarry();
    carry.Synced(0.2f, 0.4f);
    float ahead = Run(carry, 100);

    carry.Synced(0.3f, 0f);

    Assert.True(Run(carry, 1) >= ahead);
  }

  // Fails when a reset leaves the drawing at the last piece's progress (mutant: Reset does nothing).
  [Fact]
  public void A_reset_starts_the_next_piece_from_nothing() {
    var carry = new FeedCarry();
    carry.Synced(0.8f, 0.1f);
    Run(carry, 100);

    carry.Reset();
    carry.Synced(0f, 0f);

    Assert.Equal(0f, Run(carry, 1), 4);
  }

  // Fails when the glide home does not take the seconds it is given (mutant: Lower subtracts dt without dividing by
  // the seconds).
  [Fact]
  public void Lower_runs_a_full_cut_home_in_the_seconds_given() {
    var carry = new FeedCarry();
    carry.Synced(1f, 0f);
    carry.Advance();

    float half = carry.Lower(0.75f, 1.5f);
    float home = carry.Lower(1f, 1.5f);

    Assert.Equal(0.5f, half, 4);
    Assert.Equal(0f, home, 4);
  }
}
