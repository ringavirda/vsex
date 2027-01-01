using System;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.Shear;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shear out of a save in each state of its stroke, broken in each, and under two players.</summary>
public partial class ShearStationTests {
  private const string Pile4Code = "iiex:stock-pile4";

  private static int Dropped(TestWorld world, string code) =>
    world
      .Drops.Where(d => d.Collectible.Code.ToString() == code)
      .Sum(d => d.StackSize);

  // A shear entity read from `tree` before it has an api, as a chunk loads it, in place of the one at `pos`.
  private static BlockEntityShear Load(
    TestWorld world,
    BlockPos pos,
    JobRegistry jobs,
    ITreeAttribute tree,
    double angle = 0d
  ) {
    tree.SetInt("posx", pos.X);
    tree.SetInt("posy", pos.Y);
    tree.SetInt("posz", pos.Z);
    Block block = world.GetBlock(pos);
    var shear = new TestShear(jobs) { Pos = pos, Block = block };
    Runs.Add(shear, Tuple.Create(world, pos));
    shear.FromTreeAttributes(tree, world.World);
    world.Place(pos, block, shear);
    shear.Behaviors.Add(Constructable(shear, Stages - 1));
    world.Initialize(shear);
    PlantRcc(shear, Stages - 1);
    Turning(world, pos, angle: angle);
    return shear;
  }

  // The shear iiex 0.7.0 saved in mid-stroke over a 4-bar pile. `between` puts that pile at 1.25 between its two
  // strokes: no radians left and one stroke of two done.
  private static JObject Save070(bool between) {
    var tree = (JObject)
      AlphaTrees
        .All.Where(s =>
          s.Release == "iiex-0.7.0" && s.Class == "iiex.BlockEntityShear"
        )
        .Single(s => (float?)s.Tree["benchRemaining:float"] > 0f)
        .Tree.DeepClone();
    if (between) {
      tree["benchRemaining:float"] = 0f;
      tree["shearWaiting:bool"] = true;
      tree["shearStrokesOf:int"] = 2;
      tree["shearStrokesDone:int"] = 1;
      tree["shearGauge:float"] = 1.25f;
      tree["shearWidth:float"] = 1.25f;
      tree["inventory"]!["slots"]!["1:itemstack"]!["attributes"]![
        "stockThickness:float"
      ] = 1.25f;
    }
    return tree;
  }

