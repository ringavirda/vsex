using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Forming;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the shipped tooling and routes together: every schedule step must be a legal bite.</summary>
public class ShippedRollSetTests {
  private static IEnumerable<(string Type, RollSetSpec Spec)> ShippedSets() =>
    ShippedRollSets.Specs.Select(s => (s.Key, s.Value));

  private static float RadiusOf(string type) =>
    ShippedSets().Single(s => s.Type == type).Spec.RollRadius;

  /// <summary>The shipped routes in a private registry, isolated from the shared one.</summary>
  private static ProcessRouteRegistry ShippedRoutes() {
    var registry = new ProcessRouteRegistry();
    foreach (ProcessRoute route in ProcessRouteSeeds.Shipped())
      Assert.Empty(registry.Contribute(route));
    return registry;
  }

  /// <summary>Every route the game can actually run: a shipped set, a stock form that really exists, and a
  /// branch of that form's route the set works.</summary>
  private static IEnumerable<(
    string Type,
    StockForm Form,
    MillSchedule Schedule
  )> UsableRoutes() {
    ProcessRouteRegistry routes = ShippedRoutes();
    foreach ((string type, RollSetSpec spec) in ShippedSets())
      foreach (StockForm form in StockFormRegistry.Shared.All.Values)
        if (MillSchedule.For(spec, form.Name, routes) is { } schedule)
          yield return (type, form, schedule);
  }

  [Fact]
  public void Every_shipped_set_and_route_parses_and_the_corpus_is_not_empty() {
    // Guards against an empty corpus.
    Assert.NotEmpty(ShippedSets());
    Assert.NotEmpty(ProcessRouteSeeds.Shipped());
    Assert.NotEmpty(UsableRoutes());
  }

  [Fact]
  public void Every_usable_route_can_be_walked_from_fresh_stock_to_its_last_gap() {
    var broken = new List<string>();

    foreach (
      (string type, StockForm form, MillSchedule schedule) in UsableRoutes()
    ) {
      // Walked round by round: a gap is two rounds, a weld one, and a bite is checked one round's draft at a time.
      WorkPiece piece = WorkPiece.Fresh(form);
      bool walkable = true;
      foreach (float gap in schedule.Gaps) {
        int rounds = WorkPiece.FeedsAt(form, gap);
        for (int round = 0; round < rounds && walkable; round++) {
          float draft = piece.WeldsAt(gap)
            ? MillFeed.WeldDraft
            : piece.Thickness - piece.RoundTarget(gap);
          if (!RollingPass.CanBite(draft, RadiusOf(type))) {
            broken.Add(
              $"{type} on {form.Name}: round {round + 1} of the {gap} gap is a draft of {draft} from "
                + $"{piece.Thickness}, over delta_max "
                + $"{RollingPass.MaxDraft(RadiusOf(type), RollingPass.Friction)}"
            );
            walkable = false;
            break;
          }

          piece = piece.Feed(gap);
        }
        if (!walkable)
          break;
      }
    }

    Assert.True(
      broken.Count == 0,
      "These shipped routes cannot be walked, so the route has no legal entry:\n    "
        + string.Join("\n    ", broken)
    );
  }

  // Fails when a shipped set's bloom walk needs a gap the stand has no groove or rung for, or a skip over a missing groove skids.
  [Fact]
  public void A_bloom_walks_every_set_on_the_drawn_grooves_and_rungs() {
    ProcessRouteRegistry routes = ShippedRoutes();
    int walked = 0;
    foreach ((string type, RollSetSpec spec) in ShippedSets()) {
      if (MillSchedule.For(spec, "bloom", routes) is not { } schedule)
        continue;

      float[] drawn =
        spec.Family == "flatwide"
          ? RollingMillLayout.Rungs
          : [.. RollingMillLayout.PassesFor(spec.Family).Select(p => p.Gap)];
      WorkPiece piece = WorkPiece.Fresh(Stock.Bloom);
      foreach (float gap in schedule.Gaps.Where(g => drawn.Contains(g)))
        for (int round = 0; round < WorkPiece.FeedsPerGap; round++) {
          float draft = piece.Thickness - piece.RoundTarget(gap);
          Assert.True(
            RollingPass.CanBite(draft, spec.RollRadius),
            $"{type}: round {round + 1} of the {gap} gap is a draft of {draft} from {piece.Thickness}"
          );
          piece = piece.Feed(gap);
        }

      Assert.Equal(schedule.Gaps[^1], piece.Thickness);
      walked++;
    }
    Assert.True(walked > 0);
  }

