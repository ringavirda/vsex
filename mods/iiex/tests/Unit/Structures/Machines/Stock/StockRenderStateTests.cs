using ExpandedLib.Catalogues;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Selects the drawn element for a piece of stock by gauge and family, without a client.</summary>
public class StockRenderStateTests {
  private static ProcessRoute Route(string json) {
    Assert.True(
      ProcessRoute.TryParse(
        new JsonObject(JToken.Parse(json)),
        out ProcessRoute? route,
        out string? error
      ),
      error
    );
    return route!;
  }

  // Both branches draw a 2.0 state as different geometry.
  private static ProcessRoute Forked() =>
    Route(
      """
      {
        "family": "bloom",
        "shape": "iiex:forming/bloom",
        "stages": [
          { "thickness": 2.0, "element": "Bloom1", "acceptedBy": [ "grooved", "flat" ] },
          { "thickness": 1.5, "element": "Grooved150", "acceptedBy": [ "grooved" ] },
          { "thickness": 1.5, "element": "Flattened150", "acceptedBy": [ "flat" ] }
        ]
      }
      """
    );

  #region Which pieces need a mesh of their own

  [Fact]
  public void A_piece_straight_off_the_helve_is_its_base_shape() {
    // The authored shape is already the unworked stage.
    Assert.True(StockMesh.IsBaseState(WorkPiece.Fresh(Stock.Bloom)));
  }

  [Fact]
  public void A_piece_rolled_down_a_gauge_is_not_its_base_shape() {
    WorkPiece rolled = WorkPiece.Fresh(Stock.Bloom).Feed(1.5f);

    Assert.False(StockMesh.IsBaseState(rolled));
  }

  #endregion

  #region Walking the route by thickness

  [Fact]
  public void The_drawn_stage_is_the_one_at_the_piece_s_gauge_on_its_own_branch() {
    WorkPiece rolled = new WorkPiece(Stock.Bloom, 1.5f, 0f) with {
      Family = "grooved",
    };

    Assert.Equal("Grooved150", StockMesh.ElementFor(Forked(), rolled));
  }

  [Fact]
  public void The_other_branch_draws_the_same_gauge_differently() {
    WorkPiece rolled = new WorkPiece(Stock.Bloom, 1.5f, 0f) with {
      Family = "flat",
    };

    Assert.Equal("Flattened150", StockMesh.ElementFor(Forked(), rolled));
  }

  [Fact]
  public void A_piece_that_names_no_branch_picks_no_element() {
    // No branch falls back to the composed mesh, not a guess.
    var rolled = new WorkPiece(Stock.Bloom, 1.5f, 0f);

    Assert.Null(StockMesh.ElementFor(Forked(), rolled));
  }

  [Fact]
  public void A_gauge_the_route_does_not_draw_picks_no_element() {
    WorkPiece rolled = new WorkPiece(Stock.Bloom, 1.25f, 0f) with {
      Family = "grooved",
    };

    Assert.Null(StockMesh.ElementFor(Forked(), rolled));
  }

  [Fact]
  public void A_route_with_no_shape_file_draws_no_element() {
    // An element name without its shape file renders as nothing, not as the fallback.
    WorkPiece rolled = new WorkPiece(Stock.Bloom, 1.5f, 0f) with {
      Family = "grooved",
    };

    Assert.Null(
      StockMesh.ElementFor(
        Route(
          """
          {
            "family": "bloom",
            "stages": [ { "thickness": 1.5, "element": "Grooved150", "acceptedBy": [ "grooved" ] } ]
          }
          """
        ),
        rolled
      )
    );
  }

  [Fact]
  public void No_route_at_all_draws_no_element() {
    Assert.Null(StockMesh.ElementFor(null, WorkPiece.Fresh(Stock.Bloom)));
  }

  #endregion

  #region The handbook trap

  [Fact]
  public void The_cache_key_is_the_geometry_and_nothing_about_the_stack() {
    // The handbook clones the stack every frame; the key must carry nothing per-stack.
    var midRound = new WorkPiece(Stock.Bloom, 1.5f, 1.25f);
    var untouched = new WorkPiece(Stock.Bloom, 1.5f, 0f);

    Assert.Equal(StockMesh.CacheKey(midRound), StockMesh.CacheKey(untouched));
  }

  [Fact]
  public void Two_branches_at_one_gauge_do_not_share_a_cached_mesh() {
    // Different geometry per branch must key differently.
    WorkPiece grooved = new WorkPiece(Stock.Bloom, 1.5f, 0f) with {
      Family = "grooved",
    };
    WorkPiece flat = grooved with { Family = "flat" };

    Assert.NotEqual(StockMesh.CacheKey(grooved), StockMesh.CacheKey(flat));
  }

  #endregion
}