  // Fails when a piece 0.7.0 saved under the blades is lost, cut twice or never cut (mutants: PullLever does not
  // arm the stroke; StrokeLeft goes on by the radians saved), or the wrench does not free it.
  [Theory]
  [InlineData(false, false)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public void A_piece_0_7_0_saved_in_the_shear_is_cut_once_or_freed(
    bool between,
    bool wrench
  ) {
    JobRegistry jobs = between
      ? Holding(Pile4Code, StockCode, 2, 1.25f, "grooved", torque: 0f, tier: 0)
      : Holding(Pile4Code, ProductCode, 4, 1f, "grooved", torque: 0f, tier: 0);
    (TestWorld world, _, BlockPos pos) = Shear(jobs);
    using (world) {
      world.RegisterItem(Pile4Code);
      Item steel = world.RegisterItem("iiex:shearblade-steel");
      steel.Attributes = new JsonObject(
        JToken.Parse(
          """{ "machinetool": { "schema": 2, "tier": 2, "kind": "shearblade" } }"""
        )
      );
      BlockEntityShear shear = Load(
        world,
        pos,
        jobs,
        AlphaTrees.Build(Save070(between), world.World)
      );

      Assert.Equal(2, shear.BladeTier);
      Assert.Equal(between, shear.IsResting);
      Assert.Equal(!between, shear.IsCutting);
      if (wrench) {
        Assert.Equal(
          Pile4Code,
          shear.ReleasePiece()?.Collectible.Code.ToString()
        );
        Assert.False(shear.IsStroking);
        Assert.Empty(world.Drops);
        return;
      }

      if (between)
        Assert.Equal(ShearVerdict.Ok, shear.PullLever());
      Roll(shear, 0.25f);
      Assert.InRange(
        shear.Remaining,
        BlockEntityShear.StrokeAngleRad - 0.26f,
        FromTooth(ShearCrank.ToothRad)
      );
      for (int tick = 0; tick < 240 && shear.IsStroking; tick++)
        Roll(shear, 0.25f);

      Assert.False(shear.IsStroking);
      Assert.Null(shear.HeldPiece);
      Assert.Equal(between ? 0 : 1, Dropped(world, Pile4Code));
      Assert.Equal(between ? 2 : 0, Dropped(world, StockCode));
      Assert.Equal(between ? 0 : 1, Dropped(world, ProductCode));
    }
  }

  // A bladed shear whose stroke stands `state`: "idle", its piece at "rest", waiting for its "tooth", in the "cut" or on the "return" after
  // it.
  private static (TestWorld World, BlockEntityShear Shear, BlockPos Pos) At(
    string state,
    JobRegistry jobs
  ) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(jobs);
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos, angle: 0.5d);
    if (state == "idle")
      return (world, shear, pos);
    Assert.True(shear.TryLay(Stock(world)).Accepted);
    if (state == "rest")
      return (world, shear, pos);
    Assert.Equal(ShearVerdict.Ok, shear.PullLever());
    if (state == "cut")
      IntoCut(shear, 1f);
    while (state == "return" && shear.IsCutting)
      Roll(shear, 0.25f);
    Assert.True(shear.IsStroking);
    Assert.Equal(state != "return", shear.IsCutting);
    return (world, shear, pos);
  }

  // Fails when a shear broken in some state keeps or doubles its blades or its piece (mutant: OnBlockBroken leaves
  // _piece in its slot, or does not eject it).
  [Theory]
  [InlineData("idle", 0, 0)]
  [InlineData("rest", 1, 0)]
  [InlineData("tooth", 1, 0)]
  [InlineData("cut", 1, 0)]
  [InlineData("return", 0, 2)]
  public void A_shear_broken_in_any_state_drops_all_it_holds_once(
    string state,
    int stock,
    int products
  ) {
    (TestWorld world, BlockEntityShear shear, _) = At(state, Registry());

    shear.OnBlockBroken();

    Assert.Single(world.Drops, d => MachineTool.TierOf(d) == 1);
    Assert.Equal(stock, Dropped(world, StockCode));
    Assert.Equal(products, Dropped(world, ProductCode));
    Assert.All(shear.Inventory, slot => Assert.True(slot.Empty));
  }

  // Fails when a shear unloaded in mid-stroke comes back on another tooth, without its piece, cuts it twice or hangs
  // (mutant: shearTooth not persisted). The run comes back at another angle.
  [Theory]
  [InlineData("tooth")]
  [InlineData("cut")]
  [InlineData("return")]
  public void A_shear_unloaded_in_mid_stroke_ends_it_once(string state) {
    JobRegistry jobs = Registry();
    (TestWorld world, BlockEntityShear before, BlockPos pos) = At(state, jobs);
    var tree = new TreeAttribute();
    before.ToTreeAttributes(tree);

    BlockEntityShear shear = Load(world, pos, jobs, tree, angle: 41.3d);
    Assert.Equal(before.Remaining, shear.Remaining, 3);
    Assert.InRange(before.Tooth, 0, ShearCrank.Teeth - 1);
    Assert.Equal(before.Tooth, shear.Tooth);
    for (int tick = 0; tick < 240 && shear.IsStroking; tick++)
      Roll(shear, 0.25f);

    Assert.False(shear.IsStroking);
    Assert.Null(shear.HeldPiece);
    Assert.Equal(1, shear.BladeTier);
    Assert.Equal(2, Dropped(world, ProductCode));
    Assert.Equal(0, Dropped(world, StockCode));
  }

  // Fails when the second of two players at the shear in one tick loses stock, or both free the one piece (mutant:
  // OnFillerInteractStart goes on past a refused crop).
  [Fact]
  public void Two_players_in_one_tick_lay_and_free_one_piece() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = At(
      "idle",
      Registry()
    );
    var block = (BlockShear)world.GetBlock(pos);
    TestPlayer first = world.Player();
    TestPlayer second = world.Player();
    void Click(TestPlayer player) =>
      ((IFillerInteractionTarget)block).OnFillerInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = pos, SelectionBoxId = "nest" },
        block.NestCell(pos)
      );

    first.Hold(Stock(world));
    second.Hold(Stock(world));
    Click(first);
    shear.PullLever();
    Click(second);

    Assert.True(shear.IsCutting);
    Assert.True(first.ActiveSlot.Empty);
    Assert.Equal(1, second.ActiveSlot.StackSize);
    Assert.Equal(["iiex-bench-midstroke"], Told(second));

    first.Hold(Held(world, "game:wrench-iron"));
    second.Hold(Held(world, "game:wrench-iron"));
    Click(first);
    Click(second);

    Assert.True(Has(first, StockCode));
    Assert.False(Has(second, StockCode));
    Assert.Empty(world.Drops);
  }

  // Fails when a player at a shear that stopped with its lever up and no piece in it is told to take the piece out
  // (mutant: BusyError does not ask IsCutting).
  [Fact]
  public void Blades_changed_on_an_empty_return_are_told_to_wait() {
    (TestWorld world, _, BlockPos pos) = At("return", Registry());
    Stopped(world, pos);

    Assert.Equal(
      "iiex-bench-midstroke",
      BladeClick(world, pos, Blades(world, 2))
    );
  }

  // Fails when a server that set 40,000 J for itself leaves a player's piece in a shear its run cannot turn.
  [Fact]
  public void A_piece_the_strength_of_0_7_0_stalls_comes_out_whole() {
    StockForm pile = Probe(1.25f, 1.25f);
    float strength = IiexValues.ShearHotStrength;
    Tests.Stock.Register(pile);
    try {
      IiexValues.Edit(c => c.ShearHotStrength = 40_000f);
      (TestWorld world, BlockEntityShear shear) = OnWheel(0f);
      using (world) {
        shear.TryFitBlades(Blades(world, 1), out _);
        var cut = CutOnWheel(world, shear, Piece(world, pile, 1.25f, ColdC));

        Assert.False(cut.Done, $"{cut}");
        Assert.True(shear.IsCutting);
        Assert.NotNull(shear.ReleasePiece());
        Assert.False(shear.IsStroking);
        Assert.Empty(world.Drops);
      }
    } finally {
      IiexValues.Edit(c => c.ShearHotStrength = strength);
      Tests.Stock.Unregister(pile.Name);
    }
  }
}