  // A bloom's first round drafts half the way to a 1.4 gap: 0.3, which 3.7 bites (0.333) and 3.0 does not (0.27).
  [Fact]
  public void Each_set_bites_on_its_drawn_radius() {
    var routes = new ProcessRouteRegistry();
    Assert.True(
      ProcessRoute.TryParse(
        new JsonObject(
          JToken.Parse(
            """
            {
              "family": "bloom",
              "stages": [
                { "thickness": 1.4, "acceptedBy": [ "flat", "grooved", "flatwide" ] }
              ]
            }
            """
          )
        ),
        out ProcessRoute? route,
        out string? error
      ),
      error
    );
    Assert.Empty(routes.Contribute(route!));

    foreach ((string type, RollSetSpec spec) in ShippedSets()) {
      WorkPiece bloom = WorkPiece.Fresh(Stock.Bloom);
      FeedDecision decision = MillFeed.Decide(
        spec,
        MillSchedule.For(spec, "bloom", routes),
        bloom,
        0
      );
      Assert.Equal(0.3f, decision.Draft, 3);
      Assert.Equal(
        spec.RollRadius > 3.5f ? FeedVerdict.Ok : FeedVerdict.WontBite,
        decision.Verdict
      );
    }
    Assert.Equal(3.0f, RadiusOf("flatwide"));
    Assert.Equal(3.7f, RadiusOf("flat"));
    Assert.Equal(3.7f, RadiusOf("grooved"));
  }

  [Fact]
  public void Every_branch_descends_so_the_barrel_is_walked_widest_first() {
    foreach (
      (string type, StockForm form, MillSchedule schedule) in UsableRoutes()
    ) {
      Assert.NotEmpty(schedule.Gaps);
      for (int i = 1; i < schedule.Gaps.Length; i++)
        Assert.True(
          schedule.Gaps[i] < schedule.Gaps[i - 1],
          $"{type} on {form.Name}: gap {i} ({schedule.Gaps[i]}) does not descend from {schedule.Gaps[i - 1]}"
        );
    }
  }

  [Fact]
  public void The_sets_no_real_stock_can_enter_are_exactly_the_known_ones() {
    // A set is dead when no stock form both accepts it and declares a rung its family works.
    string[] live = [.. UsableRoutes().Select(r => r.Type).Distinct()];
    string[] dead =
    [
      .. ShippedSets()
        .Select(s => s.Type)
        .Where(t => !live.Contains(t))
        .OrderBy(t => t),
    ];

    Assert.Empty(dead);
  }

  // Fails when a set stops accepting the bloom or its route's last rung changes product.
  [Fact]
  public void A_bloom_is_rolled_to_a_merchant_bar_on_the_flat_set_a_square_bar_on_the_grooved_and_a_plate_bar_on_the_wide_one() {
    (string Type, float Last, string Product)[] expected =
    [
      ("flat", 0.5f, "iiex:merchantbar"),
      ("grooved", 1.0f, "iiex:squarebar"),
      ("flatwide", 0.25f, "iiex:platebar"),
    ];

    foreach ((string type, float last, string product) in expected) {
      MillSchedule schedule = Assert
        .Single(UsableRoutes(), r => r.Type == type && r.Form.Name == "bloom")
        .Schedule;

      Assert.Equal(last, schedule.Gaps[^1]);
      Assert.Equal(product, schedule.OutputAt(last));
    }
  }

  // Fails when one exponent serves every set.
  [Fact]
  public void A_bloom_walked_to_its_last_gap_is_the_bar_its_set_makes_of_it() {
    foreach (
      (string type, StockForm form, MillSchedule schedule) in UsableRoutes()
    ) {
      if (form.Name != "bloom")
        continue;

      WorkPiece piece = WorkPiece.Fresh(form);
      foreach (float gap in schedule.Gaps)
        for (int round = 0; round < WorkPiece.FeedsPerGap; round++)
          piece = (piece with { Family = type }).Feed(gap);

      (float width, float length) = type switch {
        "flatwide" => (4f, 20f),
        "grooved" => (1f, 20f),
        _ => (2f, 20f),
      };
      Assert.Equal(width, piece.Width, 3);
      Assert.Equal(length, piece.Length, 2);
    }
  }

  // Fails when the bloom is refused on the grooved set.
  [Fact]
  public void The_bloom_is_taken_by_all_three_shipped_sets() {
    foreach ((string type, RollSetSpec spec) in ShippedSets())
      Assert.True(spec.AcceptsForm("bloom"), type);
  }

