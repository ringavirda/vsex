using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Forming;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Offering stock to the rolls: the player picks the gap; the bite is one
/// round's draft, not the gap's.</summary>
public class MillFeedTests {
  private static RollSetSpec FlatSet => SetOf(8f);

  // A barrel of 8 holds a bloom at any gauge; a test that wants a refusal narrows it.
  private static RollSetSpec SetOf(float barrelWidth, string family = "flat") =>
    RollSetSpec.TryParse(
      new JsonObject(
        JToken.Parse(
          $$"""
          {
            "family": "{{family}}",
            "accepts": [ "bloom" ],
            "barrelWidth": {{barrelWidth}},
            "rollRadius": 3.7
          }
          """
        )
      ),
      out RollSetSpec? spec,
      out _
    )
      ? spec!
      : throw new System.InvalidOperationException("fixture failed to parse");

  // A test route on the flat set: 1.5, 1.0, 0.75.
  private static ProcessRouteRegistry BloomRoute() {
    var registry = new ProcessRouteRegistry();
    if (
      !ProcessRoute.TryParse(
        new JsonObject(
          JToken.Parse(
            """
            {
              "family": "bloom",
              "stages": [
                { "thickness": 1.5, "acceptedBy": [ "flat" ] },
                { "thickness": 1.0, "acceptedBy": [ "flat" ] },
                { "thickness": 0.75, "acceptedBy": [ "flat" ], "code": "iiex:rolledplate-iron" }
              ]
            }
            """
          )
        ),
        out ProcessRoute? route,
        out string? error
      )
    )
      throw new System.InvalidOperationException(
        "fixture route failed to parse: " + error
      );
    registry.Contribute(route!);
    return registry;
  }

  private static MillSchedule FlatSchedule =>
    MillSchedule.For(FlatSet, "bloom", BloomRoute())
    ?? throw new System.InvalidOperationException("fixture has no schedule");

  private static FeedDecision Feed(
    WorkPiece piece,
    int gapIndex,
    RollSetSpec? set = null
  ) =>
    MillFeed.Decide(
      set ?? FlatSet,
      MillSchedule.For(set ?? FlatSet, piece.Form.Name, BloomRoute()),
      piece,
      gapIndex
    );

  #region The rung and the groove

  // The four gaps the flat set draws grooves for, as one route.
  private static MillSchedule DrawnSchedule =>
    MillSchedule.For(FlatSet, "bloom", DrawnRoute())
    ?? throw new System.InvalidOperationException("fixture has no schedule");

  private static ProcessRouteRegistry DrawnRoute() {
    var registry = new ProcessRouteRegistry();
    if (
      !ProcessRoute.TryParse(
        new JsonObject(
          JToken.Parse(
            """
            {
              "family": "bloom",
              "stages": [
                { "thickness": 1.5, "acceptedBy": [ "flat" ] },
                { "thickness": 1.0, "acceptedBy": [ "flat" ] },
                { "thickness": 0.5, "acceptedBy": [ "flat" ] },
                { "thickness": 0.25, "acceptedBy": [ "flat" ], "code": "iiex:rolledplate-iron" }
              ]
            }
            """
          )
        ),
        out ProcessRoute? route,
        out string? error
      )
    )
      throw new System.InvalidOperationException(
        "fixture route failed to parse: " + error
      );
    registry.Contribute(route!);
    return registry;
  }

  private static ProcessRouteRegistry WideRoute() {
    var registry = new ProcessRouteRegistry();
    if (
      !ProcessRoute.TryParse(
        new JsonObject(
          JToken.Parse(
            """
            {
              "family": "bloom",
              "stages": [
                { "thickness": 1.0, "acceptedBy": [ "flatwide" ], "code": "iiex:rolledplate-iron" }
              ]
            }
            """
          )
        ),
        out ProcessRoute? route,
        out string? error
      )
    )
      throw new System.InvalidOperationException(
        "fixture route failed to parse: " + error
      );
    registry.Contribute(route!);
    return registry;
  }

