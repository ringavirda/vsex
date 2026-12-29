using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shear;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The square bar rolled to a small square and the small square rolled alone to a heading rod, each
/// stage cut into four single pieces at the shear.</summary>
public class SmallSquareTests {
  private static RollSetSpec GroovedSet() {
    ExItemDef def = RollSetItemDefinitions.Definitions("iiex").Single();
    JToken node = def.ToJson()["attributesByType"]!["*-grooved"]!;
    Assert.True(
      RollSetSpec.TryParse(
        new JsonObject(node)[RollSetSpec.AttributeKey],
        out RollSetSpec? spec,
        out string? error
      ),
      error
    );
    return spec!;
  }

  private static ProcessRouteRegistry Routes() {
    var registry = new ProcessRouteRegistry();
    foreach (ProcessRoute route in ProcessRouteSeeds.Shipped())
      Assert.Empty(registry.Contribute(route));
    return registry;
  }

  private static MillSchedule Schedule(string form) =>
    MillSchedule.For(GroovedSet(), form, Routes())
    ?? throw new System.InvalidOperationException($"no schedule for {form}");

  private static WorkPiece Rolled(string form) {
    MillSchedule schedule = Schedule(form);
    WorkPiece piece = WorkPiece.Fresh(StockFormRegistry.Shared.All[form]) with {
      Family = "grooved",
    };
    foreach (float gap in schedule.Gaps)
      for (int round = 0; round < WorkPiece.FeedsPerGap; round++)
        piece = piece.Feed(gap);
    return piece;
  }

  private static StrokeJob? Job(string input, WorkPiece piece) =>
    StrokeJobs.For(
      ShearStationTests.Shipped(),
      BlockEntityShear.MachineKey,
      null,
      input,
      piece.Thickness,
      piece.Family
    );

  private static (float Width, float Thickness, float Length) Drawn(
    string form,
    float gap
  ) {
    MillSchedule schedule = Schedule(form);
    ProcessStage stage = schedule.Stages.Single(s =>
      ProcessRoute.SameThickness(s.Thickness, gap)
    );
    string shape = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      schedule.Route.Shape!.Replace("iiex:", "") + ".json"
    );
    return ShapeExtents.Of(shape, stage.Element);
  }

  [Fact]
  public void Square_bar_rolls_to_small_square_at_eighty_long() {
    WorkPiece piece = Rolled("squarebar");

    Assert.Equal(new[] { 0.5f }, Schedule("squarebar").Gaps);
    Assert.Equal(0.5f, piece.Thickness, 3);
    Assert.Equal(0.5f, piece.Width, 3);
    Assert.Equal(80f, piece.Length, 1);
  }

  [Fact]
  public void Small_square_crop_is_four_pieces_of_twelve_and_a_half() {
    WorkPiece piece = Rolled("squarebar");

    StrokeJob? job = Job("iiex:stock-squarebar", piece);

    Assert.NotNull(job);
    Assert.Equal("iiex:smallsquare", job!.Output);
    Assert.Equal(4, job.Count);
    Assert.Equal(12.5, RolledItemDefinitions.UnitsOf("smallsquare"));
    Assert.Equal(piece.Length / 4f, Stock.SmallSquare.BaseLength, 1);
  }

  [Fact]
  public void Small_square_rolls_alone_to_one_eighty_long_rod() {
    WorkPiece piece = Rolled("smallsquare");

    Assert.Equal(new[] { 0.25f }, Schedule("smallsquare").Gaps);
    Assert.Equal(0.25f, piece.Thickness, 3);
    Assert.Equal(0.25f, piece.Width, 3);
    Assert.Equal(80f, piece.Length, 1);
    Assert.False(piece.Form.IsPile);
  }

  [Fact]
  public void Heading_rod_crop_is_four_pieces_of_a_quarter_bundle() {
    WorkPiece piece = Rolled("smallsquare");

    StrokeJob? job = Job("iiex:stock-smallsquare", piece);

    Assert.NotNull(job);
    Assert.Equal("iiex:headingrod", job!.Output);
    Assert.Equal(4, job.Count);
    Assert.Equal(3.125, RolledItemDefinitions.UnitsOf("headingrod"));
    Assert.Equal(
      StockItemDefinitions.UnitsOf("smallsquare"),
      job.Count * RolledItemDefinitions.UnitsOf("headingrod")
    );
  }

  [Theory]
  [InlineData("squarebar", 0.5f, "iiex:stock-squarebar", "smallsquare")]
  [InlineData("smallsquare", 0.25f, "iiex:stock-smallsquare", "headingrod")]
  public void Every_new_form_is_mass_neutral(
    string form,
    float gap,
    string input,
    string output
  ) {
    WorkPiece piece = Rolled(form);
    (float width, float thickness, float length) = Drawn(form, gap);

    double units = piece.Width * piece.Thickness * piece.Length * 2.5;
    StrokeJob job = Job(input, piece)!;

    Assert.Equal(StockItemDefinitions.UnitsOf(form), units, 3);
    Assert.Equal(piece.Length, length, 0);
    Assert.Equal(piece.Width, width, 2);
    Assert.Equal(piece.Thickness, thickness, 2);
    Assert.Equal(units, job.Count * RolledItemDefinitions.UnitsOf(output), 3);
  }

  [Fact]
  public void A_cut_piece_rolls_in_as_the_next_form() {
    Assert.Equal(
      "iiex:stock-squarebar",
      StockFormRegistry.Shared.EntersAs("iiex:squarebar")
    );
    Assert.Equal(
      "iiex:stock-smallsquare",
      StockFormRegistry.Shared.EntersAs("iiex:smallsquare")
    );
  }
}
