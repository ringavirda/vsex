using System;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The vanilla plate rolled off a four-bar pile laid across the wide set.</summary>
public class PlatePileTests {
  private static RollSetSpec WideSet(double? barrelWidth = null) {
    ExItemDef def = RollSetItemDefinitions.Definitions("iiex").Single();
    JToken node = def.ToJson()["attributesByType"]!["*-flatwide"]!;
    var attributes = new JsonObject(node)[RollSetSpec.AttributeKey];
    JToken json = JToken.Parse(attributes.ToString());
    if (barrelWidth is { } width)
      json["barrelWidth"] = width;
    Assert.True(
      RollSetSpec.TryParse(
        new JsonObject(json),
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

  private static WorkPiece Rolled(WorkPiece piece, MillSchedule schedule) {
    foreach (float gap in schedule.Gaps)
      for (int round = 0; round < WorkPiece.FeedsPerGap; round++)
        piece = (piece with { Family = "flatwide" }).Feed(gap);
    return piece;
  }

  [Fact]
  public void A_four_bar_pile_rolls_to_one_vanilla_plate() {
    MillSchedule schedule = MillSchedule.For(WideSet(), "pile4", Routes())!;

    WorkPiece plate = Rolled(WorkPiece.Fresh(Stock.Pile4), schedule);

    Assert.Equal(new[] { 1.5f, 1.0f }, schedule.Gaps);
    Assert.Null(schedule.OutputAt(1.5f));
    Assert.Equal("game:metalplate-iron", schedule.OutputAt(1.0f));
    Assert.Equal(1f, plate.Thickness, 3);
    Assert.Equal(20f, plate.Width, 3);
    Assert.Equal(4f, plate.Length, 3);
    Assert.Equal(
      StockItemDefinitions.UnitsOf("pile4"),
      plate.Width * plate.Thickness * plate.Length * 2.5f,
      2
    );
  }

  [Fact]
  public void The_plate_pile_enters_across_the_wide_set() {
    WorkPiece wide = WorkPiece.Fresh(Stock.Pile4) with { Family = "flatwide" };
    WorkPiece grooved = wide with { Family = "grooved" };

    Assert.Equal(20f, wide.Width, 3);
    Assert.Equal(2f, wide.Length, 3);
    Assert.Equal(2f, grooved.Width, 3);
    Assert.Equal(20f, grooved.Length, 3);
  }

  [Theory]
  [InlineData(2.0f)]
  [InlineData(1.5f)]
  [InlineData(1.0f)]
  public void The_plate_pile_fits_the_24_barrel(float thickness) {
    WorkPiece piece = WorkPiece.Fresh(Stock.Pile4) with {
      Thickness = thickness,
    };
    MillSchedule schedule = MillSchedule.For(WideSet(), "pile4", Routes())!;

    Assert.False(MillFeed.TooWide(WideSet(), piece));
    Assert.NotEqual(
      FeedVerdict.TooWide,
      MillFeed.Decide(WideSet(), schedule, piece, 0).Verdict
    );
    Assert.True(MillFeed.TooWide(WideSet(16.0), piece));
  }

  [Fact]
  public void A_three_bar_pile_makes_no_plate() {
    Assert.False(WideSet().AcceptsForm("pile2"));
    Assert.Null(MillSchedule.For(WideSet(), "pile2", Routes()));
  }

  // Fails when a plate stage is drawn along x again (mutant: the three plate elements' x and z swapped back), which holds
  // a plate pile forward and back in the hand, as the pile is a long item.
  [Theory]
  [InlineData("PlatePile")]
  [InlineData("PlatePile150")]
  [InlineData("PlatePile100")]
  public void A_plate_stage_is_drawn_along_z(string element) {
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes", "forming", "pile.json")
      )
    );
    JObject stage = Assert.IsType<JObject>(
      ((JArray)shape["elements"]!).Single(e => (string?)e["name"] == element)
    );

    var (lo, hi) = Extent(stage, [0d, 0d, 0d]);

    Assert.True(
      hi[2] - lo[2] > 4 * (hi[0] - lo[0]),
      $"{element} spans x {hi[0] - lo[0]}, z {hi[2] - lo[2]}"
    );
  }

  // The box of the element and its children; a child's coordinates are offset from its parent's from.
  private static (double[] Lo, double[] Hi) Extent(
    JObject element,
    double[] offset
  ) {
    double[] lo =
    [
      .. ((JArray)element["from"]!).Select((t, i) => (double)t + offset[i]),
    ];
    double[] hi =
    [
      .. ((JArray)element["to"]!).Select((t, i) => (double)t + offset[i]),
    ];
    double[] origin = [.. lo];
    foreach (
      JObject child in ((JArray?)element["children"] ?? []).OfType<JObject>()
    ) {
      var (cLo, cHi) = Extent(child, origin);
      for (int i = 0; i < 3; i++) {
        lo[i] = Math.Min(lo[i], cLo[i]);
        hi[i] = Math.Max(hi[i], cHi[i]);
      }
    }
    return (lo, hi);
  }

  // Fails when the scale of a piece lying across the barrel swaps the base shape's axes (mutant: ScaleOf without its
  // broadside branch, which turns the z-long base into an x-long slab 10 times too wide).
  [Fact]
  public void A_piece_across_the_barrel_scales_the_z_long_base_in_place() {
    var plate = new WorkPiece(Stock.Pile4, 2f, 0f, "flatwide");

    Vec3f scale = StockMesh.ScaleOf(plate);

    Assert.Equal(1f, scale.X, 3);
    Assert.Equal(1f, scale.Z, 3);

    Vec3f longer = StockMesh.ScaleOf(plate with { Thickness = 1f });
    Assert.Equal(
      plate.LengthAt(1f, "flatwide") / Stock.Pile4.BaseWidth,
      longer.X,
      3
    );
    Assert.Equal(1f, longer.Z, 3);
  }
}
