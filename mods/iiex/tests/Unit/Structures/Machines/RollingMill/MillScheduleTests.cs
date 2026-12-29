using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Forming;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The branch of a stock family's stage route that a fitted roll set's family accepts,
/// walked thickest first.</summary>
public class MillScheduleTests {
  private static JsonObject Json(string json) => new(JToken.Parse(json));

  // The bloom, forked: both families share the 2.0 entry, then grooved to a square bar, flat to a merchant bar.
  private const string BarRoute = """
    {
      "family": "bloom",
      "shape": "iiex:forming/bloom",
      "stages": [
        { "thickness": 2.0, "element": "Bloom1", "acceptedBy": [ "grooved", "flat" ] },
        { "thickness": 1.5, "element": "Grooved150", "acceptedBy": [ "grooved" ] },
        { "thickness": 1.0, "element": "Grooved100", "acceptedBy": [ "grooved" ], "code": "iiex:squarebar" },
        { "thickness": 1.5, "element": "Flattened150", "acceptedBy": [ "flat" ] },
        { "thickness": 1.0, "element": "Flattened100", "acceptedBy": [ "flat" ], "code": "iiex:merchantbar" }
      ]
    }
    """;

  private const string GroovedSet = """
    {
      "family": "grooved",
      "accepts": [ "bloom" ],
      "barrelWidth": 16.0,
            "rollRadius": 3.7,
      "minTorque": 0.3
    }
    """;

  private static ProcessRouteRegistry Registry(params string[] routes) {
    var registry = new ProcessRouteRegistry();
    foreach (string json in routes) {
      Assert.True(
        ProcessRoute.TryParse(
          Json(json),
          out ProcessRoute? route,
          out string? error
        ),
        error
      );
      Assert.Empty(registry.Contribute(route!));
    }
    return registry;
  }

  private static RollSetSpec Set(string json) {
    Assert.True(
      RollSetSpec.TryParse(
        Json(json),
        out RollSetSpec? spec,
        out string? error
      ),
      error
    );
    return spec!;
  }

  private static MillSchedule Schedule(
    string set = GroovedSet,
    string form = "bloom"
  ) {
    MillSchedule? schedule = MillSchedule.For(
      Set(set),
      form,
      Registry(BarRoute)
    );
    Assert.NotNull(schedule);
    return schedule!;
  }

  #region Which branch a set walks

  [Fact]
  public void A_fitted_set_walks_only_its_own_branch_of_the_route() {
    Assert.Equal([2.0f, 1.5f, 1.0f], Schedule().Gaps);
    Assert.Equal(
      ["Bloom1", "Grooved150", "Grooved100"],
      Schedule().Stages.Select(s => s.Element)
    );
  }

  [Fact]
  public void The_two_families_share_an_entry_and_part_after_it() {
    MillSchedule flat = Schedule(
      GroovedSet.Replace("\"grooved\"", "\"flat\""),
      "bloom"
    );

    Assert.Equal(
      ["Bloom1", "Flattened150", "Flattened100"],
      flat.Stages.Select(s => s.Element)
    );
  }

  [Fact]
  public void A_set_whose_family_the_route_never_names_has_no_schedule() {
    // A slitting set against a route with no slitting stage: the tooling exists, the route does not.
    Assert.Null(
      MillSchedule.For(
        Set(
          GroovedSet.Replace(
            "\"family\": \"grooved\"",
            "\"family\": \"slitting\""
          )
        ),
        "bloom",
        Registry(BarRoute)
      )
    );
  }

  [Fact]
  public void A_form_the_set_refuses_has_no_schedule() {
    // The route is the states the metal can take; `accepts` is the tooling's own geometry.
    Assert.Null(
      MillSchedule.For(Set(GroovedSet), "merchantbar", Registry(BarRoute))
    );
  }

  [Fact]
  public void A_form_with_no_route_at_all_has_no_schedule() {
    Assert.Null(
      MillSchedule.For(
        Set(GroovedSet.Replace("\"bloom\"", "\"billet\"")),
        "billet",
        Registry(BarRoute)
      )
    );
  }

  [Fact]
  public void A_bare_stand_has_no_schedule() {
    Assert.Null(MillSchedule.For(null, "bloom", Registry(BarRoute)));
  }

  #endregion

  #region Walking the branch

  [Fact]
  public void The_next_gap_is_the_first_rung_thinner_than_the_stock() {
    MillSchedule schedule = Schedule();

    Assert.Equal(2.0f, schedule.NextGap(2.5f));
    Assert.Equal(1.5f, schedule.NextGap(2.0f));
    Assert.Equal(1.0f, schedule.NextGap(1.5f));
  }

  [Fact]
  public void Stock_that_has_walked_the_whole_branch_has_no_next_pass() {
    Assert.Null(Schedule().NextGap(1.0f));
    Assert.Null(Schedule().NextGap(0.5f));
  }

  [Fact]
  public void You_cannot_skip_a_rung_to_get_a_deeper_bite() {
    // The rung spacing keeps every pass inside delta_max without the mill checking it.
    Assert.Equal(0.5f, Schedule().NextDraft(2.0f), 4);
    Assert.Equal(0f, Schedule().NextDraft(1.0f), 4);
  }

  [Fact]
  public void A_single_rung_branch_is_a_wide_set_that_needs_a_train() {
    // One rung fills the whole barrel, with no sequence to walk.
    MillSchedule wide = MillSchedule.For(
      Set(GroovedSet.Replace("\"grooved\"", "\"wide\"")),
      "bloom",
      Registry(
        """
        {
          "family": "bloom",
          "stages": [ { "thickness": 1.0, "acceptedBy": [ "wide" ], "code": "iiex:platebar" } ]
        }
        """
      )
    )!;

    Assert.True(wide.IsWide);
    Assert.False(Schedule().IsWide);
  }

  #endregion

  #region Stopping points

  [Fact]
  public void The_product_is_the_stage_you_stop_at() {
    Assert.Equal("iiex:squarebar", Schedule().OutputAt(1.0f));
  }

  [Fact]
  public void A_stage_naming_no_code_leaves_the_piece_as_stock() {
    // A half-step is a real rung, not a product.
    Assert.Null(Schedule().OutputAt(1.5f));
    Assert.Null(Schedule().OutputAt(2.0f));
  }

  [Fact]
  public void A_thickness_off_the_branch_names_no_product() {
    Assert.Null(Schedule().OutputAt(1.25f));
  }

  [Fact]
  public void The_other_branch_s_product_is_not_reachable_from_this_one() {
    // Same gauge, different set: 1.0 is a square bar on grooved rolls, a merchant bar on flat ones.
    Assert.Equal(
      "iiex:merchantbar",
      Schedule(GroovedSet.Replace("\"grooved\"", "\"flat\"")).OutputAt(1.0f)
    );
  }

  [Fact]
  public void A_gauge_a_hair_off_the_rung_still_finds_its_stopping_point() {
    // The gauge arrives by arithmetic, not by re-reading the literal; exact float match is not required.
    Assert.Equal("iiex:squarebar", Schedule().OutputAt(1.0f + 1e-5f));
    Assert.Equal("iiex:squarebar", Schedule().OutputAt(1.0f - 1e-5f));
  }

  [Fact]
  public void A_gauge_between_two_rungs_is_not_rounded_onto_either() {
    // The tolerance closes a float gap, not a real one.
    Assert.Null(Schedule().OutputAt(1.01f));
  }

  #endregion
}
