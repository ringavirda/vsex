using System;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The rod pile on the shipped grooved set and route: one welding pass at its own gauge, claimed as vanilla's
/// iron rod.</summary>
[Collection(ItemViewsCollection.Name)]
public class RodPileTests : IDisposable {
  private const string RodCode = "game:rod-iron";
  private const float HotC = 1100f;

  private readonly TestWorld _world = new();
  private readonly BlockEntityRollingMill _mill = new();

  public RodPileTests() {
    _world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    foreach (
      string code in new[]
      {
        "iiex:stock-rodpile",
        "iiex:stock-pile4",
        "iiex:stock-pile2",
        RodCode,
      }
    )
      _world.RegisterItem(code);

    var block = TestBlocks.Configure(
      new BlockRollingMill(),
      "iiex:forming-rollingmill-n",
      1,
      ("type", "rollingmill"),
      ("orientation", "n")
    );
    block.SetNetworkTypeForTest("rollingmill");
    block.ApplyOrientationForTest("we");
    var pos = new BlockPos(0, 0, 0);
    _world.Place(pos, block, _mill);
    _world.Attach(_mill);
    _world.AddNode(pos, "mpshaft");
    ReflectionHelpers.SetProperty(_mill, "NetworkSystem", _world.Networks);
    var routes = new ProcessRouteRegistry();
    foreach (ProcessRoute route in ProcessRouteSeeds.Shipped())
      Assert.Empty(routes.Contribute(route));
    ReflectionHelpers.SetProperty(_mill, "Routes", routes);
    Assert.True(_mill.TryFitRollSet(GradeCarryTests.GroovedSet(_world), out _));
    GradeCarryTests.Resolve(_world);
  }

  public void Dispose() => GradeLadders.Shared.Clear();

  private ItemStack Pile(int grade = 1, float tempC = HotC) {
    var stack = new ItemStack(
      _world.World.GetItem(new AssetLocation("iiex:stock-rodpile"))!
    );
    WorkPiece.Fresh(Stock.RodPile).ToStack(stack);
    Grades.Set(stack, grade);
    stack.Collectible.SetTemperature(_world.World, stack, tempC);
    return stack;
  }

  private TestPlayer Holding(ItemStack stack) {
    var player = TestPlayer.Create(_world);
    // A hot hand would drop its stack when the slot is marked dirty.
    player.GameMode = EnumGameMode.Creative;
    player.Hold(stack);
    return player;
  }

  // Fails when the weld is refused as no reduction (mutant: the weld clause out of Plan or Decide), the welded pile leaves as stock,
  // or the rod is not a grade up (mutant: Grades.Raise skipped). No. 3 is the top and stays.
  [Theory]
  [InlineData(1, 2)]
  [InlineData(2, 3)]
  [InlineData(3, 3)]
  public void One_hot_click_welds_the_pile_into_a_rod_one_grade_up(
    int laid,
    int rod
  ) {
    TestPlayer player = Holding(Pile(laid));

    Assert.True(RollingMillFeedTests.ClickFeed(_world, _mill, player));
    Assert.True(_mill.IsRolling);
    Assert.Equal(-5.375f, _mill.GrooveX, 3);
    Assert.True(_mill.AdvancePass(1f, speed: 100f));

    ItemStack ejected = Assert.Single(_world.Drops);
    Assert.Equal(RodCode, ejected.Collectible.Code.ToString());
    Assert.Equal(1, ejected.StackSize);
    Assert.Equal(rod, Grades.Of(ejected));
  }

  // Fails when a pile under welding heat is taken (mutant: the heat test moved after the weld).
  [Fact]
  public void A_pile_under_welding_heat_stays_in_the_hand() {
    ItemStack cold = Pile(tempC: IiexValues.RollingTempC - 1f);
    Assert.Equal(FeedVerdict.WontWeld, _mill.TryFeed(cold, 0).Verdict);
    TestPlayer player = Holding(cold);

    RollingMillFeedTests.ClickFeed(_world, _mill, player);

    Assert.False(_mill.IsRolling);
    Assert.Same(cold, player.ActiveSlot.Itemstack);
  }

  // Fails when the welding pass runs free or at another draft (mutant: WeldDraft 0 refuses the bite; mutant: WeldDraft
  // 0.1). 2 wide on rolls of 3.7, so 1,000 x 2 x 0.25 x 3.7.
  [Fact]
  public void The_welding_pass_loads_the_stand_as_a_quarter_draft() {
    Assert.True(_mill.TryFeed(Pile(), 0).Accepted);

    Assert.Equal(
      1850f,
      _mill.LoadTorque(1f) * BlockEntityRollingMill.RunNodes,
      0
    );
  }

  // Fails when a welded piece at its own gauge is taken for a second weld (mutant: WeldsAt ignores Welded).
  [Fact]
  public void A_welded_rod_pile_has_no_pass_left() {
    WorkPiece welded = WorkPiece.Fresh(Stock.RodPile) with { Welded = true };
    ItemStack stack = Pile();
    welded.ToStack(stack);

    Assert.Equal(FeedPlanKind.Finished, _mill.PlanFeed(welded).Kind);
    Assert.Equal(FeedVerdict.NoReduction, _mill.TryFeed(stack, 0).Verdict);
  }

  // Fails when an unwelded pile is sent to a 2.0 groove its route has no rung for (mutant: Plan reads the drawn grooves
  // and not the route).
  [Fact]
  public void A_four_bar_pile_and_a_rod_go_to_the_first_thinner_groove() {
    FeedPlan pile = _mill.PlanFeed(WorkPiece.Fresh(Stock.Pile4));
    FeedPlan rod = _mill.PlanFeed(
      WorkPiece.Fresh(Stock.Pile2) with {
        Welded = true,
      }
    );

    Assert.Equal((FeedPlanKind.Next, 1.5f), (pile.Kind, pile.To));
    Assert.Equal((FeedPlanKind.Next, 1.5f), (rod.Kind, rod.To));
  }

  // Fails when the weld is applied at the bite and not at the pass's end: a jammed pile broken out would leave welded.
  [Fact]
  public void A_pile_broken_out_mid_weld_is_still_unwelded() {
    Assert.True(_mill.TryFeed(Pile(), 0).Accepted);
    Assert.False(_mill.AdvancePass(0.1f, speed: 1f));

    _mill.OnBlockBroken();

    ItemStack pile = _world.Drops.Single(d =>
      d.Collectible.Code.ToString() == "iiex:stock-rodpile"
    );
    Assert.False(WorkPiece.FromStack(pile)!.Welded);
    Assert.Equal(1, Grades.Of(pile));
  }

  // Fails when the info reads the weld as a draft, 2.0 to 1.75 (mutant: the welding line out of GetBlockInfo), or tells
  // a pile in the hand no next pass (mutant: the weld case out of AppendNextPass).
  [Fact]
  public void The_info_names_the_weld_before_and_during_the_pass() {
    using var rig = new WindowRig(1f, 800, 600);
    rig.LoadLang(
      "iiex",
      Path.Combine(RepoPaths.Assets("iiex"), "lang", "en.json")
    );
    TestPlayer player = Holding(Pile());
    string Info() {
      var text = new StringBuilder();
      _mill.GetBlockInfo(player.Player, text);
      return text.ToString();
    }
    string gauge = BlockEntityRollingMill.Gauge(2f);

    Assert.Contains($"Next pass: welds the pile at {gauge}", Info());
    Assert.True(_mill.TryFeed(Pile(), 0).Accepted);
    Assert.Contains($"Welding the pile at {gauge}", Info());
    Assert.DoesNotContain("Rolling:", Info());
  }
}
