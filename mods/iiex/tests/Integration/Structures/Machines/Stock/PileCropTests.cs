using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using IronIndustryExpanded.BlockStructures.Furnaces;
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
    for (
      int tick = 0;
      tick < 960 && (_shear.IsStroking || _shear.IsWaiting);
      tick++
    ) {
      if (_shear.IsWaiting)
        Assert.True(_shear.BeginNextStroke());
      ShearStationTests.Roll(_shear, 0.25f);
    }
    Assert.False(_shear.IsStroking || _shear.IsWaiting);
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

  private string StatusOf() {
    var info = new System.Text.StringBuilder();
    _shear.AppendStatus(info);
    return info.ToString();
  }

  // Fails when the next stroke arms itself (mutant: CompleteStroke arms it), or the waiting pile loads the run or
  // reads no wait line (mutants: waiting flag unset, waiting line removed).
  [Fact]
  public void A_piece_after_one_stroke_waits_for_the_click_and_the_second_parts_it() {
    ItemStack spare = StrandedPile();
    Assert.True(_shear.TryCrop(StrandedPile()).Accepted);
    int dropped = _world.Drops.Count;
    Assert.Equal(2, _shear.StrokesOf);

    RunStroke();
    for (int i = 0; i < 40; i++)
      ShearStationTests.Roll(_shear, 0.25f);

    Assert.True(_shear.IsWaiting);
    Assert.False(_shear.IsStroking);
    Assert.Equal(1, _shear.StrokesDone);
    Assert.Equal(dropped, _world.Drops.Count);
    Assert.Equal("iiex:stock-pile4", CodeOf(_shear.HeldPiece!));
    Assert.Equal(0f, _shear.LoadTorque(1f));
    string info = StatusOf();
    Assert.Contains("shear-waiting", info);
    Assert.DoesNotContain("shear-cut-draw", info);
    Assert.DoesNotContain("stroke-held", info);
    Assert.False(_shear.TryCrop(spare).Accepted);

    Assert.True(_shear.BeginNextStroke());
    Assert.True(_shear.IsStroking);
    Assert.DoesNotContain("shear-waiting", StatusOf());
    Assert.Contains("shear-stroking-of", StatusOf());
    RunStroke();

    Assert.False(_shear.IsWaiting);
    Assert.Equal(2, _world.Drops.Count - dropped);
    Assert.Equal(0, _shear.StrokesDone);
    Assert.False(_shear.BeginNextStroke());
  }

  // Fails when the wait or the stroke made is not saved (mutants: the persist attribute of the waiting flag, of the
  // strokes done, or of the job's strokes removed; the one-bar crop cut between sets the job's strokes to 1).
  [Fact]
  public void A_piece_after_one_stroke_survives_a_save_and_load() {
    ItemStack spare = RollTo(StrandedPile(), 1f);
    Assert.True(_shear.TryCrop(StrandedPile()).Accepted);
    int dropped = _world.Drops.Count;
    RunStroke();
    var tree = new TreeAttribute();
    _shear.ToTreeAttributes(tree);
    _shear.ReleaseStuckPiece();
    Assert.False(_shear.IsWaiting);
    Assert.True(_shear.TryCrop(spare).Accepted);
    Assert.NotNull(_shear.ReleaseStuckPiece());
    Assert.Equal(0, _shear.StrokesDone);

    _shear.FromTreeAttributes(tree, _world.World);

    Assert.True(_shear.IsWaiting);
    Assert.Equal(1, _shear.StrokesDone);
    Assert.Equal(2, _shear.StrokesOf);
    Assert.Equal("iiex:stock-pile4", CodeOf(_shear.HeldPiece!));
    Assert.True(_shear.BeginNextStroke());
    RunStroke();
    Assert.Equal(2, _world.Drops.Count - dropped);
  }

  // Fails when the wrench leaves the pile short, the count or the wait behind, or is refused while waiting (mutant:
  // ReleaseStuckPiece returns null unless stroking).
  [Fact]
  public void The_wrench_after_one_stroke_returns_the_pile_whole() {
    ItemStack pile = StrandedPile();
    WorkPiece whole = WorkPiece.FromStack(pile)!;
    Assert.True(_shear.TryCrop(pile).Accepted);
    int dropped = _world.Drops.Count;
    RunStroke();

    ItemStack? freed = _shear.ReleaseStuckPiece();

    Assert.NotNull(freed);
    Assert.Equal("iiex:stock-pile4", CodeOf(freed!));
    Assert.Equal(whole, WorkPiece.FromStack(freed!));
    Assert.Equal(0, _shear.StrokesDone);
    Assert.False(_shear.IsStroking);
    Assert.False(_shear.IsWaiting);
    Assert.Equal(dropped, _world.Drops.Count);
  }

  // Fails when any shipped crop but the pile's takes more than one stroke (mutant: a second row given strokes), or
  // when a one-stroke crop holds its piece past the first (mutant: the strokes of the job read as 2 in TryCrop).
  [Fact]
  public void The_other_crops_take_one_stroke() {
    JobRegistry jobs = ShearStationTests.Shipped();

    Assert.Equal(
      ["iiex:stock-pile4"],
      jobs.JobsOf(BlockEntityShear.MachineKey)
        .Select(ExpandedLib.Industry.Benches.StrokeJob.Of)
        .Where(j => j.Strokes != 1)
        .Select(j => j.Input)
    );
    ItemStack bars = RollTo(StrandedPile(), 1f);
    int dropped = _world.Drops.Count;
    Assert.True(_shear.TryCrop(bars).Accepted);
    Assert.Equal(1, _shear.StrokesOf);
    RunStroke();
    Assert.False(_shear.IsStroking);
    Assert.False(_shear.IsWaiting);
    Assert.Single(
      _world.Drops.Skip(dropped),
      d => CodeOf(d) == "iiex:squarebar"
    );
  }
}
