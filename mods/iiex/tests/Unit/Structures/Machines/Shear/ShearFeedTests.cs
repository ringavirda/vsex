using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using IronIndustryExpanded.Structures.Machines.Shear;
using IronIndustryExpanded.Structures.Machines.Stock;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shear's feed decision: whether a piece offered to the blades is cut, and what a cut
/// costs. Temperature never refuses a cut, only makes it dearer.</summary>
public class ShearFeedTests {
  private const float RollingTemp = 900f;
  private const float ColdMultiplier = 3f; // ShearColdTorqueMultiplier, proposed
  private const int AnyTemper = 0;

  private static StrokeJob Crop(
    float minTorque = 0.2f,
    int count = 2,
    int minTier = 0
  ) =>
    Only(
      ShearStationTests.Holding(
        "iiex:stock-pile2",
        "iiex:squarebar",
        count,
        1.0f,
        "grooved",
        torque: minTorque,
        tier: minTier
      )
    );

  private static StrokeJob Convert() =>
    Only(
      ShearStationTests.Holding(
        "iiex:nailplate",
        "game:metalnailsandstrips",
        4,
        torque: 0.2f
      )
    );

  private static StrokeJob Only(JobRegistry jobs) =>
    StrokeJob.Of(Assert.Single(jobs.Jobs));

  private static WorkPiece Piece(int cropped = 0) =>
    new(Stock.Pile2, 1.0f, 0f, "grooved", cropped);

  private static ShearDecision Offer(
    StrokeJob? job,
    WorkPiece? piece,
    bool hasBladeSet = true,
    int bladeTier = AnyTemper
  ) => ShearFeed.Decide(hasBladeSet, bladeTier, job, piece);

  #region What the machine is missing

  [Fact]
  public void A_bare_machine_cuts_nothing() {
    Assert.Equal(
      ShearVerdict.NoBladeSet,
      Offer(Crop(), Piece(), hasBladeSet: false).Verdict
    );
  }

  [Fact]
  public void A_stage_that_names_no_job_is_not_a_stopping_point() {
    // The route stays open: an undeclared gauge is stock, not a mistake.
    ShearDecision d = Offer(job: null, piece: Piece());

    Assert.Equal(ShearVerdict.NoJob, d.Verdict);
    Assert.Null(d.Job);
  }

  #endregion

  #region What is wrong with the piece

  [Fact]
  public void A_whole_piece_is_cut_and_reports_the_job_that_took_it() {
    StrokeJob job = Crop();
    ShearDecision d = Offer(job, Piece());

    Assert.True(d.Accepted);
    Assert.Same(job, d.Job);
  }

  [Fact]
  public void A_worked_out_piece_is_spent_rather_than_jobless() {
    // The job is right and the piece is finished.
    ShearDecision d = Offer(Crop(count: 2), Piece(cropped: 2));

    Assert.Equal(ShearVerdict.Spent, d.Verdict);
    Assert.NotNull(d.Job);
  }

  [Fact]
  public void The_piece_is_cut_until_the_last_crop_and_refused_after_it() {
    // Two crops means two strokes: the second is taken and the third has nothing left to take.
    for (int taken = 0; taken < 2; taken++)
      Assert.True(
        Offer(Crop(count: 2), Piece(cropped: taken)).Accepted,
        $"the stroke after {taken} crops should still be legal"
      );

    Assert.Equal(
      ShearVerdict.Spent,
      Offer(Crop(count: 2), Piece(cropped: 2)).Verdict
    );
  }

  [Fact]
  public void A_whole_item_job_needs_no_piece_and_can_never_be_spent() {
    // It converts, not crops: no remainder and no work piece to read.
    Assert.True(Offer(Convert(), piece: null).Accepted);
  }

  [Fact]
  public void A_staged_job_offered_something_that_is_not_stock_has_no_job_at_all() {
    // A staged job is addressed by gauge; a stack with no piece has no job at all.
    ShearDecision d = Offer(Crop(), piece: null);

    Assert.Equal(ShearVerdict.NoJob, d.Verdict);
    Assert.Null(d.Job);
  }

  [Fact]
  public void A_blade_below_the_jobs_temper_floor_will_not_take_it() {
    Assert.Equal(
      ShearVerdict.BladeTooSoft,
      Offer(Crop(minTier: 3), Piece(), bladeTier: 2).Verdict
    );
    Assert.True(Offer(Crop(minTier: 3), Piece(), bladeTier: 3).Accepted);
  }

  #endregion

  #region What the stroke costs

  [Fact]
  public void A_hot_cut_is_not_made_dearer() {
    Assert.Equal(1f, ShearFeed.ColdFactor(1100f, RollingTemp, ColdMultiplier));
    // At exactly rolling heat the stock still counts as hot, matching the mill's own boundary.
    Assert.Equal(1f, ShearFeed.ColdFactor(900f, RollingTemp, ColdMultiplier));
  }

  [Fact]
  public void A_cold_cut_is_dearer_but_never_refused_for_being_cold() {
    // The whole cold-shear ruling: force, not friction. A cold piece is cut, at its dearer energy.
    Assert.True(Offer(Crop(), Piece()).Accepted);
    Assert.Equal(3f, ShearFeed.ColdFactor(20f, RollingTemp, ColdMultiplier));
  }

  [Fact]
  public void A_cold_multiplier_below_one_cannot_make_a_cut_cheaper() {
    Assert.Equal(1f, ShearFeed.ColdFactor(20f, RollingTemp, 0.5f));
  }

  #endregion
}
