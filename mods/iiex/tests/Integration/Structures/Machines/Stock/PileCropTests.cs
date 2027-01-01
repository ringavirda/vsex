using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shear;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The four-bar pile at grooved 1.25 parted into two two-bar piles at the shear, and the two pieces taken
/// on through the mill and the shear to the heading rod, on the shipped routes and jobs.</summary>
[Collection(ItemViewsCollection.Name)]
public class PileCropTests : IDisposable {
  private const float ForgedC = 1100f;
  private const float CropC = 1000f;

  private readonly TestWorld _world;
  private readonly BlockEntityShear _shear;
  private readonly BlockEntityRollingMill _mill = new();
  private readonly ProcessRouteRegistry _routes = new();

  public PileCropTests() {
    (_world, _shear, BlockPos shearAt) = ShearStationTests.Shear(
      ShearStationTests.Shipped()
    );
    foreach (
      ExItemDef def in StockItemDefinitions
        .Definitions("iiex")
        .Concat(RolledItemDefinitions.Definitions("iiex"))
    ) {
      string code = $"{def.Domain}:{def.Code}";
      Item item =
        _world.GetItem(new AssetLocation(code)) ?? _world.RegisterItem(code);
      item.Attributes = new JsonObject(def.ToJson()["attributes"]);
    }
    _shear.TryFitBlades(ShearStationTests.Blades(_world, 1), out _);
    ShearStationTests.Turning(_world, shearAt);

    foreach (ProcessRoute route in ProcessRouteSeeds.Shipped())
      Assert.Empty(_routes.Contribute(route));
    var block = TestBlocks.Configure(
      new BlockRollingMill(),
      "iiex:forming-rollingmill-n",
      1,
      ("type", "rollingmill"),
      ("orientation", "n")
    );
    block.SetNetworkTypeForTest("rollingmill");
    block.ApplyOrientationForTest("n");
    var millAt = new BlockPos(20, 1, 0);
    _world.Place(millAt, block, _mill);
    _world.Attach(_mill);
    _world.AddNode(millAt, "mpshaft");
    ReflectionHelpers.SetProperty(_mill, "NetworkSystem", _world.Networks);
    ReflectionHelpers.SetProperty(_mill, "Routes", _routes);
    Assert.True(_mill.TryFitRollSet(GradeCarryTests.GroovedSet(_world), out _));
    GradeCarryTests.Resolve(_world);
  }

  public void Dispose() => GradeLadders.Shared.Clear();

  private static string CodeOf(ItemStack stack) =>
    stack.Collectible.Code.ToString();

  private float HeatOf(ItemStack stack) =>
    stack.Collectible.GetTemperature(_world.World, stack);

  // Rolls a piece on the grooved set to `gauge`, at welding heat before every feed.
  private ItemStack RollTo(ItemStack offered, float gauge) {
    ItemStack piece = WorkPiece.Admit(_world.World, offered)!;
    while (WorkPiece.FromStack(piece) is { } at && at.Thickness > gauge) {
      piece.Collectible.SetTemperature(_world.World, piece, ForgedC);
      MillSchedule schedule = MillSchedule.For(
        _mill.RollSet,
        at.Form.Name,
        _routes
      )!;
      FeedDecision decision = _mill.TryFeed(
        piece,
        schedule.RungAt(MillFeed.NextRung(schedule, at)!.Value)
      );
      Assert.True(
        decision.Accepted,
        $"{at.Form.Name} at {at.Thickness}: {decision.Verdict}"
      );
      Assert.True(_mill.AdvancePass(1f, speed: 100f));
      piece = _world.Drops[^1];
    }
    return piece;
  }

  // Everything one stroke hands out.
  private List<ItemStack> Cut(ItemStack piece) {
    int before = _world.Drops.Count;
    ShearDecision decision = _shear.TryCrop(piece);
    Assert.True(decision.Accepted, $"{CodeOf(piece)}: {decision.Verdict}");
    RunStroke();
    Assert.False(_shear.IsStroking);
    return [.. _world.Drops.Skip(before)];
  }

  // A pile of No. 1 bars welded and rolled to the half-step of the 1.0 gap, at the crop's heat.
  private ItemStack StrandedPile() {
    var pile = new ItemStack(
      _world.GetItem(new AssetLocation("iiex:stock-pile4"))!
    );
    WorkPiece.Fresh(Stock.Pile4).ToStack(pile);
    Grades.Set(pile, 1);
    ItemStack rolled = RollTo(pile, 1.25f);
    rolled.Collectible.SetTemperature(_world.World, rolled, CropC);
    return rolled;
  }

