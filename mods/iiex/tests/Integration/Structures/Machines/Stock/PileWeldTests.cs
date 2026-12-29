using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The piles: their size, and the weld the first pass makes at the deck.</summary>
public class PileWeldTests {
  private const float WeldC = 900f; // IiexValues.RollingTempC

  private static RollSetSpec GroovedSet =>
    RollSetSpec.TryParse(
      new JsonObject(
        JToken.Parse(
          """
          {
            "family": "grooved",
            "accepts": [ "bloom", "pile2", "pile4" ],
            "barrelWidth": 16.0,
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

  private static ProcessRouteRegistry Routes() {
    var registry = new ProcessRouteRegistry();
    foreach (string family in new[] { "bloom", "pile4" })
      if (
        !ProcessRoute.TryParse(
          new JsonObject(
            JToken.Parse(
              $$"""
              {
                "family": "{{family}}",
                "stages": [
                  { "thickness": 1.5, "acceptedBy": [ "grooved" ] },
                  { "thickness": 1.0, "acceptedBy": [ "grooved" ] }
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
      else
        registry.Contribute(route!);
    return registry;
  }

  private static FeedDecision Feed(WorkPiece piece, float tempC) =>
    MillFeed.Decide(
      GroovedSet,
      MillSchedule.For(GroovedSet, piece.Form.Name, Routes()),
      piece,
      0,
      tempC
    );

  private static ItemStack Stack(string code) =>
    new(new TestWorld().RegisterItem(code));

  [Theory]
  [InlineData("pile2", 2)]
  [InlineData("pile4", 4)]
  [InlineData("rodpile", 2)]
  public void Piles_are_two_by_two_by_five_n(string name, int bars) {
    Assert.True(StockFormRegistry.Shared.TryGet(name, out StockForm? form));

    Assert.Equal(2f, form!.BaseWidth);
    Assert.Equal(2f, form.BaseThickness);
    Assert.Equal(5f * bars, form.BaseLength);
    Assert.Equal(50 * bars, StockItemDefinitions.UnitsOf(name));
  }

  [Fact]
  public void A_pile_rolled_in_the_groove_is_as_wide_as_it_is_thick() {
    Assert.Equal(1.5f, Stock.Pile4.WidthAt(1.5f, "grooved"), 3);
    Assert.Equal(2f, Stock.Pile4.WidthAt(1.5f, "flat"), 3);
  }

  [Fact]
  public void A_cold_pile_is_refused_until_it_is_hot_enough_to_weld() {
    FeedDecision decision = Feed(WorkPiece.Fresh(Stock.Pile4), WeldC - 1f);

    Assert.Equal(FeedVerdict.WontWeld, decision.Verdict);
  }

  [Fact]
  public void A_cold_bloom_rolls() {
    WorkPiece unwelded = WorkPiece.Fresh(Stock.Bloom) with { Welded = false };

    FeedDecision decision = Feed(unwelded, 20f);

    Assert.Equal(FeedVerdict.Ok, decision.Verdict);
  }

  [Fact]
  public void A_welded_pile_rolls_on_cold() {
    WorkPiece welded = WorkPiece.Fresh(Stock.Pile4) with { Welded = true };

    Assert.Equal(FeedVerdict.Ok, Feed(welded, 20f).Verdict);
  }

  [Theory]
  [InlineData(WeldC)]
  [InlineData(1100f)]
  public void A_hot_unwelded_pile_rolls(float tempC) {
    WorkPiece pile = WorkPiece.Fresh(Stock.Pile4);

    Assert.False(pile.Welded);
    Assert.Equal(FeedVerdict.Ok, Feed(pile, tempC).Verdict);
  }

  [Fact]
  public void The_first_pass_welds_the_pile() {
    WorkPiece pile = WorkPiece.Fresh(Stock.Pile4);

    WorkPiece rolled = pile.Feed(1.5f);

    Assert.False(pile.Welded);
    Assert.True(rolled.Welded);
  }

  [Fact]
  public void Welded_survives_the_stack() {
    ItemStack stack = Stack("iiex:stock-pile4");

    WorkPiece.Fresh(Stock.Pile4).ToStack(stack);
    Assert.False(WorkPiece.FromStack(stack)!.Welded);

    (WorkPiece.Fresh(Stock.Pile4) with { Welded = true }).ToStack(stack);
    Assert.True(WorkPiece.FromStack(stack)!.Welded);
  }

  [Fact]
  public void A_pile_stack_with_no_attribute_reads_unwelded_and_a_bloom_welded() {
    ItemStack pile = Stack("iiex:stock-pile4");
    WorkPiece.Fresh(Stock.Pile4).ToStack(pile);
    pile.Attributes.RemoveAttribute("welded");
    ItemStack bloom = Stack("iiex:stock-bloom");
    WorkPiece.Fresh(Stock.Bloom).ToStack(bloom);
    bloom.Attributes.RemoveAttribute("welded");

    Assert.False(WorkPiece.FromStack(pile)!.Welded);
    Assert.True(WorkPiece.FromStack(bloom)!.Welded);
  }

  [Fact]
  public void A_pile_entering_as_feedstock_is_welded_and_a_bloom_is_untouched() {
    ItemStack pile = Stack("iiex:stock-pile2");
    pile.Attributes.SetString("stockForm", "pile2");
    ItemStack bloom = Stack("iiex:stock-bloom");
    bloom.Attributes.SetString("stockForm", "bloom");

    WorkPiece.MarkEntered(pile);
    WorkPiece.MarkEntered(bloom);

    Assert.True(WorkPiece.FromStack(pile)!.Welded);
    Assert.False(bloom.Attributes.HasAttribute("welded"));
  }
}