  private static FeedPlan Plan(
    float thickness,
    MillSchedule? schedule = null,
    string? needed = null
  ) =>
    MillFeed.Plan(
      FlatSet,
      schedule ?? DrawnSchedule,
      new WorkPiece(Stock.Bloom, thickness, 0f),
      wide: false,
      screwGap: 0f,
      needed
    );

  // Fails when the next rung is taken as the first gap not above the piece instead of strictly under it, or from the click.
  [Theory]
  [InlineData(2.0f, 1.5f, -3.6f)]
  [InlineData(1.75f, 1.5f, -3.6f)] // half way to 1.5: the same rung again
  [InlineData(1.5f, 1.0f, 1.8f)]
  [InlineData(1.0f, 0.5f, 7.2f)]
  [InlineData(0.5f, 0.25f, 12.1f)]
  public void The_next_rung_is_the_first_gap_under_the_piece_in_its_groove(
    float thickness,
    float expectedGap,
    float expectedCentre
  ) {
    FeedPlan plan = Plan(thickness);

    Assert.Equal(FeedPlanKind.Next, plan.Kind);
    Assert.Equal(expectedGap, DrawnSchedule.Gaps[plan.Rung]);
    Assert.Equal(expectedGap, plan.To);
    Assert.Equal(thickness, plan.From);
    Assert.Equal(expectedCentre, plan.GrooveX, 3);
  }

  // Fails when the plan offers the route's 0.75 on a set that draws no groove at it, and runs it at the barrel centre.
  [Fact]
  public void A_narrow_set_walks_a_bloom_over_the_rungs_it_draws_a_groove_for() {
    MillSchedule schedule =
      MillSchedule.For(FlatSet, "bloom", RouteWithUndrawnRung())
      ?? throw new System.InvalidOperationException("fixture has no schedule");
    var gaps = new System.Collections.Generic.List<float>();
    for (FeedPlan plan = Plan(2.0f, schedule); plan.Kind == FeedPlanKind.Next;) {
      gaps.Add(plan.To);
      Assert.NotEqual(MillPieceLayout.BarrelCentreX, plan.GrooveX);
      plan = Plan(plan.To, schedule);
    }

    Assert.Equal([1.5f, 1.0f, 0.5f], gaps);
  }

  // Fails when a route whose rungs below the piece have no groove is fed at the barrel centre instead of finishing.
  [Fact]
  public void A_piece_with_no_drawn_groove_below_it_is_finished() {
    FeedPlan plan = Plan(1.0f, FlatSchedule);

    Assert.Equal(FeedPlanKind.Finished, plan.Kind);
    Assert.Equal(1.0f, plan.LastGauge);
  }

  private static ProcessRouteRegistry RouteWithUndrawnRung() {
    var registry = new ProcessRouteRegistry();
    ProcessRoute.TryParse(
      new JsonObject(
        JToken.Parse(
          """
          {
            "family": "bloom",
            "stages": [
              { "thickness": 1.5, "acceptedBy": [ "flat" ] },
              { "thickness": 1.0, "acceptedBy": [ "flat" ] },
              { "thickness": 0.75, "acceptedBy": [ "flat" ] },
              { "thickness": 0.5, "acceptedBy": [ "flat" ], "code": "iiex:merchantbar" }
            ]
          }
          """
        )
      ),
      out ProcessRoute? route,
      out string? error
    );
    registry.Contribute(
      route ?? throw new System.InvalidOperationException(error)
    );
    return registry;
  }

  // Fails when a piece past the last rung is sent to the last rung again instead of finishing.
  [Fact]
  public void A_piece_at_the_last_gauge_is_finished_with_that_gauge_named() {
    FeedPlan plan = Plan(0.25f);

    Assert.Equal(FeedPlanKind.Finished, plan.Kind);
    Assert.Equal(0.25f, plan.LastGauge);
    Assert.Equal(-1, plan.Rung);
  }

