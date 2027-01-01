using System;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.Shear;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A piece at rest in the jaw and the clutch lever that starts its cut.</summary>
public partial class ShearStationTests {
  public static TheoryData<string, string, string?, string> ActsAtBoxes() {
    var rows = new TheoryData<string, string, string?, string>();
    foreach (string hand in new[] { BlockShear.Drawn, BlockShear.Mirror }) {
      // Act, then the state after it at the nest, the blades, the clutch lever and a box of no control.
      foreach (
        string[] act in new[]
        {
          new[] { "lay", "bladed rest", "bladed", "bladed turn", "bladed" },
          ["take", "bladed", "bladed rest", "bladed cut", "bladed rest"],
          ["swap", "bladed", "bladed rest", "bladed cut", "bladed rest"],
          ["wrench", "bladed", "bladed cut", "bladed cut", "bladed cut"],
          ["fit", "", "bladed", "", ""],
          ["unfit", "bladed", "", "bladed turn", "bladed"],
          [
            "unfit loaded",
            "bladed",
            "bladed rest",
            "bladed cut",
            "bladed rest",
          ],
        }
      ) {
        rows.Add(hand, act[0], BlockShear.NestControl, act[1]);
        rows.Add(hand, act[0], BlockShear.BladesControl, act[2]);
        rows.Add(hand, act[0], BlockShear.ClutchControl, act[3]);
        rows.Add(hand, act[0], null, act[4]);
      }
    }
    return rows;
  }

  private static string StateOf(BlockEntityShear shear) =>
    string.Join(
      " ",
      new[]
      {
        shear.HasBlades ? "bladed" : null,
        shear.IsResting ? "rest" : null,
        shear.IsCutting ? "cut" : null,
        shear.IsStroking && !shear.IsCutting ? "turn" : null,
      }.OfType<string>()
    );

  private static bool ClickBox(
    IWorldAccessor world,
    TestPlayer player,
    BlockShear block,
    BlockPos pos,
    string? box
  ) =>
    ((IFillerInteractionTarget)block).OnFillerInteractStart(
      world,
      player.Player,
      new BlockSelection { Position = pos, SelectionBoxId = box },
      block.NestCell(pos)
    );

