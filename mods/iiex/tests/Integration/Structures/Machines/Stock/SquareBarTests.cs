using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Benches;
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

/// <summary>Square bar rolled off the piles on the grooved set, and vanilla's rod entering as a welded
/// two-bar pile.</summary>
public class SquareBarTests {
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

  private static WorkPiece Rolled(WorkPiece piece, MillSchedule schedule) {
    foreach (float gap in schedule.Gaps)
      for (int round = 0; round < WorkPiece.FeedsPerGap; round++)
        piece = (piece with { Family = "grooved" }).Feed(gap);
    return piece;
  }

  [Theory]
  [InlineData("pile2", "iiex:stock-pile2", 2, 40f)]
  [InlineData("pile4", "iiex:stock-pile4", 4, 80f)]
  public void Two_and_four_bar_piles_shear_into_two_and_four_square_bars(
    string form,
    string code,
    int bars,
    float length
  ) {
    MillSchedule schedule = Schedule(form);
    WorkPiece rolled = Rolled(
      WorkPiece.Fresh(StockFormRegistry.Shared.All[form]),
      schedule
    );

    StrokeJob? job = StrokeJobs.For(
      ShearStationTests.Shipped(),
      BlockEntityShear.MachineKey,
      null,
      code,
      rolled.Thickness,
      rolled.Family
    );

    Assert.Equal(length, rolled.Length, 1);
    Assert.NotNull(job);
    Assert.Equal("iiex:squarebar", job!.Output);
    Assert.Equal(bars, job.Count);
    Assert.Equal(
      StockItemDefinitions.UnitsOf(form),
      job.Count * RolledItemDefinitions.UnitsOf("squarebar")
    );
    Assert.Null(schedule.OutputAt(1.0f));
  }

  // Fails when the grooved exponent is not -1 (the bloom is 2 wide at 1.0), the 1.0 stage loses its code (no square bar),
  // or the Merchant stages stay on the grooved branch (the walk ends at 0.5 as a merchant bar).
  [Fact]
  public void A_bloom_on_the_grooved_set_is_rolled_to_one_square_bar() {
    MillSchedule schedule = Schedule("bloom");

    Assert.Equal(
      [1.75f, 1.5f, 1.25f, 1.0f],
      Routes()
        .Route("bloom")!
        .Stages.Where(s => s.IsAcceptedBy("grooved"))
        .Select(s => s.Thickness)
    );
    Assert.Equal([1.5f, 1.0f], schedule.Gaps);
    Assert.Equal("iiex:squarebar", schedule.OutputAt(1.0f));

    WorkPiece piece = WorkPiece.Fresh(Stock.Bloom) with { Family = "grooved" };
    float[] lengths = [6.53f, 8.89f, 12.8f, 20f];
    float[] stages = [1.75f, 1.5f, 1.25f, 1.0f];
    for (int i = 0; i < stages.Length; i++)
      Assert.Equal(lengths[i], piece.LengthAt(stages[i]), 2);

    foreach (float gap in schedule.Gaps)
      for (int round = 0; round < WorkPiece.FeedsPerGap; round++)
        piece = piece.Feed(gap);

    Assert.Equal(1f, piece.Thickness, 3);
    Assert.Equal(1f, piece.Width, 3);
    Assert.Equal(20f, piece.Length, 2);
    Assert.Equal(
      StockItemDefinitions.UnitsOf("bloom"),
      RolledItemDefinitions.UnitsOf("squarebar")
    );
  }

  [Theory]
  [InlineData("pile2", 1.5f)]
  [InlineData("pile2", 1.0f)]
  [InlineData("pile4", 1.5f)]
  [InlineData("pile4", 1.0f)]
  public void A_piles_drawn_stage_is_as_long_as_the_piece_it_stands_for(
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
    WorkPiece piece = WorkPiece.Fresh(StockFormRegistry.Shared.All[form]);
    foreach (float g in schedule.Gaps.TakeWhile(g => g >= gap))
      for (int round = 0; round < WorkPiece.FeedsPerGap; round++)
        piece = (piece with { Family = "grooved" }).Feed(g);

    (_, float thickness, float length) = ShapeExtents.Of(shape, stage.Element);

    Assert.Equal(gap, thickness, 2);
    Assert.Equal(piece.Length, length, 0);
  }

  [Fact]
  public void The_square_bar_route_walks_the_rod_gaps() {
    ProcessRoute route = Routes().Route("pile4")!;
    float[] expected = [1.75f, 1.5f, 1.25f, 1.0f];

    Assert.Equal(
      expected,
      route
        .Stages.Where(s => s.IsAcceptedBy("grooved"))
        .Select(s => s.Thickness)
    );
    Assert.Equal(
      route.Stages.Where(s => s.HalfStep).Select(s => s.Thickness),
      new[] { 1.75f, 1.25f }
    );
  }

  [Theory]
  [InlineData("pile2")]
  [InlineData("pile4")]
  public void A_pile_fed_down_its_route_lands_every_half_step(string form) {
    MillSchedule schedule = Schedule(form);
    WorkPiece piece = WorkPiece.Fresh(StockFormRegistry.Shared.All[form]) with {
      Family = "grooved",
      Welded = true,
    };
    float[] landed = [1.75f, 1.5f, 1.25f, 1.0f];
    var seen = new System.Collections.Generic.List<float>();

    for (int feed = 0; feed < landed.Length; feed++) {
      FeedPlan plan = MillFeed.Plan(
        GroovedSet(),
        schedule,
        piece,
        wide: false,
        screwGap: 0f,
        needed: null
      );
      Assert.Equal(FeedPlanKind.Next, plan.Kind);
      FeedDecision decision = MillFeed.Decide(
        GroovedSet(),
        schedule,
        piece,
        plan.Rung
      );
      Assert.True(decision.Accepted, decision.Verdict.ToString());
      piece = piece.Feed(schedule.Gaps[plan.Rung]);
      seen.Add(piece.Thickness);
    }

    Assert.Equal(landed, seen);
    Assert.Equal(
      FeedPlanKind.Finished,
      MillFeed.Plan(GroovedSet(), schedule, piece, false, 0f, null).Kind
    );
  }

  [Fact]
  public void Rod_iron_rolls_cold_as_a_welded_pile() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    Block block = TestBlocks.Configure(
      new BlockRollingMill(),
      "iiex:forming-rollingmill-n",
      1,
      ("type", "rollingmill"),
      ("orientation", "n")
    );
    var mill = new BlockEntityRollingMill();
    world.Place(new BlockPos(0, 1, 0), block, mill);
    world.Initialize(mill);
    Item stock = world.RegisterItem("iiex:stock-pile2");
    stock.Attributes = new JsonObject(
      JToken.Parse("""{ "stockForm": "pile2" }""")
    );
    var rod = new ItemStack(world.RegisterItem("game:rod-iron"));
    rod.Collectible.SetTemperature(world.World, rod, 20f);

    ItemStack? admitted = mill.Admit(rod);

    Assert.Equal("iiex:stock-pile2", admitted?.Collectible?.Code?.ToString());
    WorkPiece piece = WorkPiece.FromStack(admitted)!;
    Assert.Equal("pile2", piece.Form.Name);
    Assert.True(piece.Welded);
    RollSetSpec set = GroovedSet();
    Assert.Equal(
      FeedVerdict.Ok,
      MillFeed.Decide(set, Schedule("pile2"), piece, 0, 20f).Verdict
    );
  }
}