  // Fails when the wide set walks its route instead of feeding the rung the screw is at.
  [Fact]
  public void The_wide_set_feeds_the_rung_the_screw_is_at() {
    RollSetSpec wide = SetOf(24f, "flatwide");
    MillSchedule schedule =
      MillSchedule.For(wide, "bloom", WideRoute())
      ?? throw new System.InvalidOperationException("no schedule");
    var piece = new WorkPiece(Stock.Bloom, 2.0f, 0f);

    FeedPlan at = MillFeed.Plan(wide, schedule, piece, true, 1.0f, null);
    FeedPlan off = MillFeed.Plan(wide, schedule, piece, true, 1.2f, null);

    Assert.Equal(FeedPlanKind.Next, at.Kind);
    Assert.Equal(0, at.Rung);
    Assert.Equal(1.0f, at.To);
    Assert.Equal(MillPieceLayout.BarrelCentreX, at.GrooveX);
    Assert.Equal(FeedPlanKind.NoRung, off.Kind);
  }

  // Fails when a piece the fitted set cannot roll is refused as unrollable though another set takes it, or the reverse.
  [Fact]
  public void A_piece_the_set_cannot_roll_names_the_set_that_can() {
    var piece = WorkPiece.Fresh(Stock.Bloom);

    FeedPlan wrong = MillFeed.Plan(FlatSet, null, piece, false, 0f, "grooved");
    FeedPlan none = MillFeed.Plan(FlatSet, null, piece, false, 0f, null);
    FeedPlan bare = MillFeed.Plan(null, null, piece, false, 0f, "grooved");

    Assert.Equal(FeedPlanKind.WrongSet, wrong.Kind);
    Assert.Equal("grooved", wrong.Needed);
    Assert.Equal(FeedPlanKind.Unrollable, none.Kind);
    Assert.Equal(FeedPlanKind.NoSet, bare.Kind);
  }

  #endregion

  #region The decision

  [Fact]
  public void A_fresh_bar_is_taken_at_the_widest_gap_half_way() {
    FeedDecision d = Feed(WorkPiece.Fresh(Stock.Bloom), gapIndex: 0);

    Assert.True(d.Accepted);
    Assert.Equal(0.25f, d.Draft, 3); // 2.0 -> 1.75, the half-step of the 1.5 gap
  }

  [Fact]
  public void The_second_round_takes_the_rest_of_the_gap() {
    // Same gap, same click; the piece knows it is half way through and the rolls take what is left.
    var half = new WorkPiece(Stock.Bloom, 1.75f, 1.5f);

    FeedDecision d = Feed(half, gapIndex: 0);

    Assert.True(d.Accepted);
    Assert.Equal(0.25f, d.Draft, 3); // 1.75 -> 1.5
  }

  [Fact]
  public void Skipping_far_down_the_barrel_skids_instead_of_being_forbidden() {
    // 2.0 at the narrowest gap is a 1.25 draft, 0.625 half way, against delta_max of 0.36: too deep to bite.
    FeedDecision d = Feed(WorkPiece.Fresh(Stock.Bloom), gapIndex: 2);

    Assert.Equal(FeedVerdict.WontBite, d.Verdict);
  }

  [Fact]
  public void Even_a_single_skipped_gap_skids() {
    // delta_max sits between one round's draft and one gap's: only the next rung bites.
    var piece = new WorkPiece(Stock.Bloom, 1.5f, 0f);

    Assert.True(Feed(piece, gapIndex: 1).Accepted); // 1.5 -> 1.25, the next rung's half-step
    Assert.Equal(FeedVerdict.WontBite, Feed(piece, gapIndex: 2).Verdict); // straight at 0.75: 0.375 half way
  }

  [Fact]
  public void A_part_cropped_piece_is_refused_at_every_gap() {
    // A part piece cannot be credited a full stage's yield at the next stage.
    var piece = WorkPiece.Fresh(Stock.Bloom).Crop(4);

    for (int gap = 0; gap < 3; gap++)
      Assert.Equal(FeedVerdict.PartCropped, Feed(piece, gap).Verdict);
  }

  [Fact]
  public void A_worked_out_piece_is_refused_for_the_same_reason() {
    // Nothing distinguishes it at the stand: any piece with metal already taken out of it is a part piece.
    WorkPiece piece = WorkPiece.Fresh(Stock.Bloom);
    for (int i = 0; i < 4; i++)
      piece = piece.Crop(4);

    Assert.Equal(FeedVerdict.PartCropped, Feed(piece, gapIndex: 0).Verdict);
  }