  // Fails when the crop hands out one fresh pile and a tallied remainder (mutant: Parted returns null), or when the
  // pieces lose the gauge and gap, the grade or the heat (mutants: each of the three carries in Parted removed).
  [Fact]
  public void The_crop_parts_the_pile_into_two_at_its_gauge_grade_and_heat() {
    ItemStack pile = StrandedPile();
    WorkPiece whole = WorkPiece.FromStack(pile)!;
    Assert.Equal(
      HollowFireLayout.Refusal.TooLong,
      HollowFireLayout.Admit(whole)
    );

    List<ItemStack> pieces = Cut(pile);

    Assert.Equal(2, pieces.Count);
    Assert.All(
      pieces,
      piece => {
        Assert.Equal("iiex:stock-pile2", CodeOf(piece));
        Assert.Equal(1, piece.StackSize);
        WorkPiece half = WorkPiece.FromStack(piece)!;
        Assert.Equal(whole with { Form = Stock.Pile2 }, half);
        Assert.Equal(whole.Length / 2f, half.Length, 3);
        Assert.Equal(2, Grades.Of(piece));
        Assert.Equal(CropC, HeatOf(piece), 1f);
        Assert.Equal(
          HollowFireLayout.Refusal.None,
          HollowFireLayout.Admit(half)
        );
      }
    );
  }

  // Fails when a job with no stage, whose output comes as a stack of its whole count, hands that stack out once a piece
  // (mutant: the stack size in Parted not set to 1).
  [Fact]
  public void A_whole_item_job_giving_stock_hands_out_its_count_once() {
    JobRegistry jobs = ShearStationTests.Holding(
      "iiex:stock-pile4",
      "iiex:stock-pile2",
      2
    );
    ReflectionHelpers.SetProperty(_shear, "Jobs", jobs);

    List<ItemStack> pieces = Cut(StrandedPile());

    Assert.Equal([1, 1], pieces.Select(p => p.StackSize));
  }

  // Fails when a parted piece keeps the four-bar form or comes out tallied, which the mill or the shear then refuses
  // (mutant: Cropped left at 1 in Parted), or one cut of a half leaves stock over (mutant: LastCut false).
  [Fact]
  public void Both_halves_roll_on_to_heading_rod() {
    foreach (ItemStack half in Cut(StrandedPile())) {
      List<ItemStack> first = Cut(RollTo(half, 1f));
      Assert.Equal(["iiex:squarebar", "iiex:squarebar"], first.Select(CodeOf));
      Assert.All(first, d => Assert.Equal(2, Grades.Of(d)));
      ItemStack bar = first[0];

      ItemStack small = Cut(RollTo(bar, 0.5f))
        .Single(d => CodeOf(d) == "iiex:smallsquare");
      Assert.Single(
        Cut(RollTo(small, 0.25f)),
        d => CodeOf(d) == "iiex:headingrod"
      );
    }
  }

  // Runs the stroke under way to its end: the piece is then parted or held between strokes.
  private void RunStroke() {
    for (int i = 0; i < 400 && _shear.IsStroking; i++)
      ShearStationTests.Roll(_shear, 0.25f);
  }

  // Fails when a shipped crop asks for a second stroke (mutant: "strokes" 2 back in stock-pile4-125-stock-pile2.json).
  [Fact]
  public void Every_crop_takes_one_stroke() {
    Assert.All(
      ShearStationTests
        .Shipped()
        .JobsOf(BlockEntityShear.MachineKey)
        .Select(ExpandedLib.Industry.Benches.StrokeJob.Of),
      j => Assert.Equal(1, j.Strokes)
    );
  }

  // Fails when the pile at 1.25 is held for a second click, or hands its halves out at the end of the stroke instead of
  // the end of the cut (mutant: CompleteCut called from CompleteStroke).
  [Fact]
  public void The_thick_pile_is_parted_in_one_cut() {
    ItemStack pile = StrandedPile();
    int dropped = _world.Drops.Count;
    Assert.True(_shear.TryCrop(pile).Accepted);

    for (int i = 0; i < 400 && _shear.IsCutting; i++)
      ShearStationTests.Roll(_shear, 0.25f);

    Assert.True(_shear.IsStroking);
    Assert.Null(_shear.HeldPiece);
    Assert.Equal(
      ["iiex:stock-pile2", "iiex:stock-pile2"],
      _world.Drops.Skip(dropped).Select(CodeOf)
    );
  }
}