  // Fails when an act answers at another box than its own, or client and server differ (mutants: the nest gives no piece
  // back; the clutch's verb out of the router; Pull skips its side check). "wrench" clicks a piece in mid-cut.
  [Theory]
  [MemberData(nameof(ActsAtBoxes))]
  public void Each_act_answers_at_its_own_box(
    string hand,
    string act,
    string? box,
    string after
  ) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      Registry(),
      hand: hand
    );
    var block = (BlockShear)world.GetBlock(pos);
    Turning(world, pos);
    if (act != "fit")
      shear.TryFitBlades(Blades(world, 1), out _);
    bool wrenched = act == "wrench";
    if (act is "take" or "swap" or "wrench" or "unfit loaded")
      Assert.True(shear.TryLay(Stock(world)).Accepted);
    if (wrenched && box != BlockShear.NestControl)
      shear.PullLever();
    TestPlayer player = world.Player();
    if (act is "lay" or "swap")
      player.Hold(Stock(world));
    if (act == "fit")
      player.Hold(Blades(world, 1));
    if (wrenched)
      player.Hold(Held(world, "game:wrench-iron"));
    player.Player.Entity.Controls.ShiftKey = act.StartsWith("unfit");
    // A cut under way is freed by the wrench at each box.
    string expected =
      wrenched && box != BlockShear.NestControl ? "bladed" : after;

    string before = StateOf(shear);
    world.ClientApi.World.BlockAccessor.Returns(world.Accessor);
    bool client = ClickBox(world.ClientApi.World, player, block, pos, box);
    Assert.Equal(before, StateOf(shear));
    bool server = ClickBox(world.World, player, block, pos, box);

    Assert.Equal(expected, StateOf(shear));
    Assert.Equal(client, server);
    if (expected != before) {
      Assert.True(server);
      Assert.True(ControlPress.Holds(player.Player, pos));
    }
    if (before.EndsWith("rest") && expected == "bladed")
      Assert.True(Has(player, StockCode));
    Assert.Empty(world.Drops);
  }

  // Fails when a piece laid is cut before the lever is pulled, a pull makes more than one cut, or the lever stays in
  // (mutants: TryLay throws the clutch in; LeverPose always 0).
  [Theory]
  [InlineData(BlockShear.Drawn)]
  [InlineData(BlockShear.Mirror)]
  public void One_pull_makes_one_cut(string hand) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      Registry(),
      hand: hand
    );
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    shear.TryLay(Stock(world));
    Advance(shear, 120f);
    Assert.True(shear.IsResting);
    Assert.Equal(0f, shear.LeverPose);
    Assert.Equal(0f, shear.LoadTorque(1f));

    Assert.Equal(ShearVerdict.Ok, shear.PullLever());
    Assert.Equal(1f, shear.LeverPose);
    RollWhile(shear, () => shear.IsStroking, 0.25f);

    Assert.Equal(0f, shear.LeverPose);
    Assert.Equal(2, Dropped(world, ProductCode));
    shear.TryLay(Stock(world));
    Advance(shear, 120f);
    Assert.True(shear.IsResting);
  }

  // Fails when a pull with no blades, on a standing shaft or in mid-stroke says nothing or changes the stroke (mutants:
  // PullLever asks no blades; Pull silent on a standing shaft; PullLever catches a new tooth while stroking).
  [Theory]
  [InlineData("bare", BlockShear.NoBladesError)]
  [InlineData("standing", BlockShear.ShaftStandsError)]
  [InlineData("stroking", null)]
  [InlineData("turning", null)]
  public void A_pull_that_cuts_nothing_says_why(string state, string? error) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    var block = (BlockShear)world.GetBlock(pos);
    if (state != "bare")
      shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    if (state == "standing") {
      Stopped(world, pos);
      shear.TryLay(Stock(world));
    }
    if (state == "stroking") {
      shear.TryCrop(Stock(world));
      IntoCut(shear, 1f);
    }
    float left = shear.Remaining;
    TestPlayer player = world.Player();

    ClickBox(world.World, player, block, pos, BlockShear.ClutchControl);

    Assert.Equal(error == null ? [] : [error], Told(player));
    Assert.Equal(state != "bare", shear.IsStroking);
    if (state == "stroking")
      Assert.Equal(left, shear.Remaining);
    if (state != "standing")
      return;
    Advance(shear, 30f);
    Assert.True(shear.IsCutting);
    Turning(world, pos);
    RollWhile(shear, () => shear.IsStroking, 0.25f);
    Assert.Equal(2, Dropped(world, ProductCode));
  }

  // Fails when a pull with nothing in the jaw drops, loads or hangs, also with the run turned about while the clutch
  // waits for its tooth (mutant: StrokeLeft catches a new tooth only with a piece).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_pull_on_an_empty_jaw_makes_one_empty_turn(bool turnedAbout) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos, angle: 0.5d);

    Assert.Equal(ShearVerdict.Ok, shear.PullLever());
    Assert.True(shear.Remaining > BlockEntityShear.StrokeAngleRad);
    Assert.Equal(0f, shear.LoadTorque(1f));
    Assert.Equal("", string.Concat(Info(shear).Split('\n').Skip(1)));
    if (turnedAbout) {
      Roll(shear, 0.25f);
      Turning(world, pos, speed: -1f, angle: AngleAt(world, pos));
    }
    Roll(shear, 0.25f);
    Roll(shear, 0.25f);
    Assert.True(shear.Remaining > BlockEntityShear.StrokeAngleRad - 1f);
    Stopped(world, pos);
    Assert.Contains("iiex:shear-lever-waits", Info(shear));
    Turning(world, pos, angle: AngleAt(world, pos));
    RollWhile(shear, () => shear.IsStroking, 0.25f);

    Assert.Empty(world.Drops);
  }

  // Fails when a piece at rest is lost, cut or left without its lines over a save (mutant: FromTreeAttributes throws
  // the clutch in for a piece with no tooth).
  [Fact]
  public void A_resting_piece_comes_back_at_rest() {
    JobRegistry jobs = Registry();
    (TestWorld world, BlockEntityShear before, BlockPos pos) = At("rest", jobs);
    var tree = new TreeAttribute();
    before.ToTreeAttributes(tree);

    BlockEntityShear shear = Load(world, pos, jobs, tree, angle: 41.3d);
    Advance(shear, 60f);

    Assert.True(shear.IsResting);
    Assert.Equal(StockCode, shear.HeldPiece!.Collectible.Code.ToString());
    Assert.Contains("iiex:shear-piece-rests", Info(shear));
    Assert.Contains("iiex:shear-piece-heat", Info(shear));
    Assert.Empty(world.Drops);
    shear.PullLever();
    RollWhile(shear, () => shear.IsStroking, 0.25f);
    Assert.Equal(2, Dropped(world, ProductCode));
  }

  // Fails when the lever sounds wrong, twice, elsewhere or unmoved (mutants: the open for both; no SoundLever in
  // CompleteStroke or in ReleasePiece; ReleasePiece sounds a resting piece; the sound at the principal).
  [Theory]
  [InlineData(BlockShear.Drawn, -1, false)]
  [InlineData(BlockShear.Mirror, 1, false)]
  [InlineData(BlockShear.Drawn, -1, true)]
  public void The_lever_opens_in_and_closes_back_once_each(
    string hand,
    int x,
    bool freed
  ) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      Registry(),
      hand: hand,
      facing: "n"
    );
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    string[] Doors() =>
      [
        .. world
          .World.ReceivedCalls()
          .Where(c => c.GetMethodInfo().Name == "PlaySoundAt")
          .Select(c => string.Join(",", c.GetArguments()))
          .Where(c => c.Contains("cokeoven") || c.Contains("latch")),
      ];
    string at = $"{pos.X + x + 0.5},{pos.Y + 1.5},{pos.Z + 0.5}";
    shear.TryLay(Stock(world));
    shear.ReleasePiece();
    Assert.Empty(Doors());
    shear.TryLay(Stock(world));

    TestPlayer player = world.Player();
    var block = (BlockShear)world.GetBlock(pos);
    ClickBox(world.World, player, block, pos, BlockShear.ClutchControl);
    ClickBox(world.World, player, block, pos, BlockShear.ClutchControl);
    string pull = Assert.Single(Doors());
    Assert.StartsWith($"game:sounds/block/cokeovendoor-open,{at}", pull);

    if (freed)
      shear.ReleasePiece();
    else
      RollWhile(shear, () => shear.IsStroking, 0.25f);

    Assert.Equal(2, Doors().Length);
    Assert.StartsWith($"game:sounds/block/cokeovendoor-close,{at}", Doors()[1]);
  }

  // Fails when a hot piece keeps its heat at rest: its cut costs the cold factor once it has cooled (mutant: PullLever
  // does not read the piece's heat).
  [Fact]
  public void A_piece_cools_while_it_rests() {
    float Energy(double hours) {
      (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
        Registry()
      );
      shear.TryFitBlades(Blades(world, 1), out _);
      Turning(world, pos);
      ItemStack piece = Stock(world);
      piece.Collectible.SetTemperature(world.World, piece, 1100f, false);
      shear.TryLay(piece);
      world.AdvanceHours(hours);
      shear.PullLever();
      return shear.CutEnergyJ;
    }

    Assert.Equal(
      Energy(0) * IiexValues.ShearColdMultiplier,
      Energy(24),
      precision: 0
    );
  }

  // Fails when a box shows another act than the one it takes now (mutants: the nest shows the lay line over a resting
  // piece; the clutch never Hidden, so the pull line stays while it is in).
  [Fact]
  public void The_help_follows_the_piece_and_the_lever() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    BlockPos nest = ((BlockShear)world.GetBlock(pos)).NestCell(pos);
    string[] At(string box) => HelpAt(world, pos, nest, box: box);
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);

    Assert.Equal(["iiex:shear-help-crop"], At("nest"));
    Assert.Equal(["iiex:shear-help-pull"], At("clutch"));
    shear.TryLay(Stock(world));
    Assert.Equal(["iiex:shear-help-takepiece"], At("nest"));
    Assert.Equal(["iiex:shear-help-pull"], At("clutch"));
    shear.PullLever();
    Assert.Empty(At("clutch"));
    shear.ReleasePiece();
    Assert.Equal(["iiex:shear-help-pull"], At("clutch"));
    shear.PullLever();
    Assert.Empty(At("clutch"));
    RollWhile(shear, () => shear.IsStroking, 0.25f);
    Assert.Equal(["iiex:shear-help-pull"], At("clutch"));
  }
}