  // Fails when the wide or the grooved set's barrel is not the 24 the stand draws.
  [Fact]
  public void Wide_and_grooved_sets_are_24() {
    Assert.Equal(
      24f,
      ShippedSets().Single(s => s.Type == "flatwide").Spec.BarrelWidth
    );
    Assert.Equal(
      24f,
      ShippedSets().Single(s => s.Type == "grooved").Spec.BarrelWidth
    );
  }

  // Fails when the flat set's barrel is not the 2 of its widest groove.
  [Fact]
  public void Flat_set_barrel_is_its_widest_groove() {
    Assert.Equal(
      2f,
      ShippedSets().Single(s => s.Type == "flat").Spec.BarrelWidth
    );
  }

  // Fails when the flat barrel is narrower than the bloom it takes whole.
  [Fact]
  public void The_bloom_is_the_width_of_the_flat_barrel() {
    RollSetSpec flat = ShippedSets().Single(s => s.Type == "flat").Spec;

    Assert.Equal(flat.BarrelWidth, WorkPiece.Fresh(Stock.Bloom).Width, 3);
    Assert.False(MillFeed.TooWide(flat, WorkPiece.Fresh(Stock.Bloom)));
  }

  // Fails when the wide barrel is narrower than the 20 wide plate pile or wide enough for a 25 wide piece.
  [Fact]
  public void A_20_wide_piece_fits_the_wide_set_and_a_25_wide_one_does_not() {
    RollSetSpec wide = ShippedSets().Single(s => s.Type == "flatwide").Spec;

    foreach (float width in new[] { 16f, 20f })
      Assert.False(MillFeed.TooWide(wide, Probe(width)), $"{width} wide");
    Assert.True(MillFeed.TooWide(wide, Probe(25f)));
  }

  private static WorkPiece Probe(float width) =>
    new(new StockForm("probe", width, 2f, width, 5f, 0f), 2f, 0f);

  // Fails when a stage of the tree's forms is wider on a set that accepts it than that set's barrel.
  [Fact]
  public void No_tree_stage_is_wider_than_the_barrel_that_rolls_it() {
    string[] tree = ["bloom", "merchantbar", "platebar", "pile2", "pile4"];
    Dictionary<string, RollSetSpec> sets = ShippedSets()
      .ToDictionary(s => s.Type, s => s.Spec);
    var over = new List<string>();

    foreach (
      (string type, StockForm form, MillSchedule schedule) in UsableRoutes()
    ) {
      if (!tree.Contains(form.Name))
        continue;
      RollSetSpec spec = sets[type];
      foreach (float gap in schedule.Gaps) {
        float width = form.WidthAt(gap, spec.Family);
        if (width > spec.BarrelWidth)
          over.Add(
            $"{form.Name} on {type} at {gap}: {width} wide, barrel {spec.BarrelWidth}"
          );
      }
    }

    Assert.True(
      over.Count == 0,
      "Stages the mill would refuse as too wide:\n    "
        + string.Join("\n    ", over)
    );
  }

  // Fails when a second flat-wide type ships beside the one.
  [Fact]
  public void The_wide_family_ships_as_one_set() {
    Assert.Single(ShippedRollSets.Types, t => t.StartsWith("flatwide"));
  }

  [Fact]
  public void A_skipped_gap_is_refused_on_every_shipped_route() {
    // A skip bites when half the jump is within delta_max; from fresh stock the jump is too wide.
    foreach (
      (string type, StockForm form, MillSchedule schedule) in UsableRoutes()
    ) {
      if (schedule.Gaps.Length < 2)
        continue; // a single-rung branch has nothing to skip

      WorkPiece fresh = WorkPiece.Fresh(form);
      float skipped = schedule.Gaps[1];

      Assert.False(
        RollingPass.CanBite(
          fresh.Thickness - fresh.RoundTarget(skipped),
          RadiusOf(type)
        ),
        $"{type} on {form.Name}: fresh stock can skip straight to the {skipped} gap"
      );
    }
  }

  [Fact]
  public void A_stopping_point_is_the_route_s_to_name_and_no_set_names_one() {
    // A machine may not name a product; only the route does.
    foreach (
      (string type, StockForm form, MillSchedule schedule) in UsableRoutes()
    )
      Assert.All(
        schedule.Gaps,
        gap =>
          Assert.True(
            schedule.OutputAt(gap) == null
              || schedule
                .Route.StageAt(gap, schedule.Set.Family)!
                .IsStoppingPoint,
            $"{type} on {form.Name}: the product at {gap} came from somewhere other than the route"
          )
      );
  }
}