  [Fact]
  public void The_piece_being_a_part_piece_is_reported_before_the_gap_is_judged() {
    // Part-cropped is reported ahead of the gap check.
    var piece = new WorkPiece(Stock.Bloom, 2f, 0f, null, Cropped: 1);

    Assert.Equal(FeedVerdict.PartCropped, Feed(piece, gapIndex: 2).Verdict);
  }

  [Fact]
  public void A_gap_wider_than_the_stock_wastes_the_trip_rather_than_erroring() {
    // The piece passes through untouched.
    var piece = new WorkPiece(Stock.Bloom, 1f, 0f);
    FeedDecision d = Feed(piece, gapIndex: 0); // 1.5 gap on 1.0 stock

    Assert.Equal(FeedVerdict.NoReduction, d.Verdict);
    Assert.Equal(0f, d.Draft);
  }

  [Fact]
  public void A_piece_half_way_to_a_gap_is_taken_to_it() {
    var half = new WorkPiece(Stock.Bloom, 1.75f, 1.5f);

    Assert.True(Feed(half, gapIndex: 0).Accepted);
  }

  [Fact]
  public void A_piece_wider_than_the_barrel_is_refused_too_wide() {
    var piece = new WorkPiece(Stock.Bloom, 1.5f, 0f, "flat");

    Assert.Equal(
      FeedVerdict.TooWide,
      Feed(piece, gapIndex: 1, set: SetOf(1.9f)).Verdict
    );
    Assert.True(Feed(piece, gapIndex: 1, set: SetOf(8f)).Accepted);
  }

  [Fact]
  public void A_piece_as_wide_as_the_barrel_is_taken() {
    var piece = new WorkPiece(Stock.Bloom, 1.5f, 0f, "flat");
    float barrel = piece.WidthAt(1.5f, "flat");

    Assert.True(Feed(piece, gapIndex: 1, set: SetOf(barrel)).Accepted);
  }

  [Fact]
  public void Too_wide_is_judged_on_the_width_the_set_gives_the_piece() {
    // A bloom last worked on the flat set is 2 wide; the wide set spreads it to 4.
    var bloom = new WorkPiece(Stock.Bloom, 0.25f, 0f, "flat");
    RollSetSpec wide = SetOf(3.5f, "flatwide");

    Assert.Equal(2f, bloom.Width, 3);
    Assert.True(MillFeed.TooWide(wide, bloom));
    Assert.False(MillFeed.TooWide(SetOf(3.5f, "grooved"), bloom));
  }

  [Fact]
  public void A_stand_with_no_roll_set_rolls_nothing() {
    Assert.Equal(
      FeedVerdict.NoRollSet,
      MillFeed.Decide(null, null, WorkPiece.Fresh(Stock.Bloom), 0).Verdict
    );
  }

  [Fact]
  public void A_set_refuses_stock_it_does_not_accept() {
    // The flat set here takes bloom only; a pile is not bitten by it.
    Assert.Equal(
      FeedVerdict.WrongForm,
      Feed(WorkPiece.Fresh(Stock.Pile4), 0).Verdict
    );
    Assert.Equal(
      FeedVerdict.WrongForm,
      MillFeed.Decide(FlatSet, FlatSchedule, null, 0).Verdict
    );
  }

  [Fact]
  public void A_fitted_set_with_no_route_for_this_stock_refuses_it() {
    // Fitted and form-accepted, but no stage declares this family: the same refusal as WontBite.
    Assert.Equal(
      FeedVerdict.WrongForm,
      MillFeed.Decide(FlatSet, null, WorkPiece.Fresh(Stock.Bloom), 0).Verdict
    );
  }

  [Fact]
  public void An_out_of_range_gap_is_a_no_op_not_a_crash() {
    var piece = WorkPiece.Fresh(Stock.Bloom);
    Assert.Equal(FeedVerdict.NoReduction, Feed(piece, gapIndex: 99).Verdict);
  }

  #endregion
}
