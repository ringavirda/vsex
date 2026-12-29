using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The wide set's top roller: the two gap cells screw it, the draw follows it, the feed rolls to it.</summary>
public class RollingMillGapTests {
  internal static (
    TestWorld World,
    BlockEntityRollingMill Mill,
    BlockRollingMill Block,
    BlockPos Pos
  ) Mill() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));

    var block = TestBlocks.Configure(
      new BlockRollingMill(),
      "iiex:forming-rollingmill-n",
      1,
      ("type", "rollingmill"),
      ("orientation", "n")
    );
    block.Attributes = new JsonObject(
      new JObject {
        ["controls"] = DefinitionLayouts.Resolved(
          BlockRollingMill.Definitions("iiex").Single()
        )["attributes"]!["controls"],
      }
    );
    block.SetNetworkTypeForTest("rollingmill");
    block.ApplyOrientationForTest("we");

    var pos = new BlockPos(0, 0, 0);
    var mill = new BlockEntityRollingMill();
    world.Place(pos, block, mill);
    world.Attach(mill);
    world.AddNode(pos, "mpshaft");
    ReflectionHelpers.SetProperty(mill, "NetworkSystem", world.Networks);
    return (world, mill, block, pos);
  }

  // The shipped definition's own spec for the type, as the game reads it.
  internal static ItemStack RollSet(TestWorld world, string type) {
    ShippedRollSets.RegisterAll(world);
    return new ItemStack(ShippedRollSets.Register(world, type));
  }

  private static ItemStack HotBar(TestWorld world) {
    var stack = new ItemStack(world.RegisterItem("iiex:stock-bloom"));
    WorkPiece.Fresh(Stock.Bloom).ToStack(stack);
    stack.Collectible.SetTemperature(world.World, stack, 1100f);
    return stack;
  }

  private static BlockPos Cell(BlockPos pos, int dx, int dy, int dz) =>
    ExOrientation.GlobalPos(pos, dx, dy, dz, 0);

  internal static bool Click(
    BlockRollingMill block,
    TestWorld world,
    TestPlayer player,
    BlockPos pos,
    BlockPos cell,
    string? box,
    bool sneak = false
  ) {
    player.Sneaking = sneak;
    return ((IFillerInteractionTarget)block).OnFillerInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = pos, SelectionBoxId = box },
      cell
    );
  }

  // The deck box that feeds, which the drive's direction picks.
  internal static string FeedBox(BlockEntityRollingMill mill) =>
    mill.FeedSide == "north"
      ? BlockRollingMill.DeckNorthControl
      : BlockRollingMill.DeckSouthControl;

  // The deck box that refuses stock.
  private static string OutputBox(BlockEntityRollingMill mill) =>
    mill.FeedSide == "north"
      ? BlockRollingMill.DeckSouthControl
      : BlockRollingMill.DeckNorthControl;

  // The cell, in the stand's authored frame, of the first box row holding `id` that passes `where`.
  private static (int X, int Y, int Z) CellOf(
    string id,
    System.Func<(int X, int Y, int Z), bool>? where = null
  ) =>
    ((JArray)Resolved()["attributes"]!["fillerOffsets"]!)
      .Cast<JObject>()
      .Where(r =>
        ((JArray?)r["controls"] ?? []).Any(b => (string?)b["id"] == id)
        && (where?.Invoke(((int)r["x"]!, (int)r["y"]!, (int)r["z"]!)) ?? true)
      )
      .Select(r => ((int)r["x"]!, (int)r["y"]!, (int)r["z"]!))
      .First();

  private static JObject Resolved() =>
    DefinitionLayouts.Resolved(BlockRollingMill.Definitions("iiex").Single());

  private static BlockPos Cell(BlockPos pos, (int X, int Y, int Z) at) =>
    Cell(pos, at.X, at.Y, at.Z);

  #region Help, refusals and the stall clear

  private static string[] HelpAt(
    TestWorld world,
    BlockRollingMill block,
    BlockPos pos,
    string box
  ) =>
    [
      .. block
        .GetFillerInteractionHelp(
          world.World,
          new BlockSelection { Position = pos, SelectionBoxId = box },
          null!,
          pos
        )
        .Select(l => l.ActionLangCode),
    ];

  // Fails when the rolls lose the fit line, or a box other than the rolls or the feeding deck shows it or the feed line.
  [Fact]
  public void The_fit_line_shows_on_the_rolls_and_the_far_deck_shows_no_feed() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flat"), out _);

    Assert.Equal(
      [
        "iiex:rollingmill-help-fit-rollset",
        "iiex:rollingmill-help-takeoff-rollset",
      ],
      HelpAt(world, block, pos, BlockRollingMill.RollsControl)
    );
    Assert.Empty(HelpAt(world, block, pos, OutputBox(mill)));
    Assert.Equal(
      ["iiex:rollingmill-help-feed"],
      HelpAt(world, block, pos, FeedBox(mill))
    );
  }

  // Fails when the rolls of a mill with a set fitted show no wrench take-off line, or an empty mill's show one (mutants:
  // the take-off line dropped; the line shown without a fitted set).
  [Fact]
  public void The_rolls_offer_the_wrench_take_off_only_with_a_set_fitted() {
    var (world, mill, block, pos) = Mill();

    Assert.Equal(
      ["iiex:rollingmill-help-fit-rollset"],
      HelpAt(world, block, pos, BlockRollingMill.RollsControl)
    );

    mill.TryFitRollSet(RollSet(world, "flat"), out _);

    Assert.Equal(
      [
        "iiex:rollingmill-help-fit-rollset",
        "iiex:rollingmill-help-takeoff-rollset",
      ],
      HelpAt(world, block, pos, BlockRollingMill.RollsControl)
    );
  }

  // Fails when a fitted screw shows the fit line, which the click answers only on the rolls.
  [Fact]
  public void A_fitted_screw_shows_the_gap_lines_only() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flatwide"), out _);

    string[] lines = HelpAt(
      world,
      block,
      pos,
      BlockRollingMill.ScrewWestControl
    );

    Assert.DoesNotContain("iiex:rollingmill-help-fit-rollset", lines);
    Assert.Contains("iiex:rollingmill-help-gap-lower", lines);
  }

  // Fails when a refused piece is reported without its own name or without what the rolls take.
  [Fact]
  public void A_refused_piece_is_named_with_what_the_rolls_take() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flat"), out _);
    var player = TestPlayer.Create(world);
    var held = new ItemStack(world.RegisterItem("game:stick"));
    player.Hold(held);

    Click(block, world, player, pos, mill.InputDeck, FeedBox(mill));

    object?[] args =
    [
      .. player
        .ServerPlayer!.ReceivedCalls()
        .Single(c => c.GetMethodInfo().Name == "SendIngameError")
        .GetArguments(),
    ];
    Assert.Equal("iiex-rollingmill-wrongform", args[0]);
    var named = Assert.IsType<object[]>(args[2]);
    Assert.Equal(held.GetName(), named[0]);
    Assert.Equal(mill.TakenNames(), named[1]);
    Assert.NotEmpty((string)named[1]);
  }

  // Fails when the takes list ignores the fitted set, or lists forms with no set.
  [Fact]
  public void The_mill_names_the_forms_its_fitted_set_takes() {
    var (world, mill, _, _) = Mill();
    Assert.Equal("", mill.TakenNames());

    mill.TryFitRollSet(RollSet(world, "flat"), out _);

    Assert.Contains(Lang.Get("iiex:rollingmill-form-bloom"), mill.TakenNames());
  }

  // Fails when a form the set accepts but no route is loaded for (the cast billet) is listed by its lang key.
  [Fact]
  public void The_takes_list_names_only_forms_with_a_route() {
    var (world, mill, _, _) = Mill();
    mill.TryFitRollSet(RollSet(world, "flat"), out _);

    Assert.Equal(Lang.Get("iiex:rollingmill-form-bloom"), mill.TakenNames());
  }

  // Fails when the info block names no set with none fitted, or leaves the fitted set's line out.
  [Fact]
  public void The_info_block_names_the_fitted_set_or_asks_for_one() {
    var (world, mill, _, _) = Mill();
    var bare = new System.Text.StringBuilder();
    mill.GetBlockInfo(TestPlayer.Create(world).Player, bare);
    Assert.Contains(Lang.Get("iiex:rollingmill-info-noset"), bare.ToString());

    mill.TryFitRollSet(RollSet(world, "flat"), out _);
    var fitted = new System.Text.StringBuilder();
    mill.GetBlockInfo(TestPlayer.Create(world).Player, fitted);
    Assert.Contains(Lang.Get("iiex:rollingmill-info-set"), fitted.ToString());
    Assert.DoesNotContain(
      Lang.Get("iiex:rollingmill-info-noset"),
      fitted.ToString()
    );
  }

  // Fails when the stall clears without marking the block dirty: the client keeps showing the jam.
  [Fact]
  public void A_run_that_turns_again_marks_the_cleared_stall_dirty() {
    var (world, mill, _, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flat"), out _);
    Assert.True(mill.TryFeed(HotBar(world), 0).Accepted);
    mill.AdvancePass(1f, speed: 0f);
    Assert.True(mill.IsStalled);
    world.Accessor.ClearReceivedCalls();

    mill.AdvancePass(0.25f, speed: 2f);

    Assert.False(mill.IsStalled);
    world.Accessor.Received(1).MarkBlockDirty(pos);
  }

  #endregion

  #region The deck feeds the next rung

  // A bloom route walking 1.5, 1.0, 0.5 on the roller families named.
  private static ProcessRouteRegistry BloomRoute(string family) {
    var registry = new ProcessRouteRegistry();
    Assert.True(
      ProcessRoute.TryParse(
        new JsonObject(
          JToken.Parse(
            $$"""
            { "family": "bloom",
              "stages": [
                { "thickness": 1.5, "acceptedBy": [ "{{family}}" ] },
                { "thickness": 1.0, "acceptedBy": [ "{{family}}" ] },
                { "thickness": 0.5, "acceptedBy": [ "{{family}}" ], "code": "iiex:rolledplate-iron" }
              ] }
            """
          )
        ),
        out ProcessRoute? route,
        out string? error
      ),
      error
    );
    registry.Contribute(route!);
    return registry;
  }

  internal static (
    TestWorld World,
    BlockEntityRollingMill Mill,
    BlockRollingMill Block,
    BlockPos Pos
  ) FittedMill(string set, string routeFamily) {
    var (world, mill, block, pos) = Mill();
    ReflectionHelpers.SetProperty(mill, "Routes", BloomRoute(routeFamily));
    Assert.True(mill.TryFitRollSet(RollSet(world, set), out _));
    return (world, mill, block, pos);
  }

  internal static object?[] LastError(TestPlayer player) =>
    [
      .. player
        .ServerPlayer!.ReceivedCalls()
        .Last(c => c.GetMethodInfo().Name == "SendIngameError")
        .GetArguments(),
    ];

  // Fails when the groove or rung follows the clicked cell instead of the piece's route: the clicks run over the
  // three deck cells, and the grooves must still walk 1.5 then 1.0.
  [Fact]
  public void A_click_anywhere_on_the_input_deck_feeds_the_next_rung_down() {
    var (world, mill, block, pos) = FittedMill("flat", "flat");
    var player = TestPlayer.Create(world);
    // A hot hand would drop its stack when the slot is marked dirty.
    player.GameMode = EnumGameMode.Creative;
    int angle = block.StructureAngle;
    int inZ = mill.InputDeck.Equals(
      ExOrientation.GlobalPos(pos, 0, 0, 1, angle)
    )
      ? 1
      : -1;
    ItemStack piece = HotPiece(world, Stock.Bloom, 2.0f);

    var centres = new List<float>();
    int feeds = 2 * WorkPiece.FeedsPerGap;
    for (int feed = 0; feed < feeds; feed++) {
      int localX = MillFeed.DeckOriginOffset - feed % MillFeed.DeckCells;
      player.Hold(piece);
      Click(
        block,
        world,
        player,
        pos,
        ExOrientation.GlobalPos(pos, localX, 0, inZ, angle),
        FeedBox(mill)
      );
      Assert.True(mill.IsRolling, $"feed {feed} was refused");
      centres.Add(mill.GrooveX);
      Assert.True(mill.AdvancePass(1f, speed: 100f));
      piece = world.Drops[^1];
    }

    RollPass[] flat = RollingMillLayout.FlatPasses;
    float first = (flat[0].X0 + flat[0].X1) / 2f;
    float second = (flat[1].X0 + flat[1].X1) / 2f;
    Assert.Equal(
      Enumerable
        .Repeat(first, WorkPiece.FeedsPerGap)
        .Concat(Enumerable.Repeat(second, WorkPiece.FeedsPerGap)),
      centres
    );
  }

  // Fails when a piece past the last rung of the fitted set rolls again or is refused as a skid.
  [Fact]
  public void A_piece_past_the_last_rung_is_refused_as_finished_with_its_gauge() {
    var (world, mill, block, pos) = FittedMill("flat", "flat");
    var player = TestPlayer.Create(world);
    player.Hold(HotPiece(world, Stock.Bloom, 0.5f));

    Click(block, world, player, pos, mill.InputDeck, FeedBox(mill));

    Assert.False(mill.IsRolling);
    object?[] args = LastError(player);
    Assert.Equal("iiex-rollingmill-finished", args[0]);
    var named = Assert.IsType<object[]>(args[2]);
    Assert.Equal(BlockEntityRollingMill.Gauge(0.5f), named[0]);
  }

  // Fails when stock held on the output deck, the rolls or the roll cells is answered with nothing, or the
  // refusal names a fixed side instead of the side the drive makes the feed.
  [Theory]
  [InlineData(1f, "north")]
  [InlineData(-1f, "south")]
  public void Stock_held_off_the_input_deck_is_refused_naming_the_feed_side(
    float run,
    string side
  ) {
    var (world, mill, block, pos) = FittedMill("flat", "flat");
    MpRunSeed.Turn(world, pos, run);
    var player = TestPlayer.Create(world);
    player.Hold(HotPiece(world, Stock.Bloom, 2.0f));

    foreach (BlockPos cell in new[] { mill.OutputDeck, pos })
      Assert.True(Click(block, world, player, pos, cell, OutputBox(mill)));

    Assert.False(mill.IsRolling);
    Assert.Equal(side, mill.FeedSide);
    object?[] args = LastError(player);
    Assert.Equal("iiex-rollingmill-offdeck", args[0]);
    var named = Assert.IsType<object[]>(args[2]);
    Assert.Equal(Lang.Get($"iiex:rollingmill-side-{side}"), named[0]);
  }

  // Fails when an item that is not stock is swallowed by the off-deck refusal.
  [Fact]
  public void A_held_tool_on_the_output_deck_is_not_consumed() {
    var (world, mill, block, pos) = FittedMill("flat", "flat");
    var player = TestPlayer.Create(world);
    player.Hold(new ItemStack(world.RegisterItem("game:stick")));

    Assert.False(
      Click(block, world, player, pos, mill.OutputDeck, OutputBox(mill))
    );
  }

  private static string Info(BlockEntityRollingMill mill, TestPlayer player) {
    var text = new System.Text.StringBuilder();
    mill.GetBlockInfo(player.Player, text);
    return text.ToString();
  }

  private static string[] Lines(string info) =>
    info.Split('\n', StringSplitOptions.RemoveEmptyEntries);

  // Fails when the next-pass or feed-side line is missing with stock in hand, or the next-pass line prints with an
  // empty hand. The test world resolves lang keys to themselves, so the gauges are pinned by MillFeedTests' plan.
  [Fact]
  public void The_info_block_gives_the_next_pass_for_the_held_piece() {
    var (world, mill, _, _) = FittedMill("flat", "flat");
    var player = TestPlayer.Create(world);

    string empty = Info(mill, player);
    player.Hold(HotPiece(world, Stock.Bloom, 1.5f));
    string held = Info(mill, player);

    Assert.DoesNotContain(
      Lang.Get("iiex:rollingmill-info-next", "", ""),
      empty
    );
    Assert.Contains(
      Lang.Get(
        "iiex:rollingmill-info-next",
        BlockEntityRollingMill.Gauge(1.5f),
        BlockEntityRollingMill.Gauge(1.25f),
        BlockEntityRollingMill.Gauge(1.0f)
      ),
      held
    );
    Assert.Contains(
      Lang.Get(
        "iiex:rollingmill-info-side",
        Lang.Get($"iiex:rollingmill-side-{mill.FeedSide}")
      ),
      held
    );
  }

  // Fails when a held piece the set refuses prints a next pass instead of the one reason line after the side line.
  [Fact]
  public void The_info_block_gives_one_reason_line_for_a_refused_piece() {
    var (world, mill, _, _) = FittedMill("grooved", "flat");
    var player = TestPlayer.Create(world);
    string before = Info(mill, player);

    player.Hold(HotPiece(world, Stock.Bloom, 2.0f));
    string[] added = [.. Lines(Info(mill, player)).Except(Lines(before))];

    Assert.Equal(
      [
        Lang.Get(
          "iiex:rollingmill-info-side",
          Lang.Get($"iiex:rollingmill-side-{mill.FeedSide}")
        ),
        Lang.Get(
          "iiex:rollingmill-info-needs",
          BlockEntityRollingMill.SetFullName("flat")
        ),
      ],
      added
    );
  }

  // Fails when the lines of a rolling, jammed or idle built mill with a piece in hand pass 6, or a line is
  // printed twice.
  [Fact]
  public void The_info_block_stays_within_six_lines_in_every_state() {
    var (world, mill, _, _) = FittedMill("flat", "flat");
    var player = TestPlayer.Create(world);
    player.Hold(HotPiece(world, Stock.Bloom, 2.0f));
    var counts = new List<int> { Lines(Info(mill, player)).Length };

    Assert.True(mill.TryFeed(HotPiece(world, Stock.Bloom, 2.0f), 0).Accepted);
    counts.Add(Lines(Info(mill, player)).Length);
    mill.AdvancePass(1f, speed: 0f);
    Assert.True(mill.IsStalled);
    counts.Add(Lines(Info(mill, player)).Length);

    Assert.All(counts, n => Assert.InRange(n, 1, 6));
  }

  #endregion

  #region The cells move the roller

  // Fails when the gap cell does nothing to the gap.
  [Fact]
  public void A_click_on_a_gap_cell_screws_the_top_roller_down_a_step() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flatwide"), out _);
    var player = TestPlayer.Create(world);

    Click(block, world, player, pos, Cell(pos, -1, 1, 0), "screwwest");

    Assert.Equal(RollingMillLayout.Rungs[1], mill.RollGap);
  }

  // Fails when a sneaking click lowers as well, or the raise leaves the gap as it was.
  [Fact]
  public void A_sneaking_click_on_the_other_gap_cell_raises_it_again() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flatwide"), out _);
    var player = TestPlayer.Create(world);
    Click(block, world, player, pos, Cell(pos, -1, 1, 0), "screwwest");
    Click(block, world, player, pos, Cell(pos, -1, 1, 0), "screwwest");

    Click(
      block,
      world,
      player,
      pos,
      Cell(pos, 1, 1, 0),
      "screweast",
      sneak: true
    );

    Assert.Equal(RollingMillLayout.Rungs[1], mill.RollGap);
  }

  // Fails when a held step moves by a fixed amount instead of one drawn rung.
  [Fact]
  public void The_roller_walks_the_drawn_rungs() {
    var (world, mill, _, _) = Mill();
    mill.TryFitRollSet(RollSet(world, "flatwide"), out _);
    var seen = new List<float> { mill.RollGap };

    while (mill.TryMoveRollGap(-1))
      seen.Add(mill.RollGap);

    Assert.Equal(new[] { 2.0f, 1.5f, 1.0f, 0.75f, 0.5f, 0.25f, 0.16f }, seen);
  }

  // Fails when the stops are not enforced: the roller is lowered past the thinnest rung.
  [Fact]
  public void The_roller_stops_at_both_ends_of_its_travel() {
    var (world, mill, _, _) = Mill();
    mill.TryFitRollSet(RollSet(world, "flatwide"), out _);

    for (int i = 0; i < 20; i++)
      mill.TryMoveRollGap(-1);
    Assert.Equal(RollingMillLayout.MinGap, mill.RollGap);
    Assert.False(mill.TryMoveRollGap(-1));

    for (int i = 0; i < 20; i++)
      mill.TryMoveRollGap(1);
    Assert.Equal(RollingMillLayout.MaxGap, mill.RollGap);
    Assert.False(mill.TryMoveRollGap(1));
  }

  // Fails when a held click does not repeat: three steps in 0.8 s.
  [Fact]
  public void Holding_a_gap_cell_keeps_screwing() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flatwide"), out _);
    var player = TestPlayer.Create(world);
    BlockPos cell = Cell(pos, 1, 1, 0);
    Click(block, world, player, pos, cell, "screweast");

    bool held = ((IFillerInteractionTarget)block).OnFillerInteractStep(
      0.8f,
      world.World,
      player.Player,
      new BlockSelection { Position = pos, SelectionBoxId = "screweast" },
      cell
    );

    Assert.True(held);
    Assert.Equal(RollingMillLayout.Rungs[3], mill.RollGap);
  }

  // Fails when a fixed set's roller moves, or the player is not told why.
  [Fact]
  public void A_fixed_set_refuses_the_cells_and_says_so() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "grooved"), out _);
    var player = TestPlayer.Create(world);

    Click(block, world, player, pos, Cell(pos, -1, 1, 0), "screwwest");

    Assert.Equal(RollingMillLayout.MaxGap, mill.RollGap);
    player
      .ServerPlayer!.Received()
      .SendIngameError(
        "iiex-rollingmill-locked",
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
  }

  // Fails when the roller can be screwed while stock is under it.
  [Fact]
  public void The_roller_cannot_move_with_stock_under_the_rolls() {
    var (world, mill, _, _) = Mill();
    mill.TryFitRollSet(RollSet(world, "flatwide"), out _);
    Assert.True(mill.BeginPass(0.25f, 3f, 40f, 1100f, 3.0f));

    Assert.False(mill.TryMoveRollGap(-1));
    Assert.Equal(RollingMillLayout.MaxGap, mill.RollGap);
  }

  #endregion

  #region The feed rolls to the set gap

  internal static ItemStack HotPiece(
    TestWorld world,
    StockForm form,
    float thickness
  ) {
    var stack = new ItemStack(world.RegisterItem($"iiex:stock-{form.Name}"));
    new WorkPiece(form, thickness, 0f).ToStack(stack);
    stack.Collectible.SetTemperature(world.World, stack, 1100f);
    return stack;
  }

  // Feeds `piece` to a wide-set mill whose roller was moved `steps` (negative lowers); the refusal sent, if any.
  private static (bool Rolling, int Left, string? Refusal) FeedAt(
    StockForm form,
    float thickness,
    int steps
  ) {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flatwide"), out _);
    var player = TestPlayer.Create(world);
    for (int i = 0; i < Math.Abs(steps); i++)
      mill.TryMoveRollGap(Math.Sign(steps));
    player.Hold(HotPiece(world, form, thickness));

    Click(block, world, player, pos, mill.InputDeck, FeedBox(mill));

    string? refusal = player
      .ServerPlayer!.ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == "SendIngameError")
      .Select(c => (string)c.GetArguments()[0]!)
      .SingleOrDefault();
    return (mill.IsRolling, player.ActiveSlot.StackSize, refusal);
  }

  // Fails when the feed ignores the set gap: at the first route rung a fresh bloom takes its first bite,
  // lowered to the 0.75 rung the same bloom skids.
  [Fact]
  public void A_bar_is_rolled_at_the_set_gap_and_a_skipped_gap_skids() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flatwide"), out _);
    var player = TestPlayer.Create(world);
    BlockPos deck = mill.InputDeck;

    mill.TryMoveRollGap(-1);
    player.Hold(HotPiece(world, Stock.Bloom, 2.0f));
    Click(block, world, player, pos, deck, FeedBox(mill));
    Assert.True(mill.IsRolling);

    var (world2, mill2, block2, pos2) = Mill();
    mill2.TryFitRollSet(RollSet(world2, "flatwide"), out _);
    var player2 = TestPlayer.Create(world2);
    for (int i = 0; i < 3; i++)
      mill2.TryMoveRollGap(-1);
    player2.Hold(HotPiece(world2, Stock.Bloom, 2.0f));
    Click(block2, world2, player2, pos2, mill2.InputDeck, FeedBox(mill2));

    Assert.False(mill2.IsRolling);
    Assert.Equal(1, player2.ActiveSlot.StackSize);
  }

  // Fails when the feed rolls at the rung nearest the set gap: a bloom at 1.5 with the roller at 0.25 would be
  // bitten down to 1.0 instead of skidding.
  [Fact]
  public void A_part_rolled_bloom_under_a_screwed_down_roller_skids() {
    var (rolling, left, refusal) = FeedAt(Stock.Bloom, 1.5f, -5);

    Assert.False(rolling);
    Assert.Equal(1, left);
    Assert.Equal("iiex-rollingmill-wontbite", refusal);
  }

  // Fails when a gap at or above the piece's thickness is bitten at the rung below it: a bloom at 2.0 under
  // the 2.0 gap would be squeezed to 1.5.
  [Fact]
  public void A_bloom_clear_of_the_roller_refuses_as_no_reduction() {
    var (rolling, left, refusal) = FeedAt(Stock.Bloom, 2.0f, 0);

    Assert.False(rolling);
    Assert.Equal(1, left);
    Assert.Equal("iiex-rollingmill-noreduction", refusal);
  }

  // Fails when the feed does not take the rung equal to the set gap, or refuses a gap that is a rung.
  [Fact]
  public void A_bloom_bites_at_a_gap_that_is_one_of_its_rungs() {
    var (rolling, left, refusal) = FeedAt(Stock.Bloom, 2.0f, -1);

    Assert.True(rolling);
    Assert.Equal(0, left);
    Assert.Null(refusal);
  }

  // Fails when a hold counter shared by two players lets the first one's next step apply the steps the
  // second one's click already reset.
  [Fact]
  public void Two_players_holding_the_gap_cells_keep_their_own_counts() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flatwide"), out _);
    var first = TestPlayer.Create(world, "first");
    var second = TestPlayer.Create(world, "second");
    BlockPos cell = Cell(pos, 1, 1, 0);
    var target = (IFillerInteractionTarget)block;
    var sel = new BlockSelection {
      Position = pos,
      SelectionBoxId = "screweast",
    };

    Click(block, world, first, pos, cell, "screweast");
    target.OnFillerInteractStep(0.4f, world.World, first.Player, sel, cell);
    Click(block, world, second, pos, cell, "screweast", sneak: true);
    float before = mill.RollGap;
    target.OnFillerInteractStep(0.4f, world.World, first.Player, sel, cell);

    Assert.Equal(before, mill.RollGap);
  }

  // Fails when the stop leaves the player's count behind.
  [Fact]
  public void A_released_hold_forgets_its_count() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flatwide"), out _);
    var player = TestPlayer.Create(world);
    BlockPos cell = Cell(pos, 1, 1, 0);
    Click(block, world, player, pos, cell, "screweast");
    Assert.Single(mill.GapHoldApplied);

    ((IFillerInteractionTarget)block).OnFillerInteractStop(
      0.1f,
      world.World,
      player.Player,
      new BlockSelection { Position = pos },
      cell
    );

    Assert.Empty(mill.GapHoldApplied);
  }

  // Fails when a bare stand answers the gap cell as a fixed set.
  [Fact]
  public void A_bare_stand_answers_the_gap_cell_with_no_roll_set() {
    var (world, _, block, pos) = Mill();
    var player = TestPlayer.Create(world);

    Click(block, world, player, pos, Cell(pos, -1, 1, 0), "screwwest");

    player
      .ServerPlayer!.Received()
      .SendIngameError(
        "iiex-rollingmill-norollset",
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
  }

  #endregion

  #region The raise to the top

  private static bool CtrlClick(
    BlockRollingMill block,
    TestWorld world,
    TestPlayer player,
    BlockPos pos,
    BlockPos cell,
    string box
  ) {
    player.CtrlHeld = true;
    return Click(block, world, player, pos, cell, box);
  }

  private static bool HoldStep(
    BlockRollingMill block,
    TestWorld world,
    TestPlayer player,
    BlockPos pos,
    BlockPos cell,
    string box,
    float seconds
  ) =>
    ((IFillerInteractionTarget)block).OnFillerInteractStep(
      seconds,
      world.World,
      player.Player,
      new BlockSelection { Position = pos, SelectionBoxId = box },
      cell
    );

  private static string[] Errors(TestPlayer player) =>
    player
      .ServerPlayer!.ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == "SendIngameError")
      .Select(c => (string)c.GetArguments()[0]!)
      .ToArray();

  // Fails when the raise is one rung only: from the 0.5 rung it would read 0.75.
  [Fact]
  public void Raise_to_the_top_lifts_the_wide_roller_to_the_top_rung() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flatwide"), out _);
    for (int i = 0; i < 4; i++)
      mill.TryMoveRollGap(-1);
    Assert.Equal(0.5f, mill.RollGap);
    var player = TestPlayer.Create(world);

    CtrlClick(block, world, player, pos, Cell(pos, 1, 1, 0), "screweast");

    Assert.Equal(RollingMillLayout.MaxGap, mill.RollGap);
  }

  // Fails when the lowering step stays refused (the roll stays raised), or the raising step is let through.
  [Fact]
  public void Raise_lifts_a_flat_set_clear_and_a_plain_click_lowers_it() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "grooved"), out _);
    var player = TestPlayer.Create(world);
    BlockPos cell = Cell(pos, -1, 1, 0);

    CtrlClick(block, world, player, pos, cell, "screwwest");
    Assert.True(mill.RollsRaised);

    player.CtrlHeld = false;
    Click(block, world, player, pos, cell, "screwwest", sneak: true);
    Assert.True(mill.RollsRaised);
    Assert.Equal(["iiex-rollingmill-locked"], Errors(player));

    Click(block, world, player, pos, cell, "screwwest");
    Assert.False(mill.RollsRaised);
  }

  // Fails when the raise is gated on IsRolling alone, as a gap step is: the stalled piece stays in the bite.
  [Fact]
  public void Raise_frees_a_stalled_piece_whole() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flat"), out _);
    var player = TestPlayer.Create(world);
    ItemStack stock = HotBar(world);
    Assert.True(mill.TryFeed(stock, 0).Accepted);
    mill.AdvancePass(1f, speed: 0f);
    Assert.True(mill.IsStalled);
    // A piece hot enough to burn is dropped, not pocketed.
    stock.Collectible.SetTemperature(world.World, stock, 20f);

    CtrlClick(block, world, player, pos, Cell(pos, -1, 1, 0), "screwwest");

    Assert.False(mill.IsRolling);
    Assert.True(mill.RollsRaised);
    Assert.Contains(
      Enumerable.Range(0, TestPlayer.HotbarSlots).Select(player.StackInSlot),
      s => s?.Collectible?.Code?.ToString() == "iiex:stock-bloom"
    );
  }

  // Fails when the guard against a turning pass is removed: the piece would be freed mid-turn.
  [Fact]
  public void Raise_is_refused_while_the_bite_turns() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flatwide"), out _);
    var player = TestPlayer.Create(world);
    Assert.True(mill.TryFeed(HotBar(world), 0).Accepted);
    mill.AdvancePass(0.25f, speed: 2f);
    Assert.False(mill.IsStalled);

    CtrlClick(block, world, player, pos, Cell(pos, 1, 1, 0), "screweast");

    Assert.True(mill.IsRolling);
    Assert.Equal(2.0f, mill.RollGap);
    Assert.Equal(["iiex-rollingmill-busy"], Errors(player));
  }

  // Fails when the hold's step ignores Ctrl: a hold begun plain, with Ctrl pressed after, would lower a rung.
  [Fact]
  public void A_ctrl_hold_lowers_nothing() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flatwide"), out _);
    var player = TestPlayer.Create(world);
    BlockPos cell = Cell(pos, 1, 1, 0);
    Click(block, world, player, pos, cell, "screweast");
    float before = mill.RollGap;

    player.CtrlHeld = true;
    bool held = HoldStep(block, world, player, pos, cell, "screweast", 0.8f);

    Assert.True(held);
    Assert.Equal(before, mill.RollGap);
  }

  // Fails when the raise leaves the hold's count at one: Ctrl released with the button down lowers a rung.
  [Fact]
  public void A_ctrl_click_raises_once_and_the_hold_after_it_lowers_nothing() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flatwide"), out _);
    mill.TryMoveRollGap(-1);
    var player = TestPlayer.Create(world);
    BlockPos cell = Cell(pos, 1, 1, 0);
    CtrlClick(block, world, player, pos, cell, "screweast");
    Assert.Equal(RollingMillLayout.MaxGap, mill.RollGap);

    player.CtrlHeld = false;
    HoldStep(block, world, player, pos, cell, "screweast", 0.8f);

    Assert.Equal(RollingMillLayout.MaxGap, mill.RollGap);
  }

  // Fails when the flag is not written to the tree.
  [Fact]
  public void The_raised_state_is_saved() {
    var (world, mill, _, _) = Mill();
    mill.TryFitRollSet(RollSet(world, "flat"), out _);
    mill.TryRaiseToTop(out _);
    var tree = new TreeAttribute();
    mill.ToTreeAttributes(tree);

    var (_, loaded, _, _) = Mill();
    loaded.FromTreeAttributes(tree, world.World);

    Assert.True(loaded.RollsRaised);
  }

  // Fails when `raised` is ignored: a raised set would be drawn at its working gap.
  [Theory]
  [InlineData("flat")]
  [InlineData("grooved")]
  public void A_raised_flat_set_draws_at_rest(string family) {
    Assert.Equal(
      RollingMillLayout.DrawnGap,
      RollingMillLayout.DrawGap(family, 1.5f, raised: true)
    );
    Assert.Equal(
      RollingMillLayout.WorkGap,
      RollingMillLayout.DrawGap(family, 1.5f, raised: false)
    );
  }

  // Fails when a feed click on a raised set reaches the rolls: the bloom would be taken.
  [Fact]
  public void A_feed_click_on_a_raised_mill_answers_raised_and_keeps_the_piece() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flat"), out _);
    var player = TestPlayer.Create(world);
    mill.TryRaiseToTop(out _);
    player.Hold(HotBar(world));

    Click(block, world, player, pos, mill.InputDeck, FeedBox(mill));

    Assert.Equal(["iiex-rollingmill-raised"], Errors(player));
    Assert.False(mill.IsRolling);
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when a wrench still frees the piece at the mill.
  [Fact]
  public void The_wrench_frees_nothing_at_the_mill() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flat"), out _);
    var player = TestPlayer.Create(world);
    Assert.True(mill.TryFeed(HotBar(world), 0).Accepted);
    mill.AdvancePass(1f, speed: 0f);
    player.Hold(new ItemStack(world.RegisterItem("game:wrench-iron")));

    Click(block, world, player, pos, mill.InputDeck, FeedBox(mill));

    Assert.True(mill.IsRolling);
    Assert.True(mill.IsStalled);
    Assert.False(mill.RollsRaised);
  }

  #endregion

  #region Routing by box

  private static string[] ErrorCodes(TestPlayer player) =>
    [
      .. player
        .ServerPlayer!.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "SendIngameError")
        .Select(c => (string)c.GetArguments()[0]!),
    ];

  // Fails when a deck box over the rolls' row is answered by its cell instead of its id.
  [Fact]
  public void An_input_deck_box_under_the_rolls_feeds() {
    var (world, mill, block, pos) = FittedMill("flat", "flat");
    var player = TestPlayer.Create(world);
    player.GameMode = EnumGameMode.Creative;
    player.Hold(HotPiece(world, Stock.Bloom, 2.0f));

    BlockPos cell = Cell(pos, CellOf("decknorth"));
    Click(block, world, player, pos, cell, "decknorth");

    Assert.True(mill.IsRolling);
    Assert.Null(player.ActiveSlot.Itemstack);
  }

  // Fails when a rolls box over the input row feeds, or the refusal names a fixed side.
  [Fact]
  public void Stock_on_a_rolls_box_over_the_input_row_is_refused_naming_the_feed_side() {
    var (world, mill, block, pos) = FittedMill("flatwide", "flat");
    var player = TestPlayer.Create(world);
    ItemStack piece = HotPiece(world, Stock.Bloom, 2.0f);
    player.Hold(piece);

    Assert.True(Click(block, world, player, pos, Cell(pos, 0, 0, 0), "rolls"));

    Assert.False(mill.IsRolling);
    Assert.Same(piece, player.ActiveSlot.Itemstack);
    object?[] args = LastError(player);
    Assert.Equal("iiex-rollingmill-offdeck", args[0]);
    var named = Assert.IsType<object[]>(args[2]);
    Assert.Equal(Lang.Get("iiex:rollingmill-side-north"), named[0]);
  }

  // Fails when the north deck feeds with the wide set under the reversed run, or stops feeding the wide set under
  // the forward one.
  [Theory]
  [InlineData("flatwide", 1f, true)]
  [InlineData("flatwide", -1f, false)]
  [InlineData("flat", 1f, true)]
  public void The_north_deck_feeds_the_wide_set_on_the_forward_run_only(
    string set,
    float run,
    bool feeds
  ) {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, set), out _);
    if (set == "flatwide")
      mill.TryMoveRollGap(-1);
    MpRunSeed.Turn(world, pos, run);
    var player = TestPlayer.Create(world);
    player.GameMode = EnumGameMode.Creative;
    player.Hold(HotPiece(world, Stock.Bloom, 2.0f));
    BlockPos cell = Cell(pos, CellOf("decknorth"));

    Click(block, world, player, pos, cell, "decknorth");

    Assert.Equal(feeds, mill.IsRolling);
    if (!feeds) {
      Assert.Equal("iiex-rollingmill-offdeck", LastError(player)[0]);
      Assert.NotNull(player.ActiveSlot.Itemstack);
    }
  }

  // Fails when a rolls box in a screw cell moves the gap with the cell's screw.
  [Fact]
  public void Stock_on_the_rolls_in_a_screw_cell_moves_no_gap() {
    var (world, mill, block, pos) = FittedMill("flatwide", "flat");
    var player = TestPlayer.Create(world);
    player.Hold(HotPiece(world, Stock.Bloom, 2.0f));
    BlockPos cell = Cell(pos, 1, 1, 0);
    float gap = mill.RollGap;

    Assert.True(Click(block, world, player, pos, cell, "rolls"));

    Assert.Equal("iiex-rollingmill-offdeck", LastError(player)[0]);
    Assert.Equal(gap, mill.RollGap);

    player.Hold(null);
    Click(block, world, player, pos, cell, "screweast");

    Assert.NotEqual(gap, mill.RollGap);
  }

  // Fails when the south deck feeds under the forward run, or refuses under the reversed one.
  [Theory]
  [InlineData(-1f, true)]
  [InlineData(1f, false)]
  public void The_south_deck_feeds_only_when_the_run_is_reversed(
    float run,
    bool feeds
  ) {
    var (world, mill, block, pos) = FittedMill("flat", "flat");
    MpRunSeed.Turn(world, pos, run);
    var player = TestPlayer.Create(world);
    player.GameMode = EnumGameMode.Creative;
    player.Hold(HotPiece(world, Stock.Bloom, 2.0f));

    Click(
      block,
      world,
      player,
      pos,
      Cell(pos, CellOf("decksouth")),
      "decksouth"
    );

    Assert.Equal(feeds, mill.IsRolling);
    if (!feeds)
      Assert.Equal("iiex-rollingmill-offdeck", LastError(player)[0]);
  }

  // Fails when a part box answers stock with nothing, or takes a tool the click did not use.
  [Fact]
  public void Stock_on_a_part_box_is_refused_and_a_tool_is_not_taken() {
    var (world, mill, block, pos) = FittedMill("flat", "flat");
    var player = TestPlayer.Create(world);
    BlockPos cell = Cell(pos, 1, 0, 0);
    player.Hold(HotPiece(world, Stock.Bloom, 2.0f));

    Assert.True(Click(block, world, player, pos, cell, null));

    Assert.Equal("iiex-rollingmill-offdeck", LastError(player)[0]);

    var hammer = new ItemStack(world.RegisterItem("game:hammer-iron"));
    player.Hold(hammer);

    Assert.False(Click(block, world, player, pos, cell, null));
    Assert.Same(hammer, player.ActiveSlot.Itemstack);
  }

  // Fails when a roll set held off the rolls is swapped in, ignored, or answered with another refusal.
  [Fact]
  public void A_roll_set_held_off_the_rolls_is_refused_pointing_to_the_rolls() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flat"), out _);
    ItemStack fitted = mill.Inventory[
      BlockEntityRollingMill.RollSetSlot
    ].Itemstack;
    var player = TestPlayer.Create(world);
    ItemStack grooved = RollSet(world, "grooved");
    player.Hold(grooved);

    foreach (
      (BlockPos cell, string? box) in new (BlockPos, string?)[]
      {
        (Cell(pos, CellOf("decknorth")), "decknorth"),
        (Cell(pos, 1, 0, 0), null),
        (Cell(pos, 1, 1, 0), "screweast"),
      }
    ) {
      Assert.True(Click(block, world, player, pos, cell, box), box ?? "body");
      Assert.Equal("iiex-rollingmill-fitatrolls", LastError(player)[0]);
      Assert.Same(
        fitted,
        mill.Inventory[BlockEntityRollingMill.RollSetSlot].Itemstack
      );
      Assert.Same(grooved, player.ActiveSlot.Itemstack);
    }

    Assert.True(Click(block, world, player, pos, Cell(pos, 0, 0, 0), "rolls"));
    Assert.Equal("grooved", mill.RollSet?.Family);
  }

  #endregion

  #region Rungs

  // Fails when a gap between rungs is rounded onto one, or a rung is not found by its thickness.
  [Theory]
  [InlineData(1.5f, 0)]
  [InlineData(1.0f, 1)]
  [InlineData(1.25f, -1)]
  [InlineData(2.0f, -1)]
  public void The_rung_is_the_one_equal_to_the_set_gap(float gap, int expected) {
    var (world, mill, _, _) = Mill();
    mill.TryFitRollSet(RollSet(world, "flatwide"), out _);
    MillSchedule schedule = mill.ScheduleFor(WorkPiece.Fresh(Stock.Bloom))!;

    Assert.Equal(expected, schedule.RungAt(gap));
  }

  #endregion

  #region Taking the set off

  private static TestPlayer WrenchHolder(TestWorld world) {
    var player = TestPlayer.Create(world);
    player.Hold(new ItemStack(world.RegisterItem("game:wrench-iron")));
    return player;
  }

  // Fails when the rolls box ignores a wrench: the set stays fitted and the pack stays empty.
  [Fact]
  public void A_wrench_on_the_rolls_takes_the_set_into_the_pack() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flat"), out _);
    TestPlayer player = WrenchHolder(world);

    Assert.True(
      Click(block, world, player, pos, pos, BlockRollingMill.RollsControl)
    );

    Assert.Null(mill.RollSet);
    Assert.Contains(
      Enumerable.Range(0, TestPlayer.HotbarSlots).Select(player.StackInSlot),
      s => s?.Collectible?.Code?.ToString() == "iiex:rollset-flat"
    );
  }

  // Fails when the take-off is not gated on a turning pass: the set leaves the bite mid-turn.
  [Fact]
  public void A_wrench_on_the_rolls_is_refused_while_a_pass_turns() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flat"), out _);
    TestPlayer player = WrenchHolder(world);
    Assert.True(mill.TryFeed(HotBar(world), 0).Accepted);
    mill.AdvancePass(0.25f, speed: 2f);

    Click(block, world, player, pos, pos, BlockRollingMill.RollsControl);

    Assert.NotNull(mill.RollSet);
    Assert.Equal(["iiex-rollingmill-busy"], Errors(player));
  }

  // Fails when a wrench on a stand with no set takes nothing yet answers silently.
  [Fact]
  public void A_wrench_on_the_rolls_of_an_empty_stand_names_the_missing_set() {
    var (world, mill, block, pos) = Mill();
    TestPlayer player = WrenchHolder(world);

    Click(block, world, player, pos, pos, BlockRollingMill.RollsControl);

    Assert.Equal(["iiex-rollingmill-norollset"], Errors(player));
  }

  // Fails when the wrench is honoured off the rolls: a click on the input deck takes the set.
  [Fact]
  public void A_wrench_off_the_rolls_leaves_the_set() {
    var (world, mill, block, pos) = Mill();
    mill.TryFitRollSet(RollSet(world, "flat"), out _);
    TestPlayer player = WrenchHolder(world);

    Click(block, world, player, pos, mill.InputDeck, FeedBox(mill));

    Assert.NotNull(mill.RollSet);
  }

  #endregion

  #region Saves

  // Fails when a mill saved before the gap existed loads with the roller at 0.
  [Fact]
  public void A_mill_saved_before_the_gap_existed_loads_at_the_widest_gap() {
    var (world, mill, _, _) = Mill();
    mill.TryFitRollSet(RollSet(world, "flatwide"), out _);
    mill.TryMoveRollGap(-1);
    var tree = new TreeAttribute();
    mill.ToTreeAttributes(tree);
    tree.RemoveAttribute("rmRollGap");

    var (_, loaded, _, _) = Mill();
    loaded.FromTreeAttributes(tree, world.World);

    Assert.Equal(2.0f, loaded.RollGap);
  }

  #endregion

  #region The draw

  // Fails when the lift is measured from the wrong gap, or unsigned.
  [Theory]
  [InlineData(0.16f, -1.84f)]
  [InlineData(1.0f, -1.0f)]
  [InlineData(2.0f, 0f)]
  public void The_top_roller_rides_the_set_gap_from_the_drawn_two(
    float gap,
    float lift
  ) {
    Assert.Equal(lift, RollingMillLayout.TopRollLift(gap));
  }

  // Fails when the flat and grooved sets are drawn at their shapes' rest pose, or the gap is not signed from it.
  [Theory]
  [InlineData("flat")]
  [InlineData("grooved")]
  public void Flat_and_grooved_draw_at_the_working_gap(string family) {
    float gap = RollingMillLayout.DrawGap(family, 2.5f, raised: false);

    Assert.Equal(1.0f, gap);
    Assert.Equal(-1.0f, RollingMillLayout.TopRollLift(gap));
  }

  private static JObject RuntimeShape() =>
    JObject.Parse(
      System.IO.File.ReadAllText(
        System.IO.Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "rollingmill.json"
        )
      )
    );

  private static float ClipLift(string clip, string element) =>
    (float)
      RuntimeShape()
        .SelectToken(
          $"animations[?(@.code=='{clip}')].keyframes[0].elements.{element}.offsetY"
        )!;

  // Fails when a rung's lift differs from the drawn clip's lift of the wide set's top group, or the clip is missing.
  [Theory]
  [InlineData(2.0f, "gap20")]
  [InlineData(1.5f, "gap15")]
  [InlineData(1.0f, "gap10")]
  [InlineData(0.75f, "gap075")]
  [InlineData(0.5f, "gap05")]
  [InlineData(0.25f, "gap025")]
  [InlineData(0.16f, "gap016")]
  public void Gap_pose_is_the_drawn_clip(float rung, string clip) {
    Assert.Contains(rung, RollingMillLayout.Rungs);
    Assert.Equal(
      ClipLift(clip, "LiftWide"),
      RollingMillLayout.TopRollLift(rung),
      3
    );
  }

  // Fails when a rung has no drawn clip, or a clip has no rung.
  [Fact]
  public void Every_rung_has_a_drawn_clip_and_no_clip_is_left_over() {
    int clips = RuntimeShape()
      .SelectTokens("animations[*].code")
      .Count(c => ((string)c!).StartsWith("gap"));

    Assert.Equal(RollingMillLayout.Rungs.Length, clips);
  }

  // Fails when the working gap's lift differs from gap10's lift of the flat or grooved group.
  [Theory]
  [InlineData("LiftFlat")]
  [InlineData("LiftGrooved")]
  public void Flat_and_grooved_work_at_the_gap10_pose(string element) {
    Assert.Equal(
      ClipLift("gap10", element),
      RollingMillLayout.TopRollLift(RollingMillLayout.WorkGap),
      3
    );
  }

  private static (float X0, float X1) DrawnSpan(string group, string name) {
    JToken element = RuntimeShape()
      .SelectTokens(
        $"elements[?(@.name=='{group}')].children[?(@.name=='{name}')]"
      )
      .Single();
    // The shape is authored 16 voxels west of the barrel frame the passes are in.
    return ((float)element["from"]![0]! + 16f, (float)element["to"]![0]! + 16f);
  }

  // Fails when a drawn scraper or guard strays outside the groove its pass lists, or a pass has no drawn part.
  [Fact]
  public void Passes_hold_the_drawn_scrapers_and_guards() {
    string[] scrapers = ["Scraper15", "Scraper10", "Scraper05", "Scraper025"];
    string[] guards =
    [
      "Guard20",
      "Guard15",
      "Guard10",
      "Guard05",
      "Guard025",
      "GuardOval",
      "GuardRound",
    ];
    for (int i = 0; i < scrapers.Length; i++)
      AssertWithin(
        RollingMillLayout.FlatPasses[i],
        DrawnSpan("RollersFlat", scrapers[i])
      );
    for (int i = 0; i < guards.Length; i++)
      AssertWithin(
        RollingMillLayout.GroovedPasses[i],
        DrawnSpan("RollersGrooved", guards[i])
      );
    Assert.Equal(scrapers.Length, RollingMillLayout.FlatPasses.Length);
    Assert.Equal(guards.Length, RollingMillLayout.GroovedPasses.Length);
  }

  private static void AssertWithin(RollPass pass, (float X0, float X1) span) {
    Assert.InRange(span.X0, pass.X0 - 0.001f, pass.X1);
    Assert.InRange(span.X1, pass.X0, pass.X1 + 0.001f);
  }

  #endregion

  #region The drawn mill

  // How far a point stands from where the widest gap draws it; the run stands, so only the gap clips differ.
  private static Vector3 Moved(
    BEBehaviorMotion motion,
    string element,
    ShapeMotion shape
  ) {
    var at = new Vector3(8f, 15f, 8f);
    MotionState widest = new([
      new MotionClip(MillPose.Cycle, MillPose.CycleFrame(0f)),
      new MotionClip(MillPose.GapClips[0], 0f),
    ]);
    return Vector3.Transform(at, motion.PoseOf(element))
      - Vector3.Transform(at, shape.Pose(widest, element));
  }

  private static ShapeMotion Motions() =>
    ShapeMotion.From(
      Newtonsoft.Json.JsonConvert.DeserializeObject<Shape>(
        RuntimeShape().ToString()
      )!
    );

  // The client twin of a mill fitted with the wide set and screwed `steps` (negative lowers).
  private static (
    TestWorld World,
    BlockEntityRollingMill Server,
    ClientTwin Twin
  ) Twin(int steps, string family = "flatwide") {
    var (world, mill, block, _) = Mill();
    MotionMills.Drawable(world);
    block.Shape = new CompositeShape {
      Base = new AssetLocation("iiex:forming/rollingmill"),
    };
    mill.TryFitRollSet(RollSet(world, family), out _);
    for (int i = 0; i < Math.Abs(steps); i++)
      mill.TryMoveRollGap(Math.Sign(steps));
    return (world, mill, ClientTwin.Stand(world, mill)[0]);
  }

  // Fails when the drawn gap clips ignore the gap, the lift names a child that is not there, or the bottom roll
  // moves.
  [Theory]
  [InlineData(-3, -1.25f)]
  [InlineData(-1, -0.5f)]
  [InlineData(0, 0.0f)]
  public void The_drawn_top_roller_stands_at_the_set_gap(int steps, float top) {
    var (world, _, twin) = Twin(steps);
    using var scope = world;
    BEBehaviorMotion motion = twin.DrawMotion();
    ShapeMotion shape = Motions();

    Assert.Equal(top, Moved(motion, RollingMillLayout.TopRollPath, shape).Y, 3);
    Assert.Equal(
      0f,
      Moved(motion, "RollersFlatWide20/FlatDown2", shape).Length(),
      3
    );
  }

  // Fails when the top spindle stays at rest while the top roll drops, or takes another rung's tilt.
  [Theory]
  [InlineData(0, "gap20")]
  [InlineData(-1, "gap15")]
  [InlineData(-2, "gap10")]
  [InlineData(-3, "gap075")]
  [InlineData(-4, "gap05")]
  [InlineData(-5, "gap025")]
  [InlineData(-6, "gap016")]
  public void Spindle_tilt_is_the_drawn_clip(int steps, string clip) {
    var (world, _, twin) = Twin(steps);
    using var scope = world;
    BEBehaviorMotion motion = twin.DrawMotion();

    float expected = (float)
      RuntimeShape()
        .SelectToken(
          $"animations[?(@.code=='{clip}')].keyframes[0].elements.SpindleUp.rotationZ"
        )!;
    Vector3 along = Vector3.TransformNormal(
      Vector3.UnitX,
      motion.PoseOf(RollingMillLayout.SpindlePath)
    );
    Assert.Equal(expected, MathF.Atan2(along.Y, along.X) * 180f / MathF.PI, 3);
  }

  // Fails when the top chocks, necks and screws stay at rest while the top roll goes to the working gap.
  [Theory]
  [InlineData("flat", 0)]
  [InlineData("grooved", 0)]
  [InlineData("flatwide", -2)]
  public void Top_roll_axis_is_ShaftUp_s_at_the_working_gap(
    string family,
    int steps
  ) {
    var (world, _, twin) = Twin(steps, family);
    using var scope = world;
    BEBehaviorMotion motion = twin.DrawMotion();
    ShapeMotion shape = Motions();

    float top = Moved(
      motion,
      RollingMillLayout.TopRollPathFor(family)!,
      shape
    ).Y;

    Assert.True(top < -0.1f, $"the top roll stands {top} from the widest");
    Assert.Equal(
      top,
      Moved(motion, RollingMillLayout.LiftPath + "/ShaftUp", shape).Y,
      3
    );
  }

  // Fails when the stand's draw list drops the pinion stand or the spindle groups of the drive cell.
  [Fact]
  public void The_drawn_mill_holds_the_pinion_stand_and_the_spindle() {
    var (world, _, twin) = Twin(0);
    using var scope = world;
    BEBehaviorMotion motion = twin.DrawMotion();

    MotionDrawn shown = motion.Shown!;
    Assert.Contains("ShaftHousings/*", shown.Elements!);
    Assert.Contains(
      shown.Parts,
      p => p.Path.StartsWith(RollingMillLayout.SpindlePath + "/")
    );
    Assert.Contains(shown.Parts, p => p.Path == "MainShafts/PinionUp");
  }

  // Fails when a gap change asks for a new mesh or a redraw, or the drawn parts keep the old gap.
  [Fact]
  public void A_new_gap_is_drawn_with_the_same_meshes() {
    var (world, server, twin) = Twin(0);
    using var scope = world;
    BEBehaviorMotion motion = twin.DrawMotion();
    var client = (BlockEntityRollingMill)twin.Twin;
    MotionPart[] parts = [.. motion.Parts];
    world.ClientApi.World.BlockAccessor.ClearReceivedCalls();

    server.TryMoveRollGap(-1);
    twin.Sync();
    client.StepDrawnGap(10f);

    Assert.Equal(parts, motion.Parts);
    world
      .ClientApi.World.BlockAccessor.DidNotReceive()
      .MarkBlockDirty(Arg.Any<BlockPos>());
    Assert.Equal(
      -0.5f,
      Moved(motion, RollingMillLayout.TopRollPath, Motions()).Y,
      3
    );
  }

  private static BlockEntityRollingMill Client(ClientTwin twin) =>
    (BlockEntityRollingMill)twin.Twin;

  // The gap clips the drawn state weighs, by name.
  private static string[] Weighed(ClientTwin twin) =>
    [
      .. Client(twin)
        .DrawnMotion()
        .Clips.Where(c => c.Clip != MillPose.Cycle && c.Weight > 0f)
        .Select(c => c.Clip),
    ];

  // Fails when a set of another family is drawn travelling from the gap before it: two rungs would weigh in.
  [Fact]
  public void Fitting_a_set_draws_its_gap_at_once() {
    var (world, mill, twin) = MotionMills.MotionTwin();
    using var scope = world;
    Assert.Equal(["gap20"], Weighed(twin));

    Assert.True(mill.TryFitRollSet(RollSet(world, "grooved"), out _));
    Assert.True(twin.Sync());

    Assert.Equal(["gap10"], Weighed(twin));
  }

  // The turn of the west screw in degrees, as the drawn clips key it, after one render frame of dt seconds.
  private static float ScrewTurn(ClientTwin twin, float dt) {
    ((IRenderer)twin.Twin).OnRenderFrame(dt, EnumRenderStage.Before);
    JObject shape = RuntimeShape();
    return Client(twin)
      .DrawnMotion()
      .Clips.Where(c => c.Clip != MillPose.Cycle)
      .Sum(c =>
        c.Weight
        * (float)
          shape.SelectToken(
            $"animations[?(@.code=='{c.Clip}')].keyframes[0].elements.ScrewW.rotationY"
          )!
      );
  }

  // Fails when the screws are posed by easing a clip's weight instead of travelling at a rate: the first frames then
  // turn the most and the last crawl, so the steps are not equal and the first passes 30 deg at 60 fps.
  [Fact]
  public void The_raised_screws_turn_at_five_turns_a_second() {
    var (world, mill, twin) = MotionMills.MotionTwin();
    using var scope = world;
    Assert.True(mill.TryFitRollSet(RollSet(world, "grooved"), out _));
    Assert.True(twin.Sync());
    ScrewTurn(twin, 0.016f);
    float lowered = ScrewTurn(twin, 0.016f);
    Assert.Equal(-1440f, lowered, 1);

    Assert.True(mill.TryRaiseToTop(out _));
    Assert.True(twin.Sync());
    var turns = new List<float> { lowered };
    for (int i = 0; i < 60; i++)
      turns.Add(ScrewTurn(twin, 1f / 60f));

    List<float> steps = turns.Zip(turns.Skip(1), (a, b) => b - a).ToList();
    int arrival = turns.FindIndex(t => Math.Abs(t) < 0.01f);
    Assert.InRange(arrival, 46, 50);
    foreach (float step in steps.Take(arrival - 1)) {
      Assert.InRange(step, 0f, 30.5f);
      Assert.Equal(steps[0], step, steps[0] * 0.1f);
    }
    Assert.Equal(0f, turns[^1], 2);
  }

  // Fails when a gap between two rungs weighs one clip alone: the screws would stand at a rung and jump to the next.
  [Fact]
  public void A_gap_between_rungs_weighs_the_two_clips_either_side() {
    var weights = new float[MillPose.GapClips.Length];

    MillPose.GapWeights(1.25f, weights);

    Assert.Equal([0f, 0.5f, 0.5f, 0f, 0f, 0f, 0f], weights);
    MillPose.GapWeights(3f, weights);
    Assert.Equal(1f, weights[0]);
    MillPose.GapWeights(0.1f, weights);
    Assert.Equal(1f, weights[^1]);
    MillPose.GapWeights(0.75f, weights);
    Assert.Equal(1f, weights.Sum(), 4);
    Assert.Equal(1f, weights[3], 4);
  }

  // Fails when Travel steps past the target or at a rate other than the screws' turn.
  [Theory]
  [InlineData(1f, 2f, 0.1f, 1.125f)]
  [InlineData(2f, 1f, 0.1f, 1.875f)]
  [InlineData(1f, 1.05f, 0.1f, 1.05f)]
  [InlineData(1f, 2f, -1f, 1f)]
  public void The_drawn_gap_travels_at_the_screw_rate(
    float drawn,
    float target,
    float dt,
    float expected
  ) => Assert.Equal(expected, MillPose.Travel(drawn, target, dt), 4);

  // Fails when the rolls' clip takes its frame from anything but the run's angle, so it moves on a still line.
  [Fact]
  public void A_completed_mill_on_a_still_line_shows_its_clip_at_rest() {
    var (world, _, twin) = MotionMills.MotionTwin();
    using var scope = world;
    var shown = Client(twin);

    for (int round = 0; round < 8; round++) {
      float dt = round % 2 == 0 ? 0.016f : 0.25f;
      ((IRenderer)shown).OnRenderFrame(dt, EnumRenderStage.Before);

      MotionClip cycle = shown.DrawnMotion().Clips[0];
      Assert.Equal(
        new MotionClip(
          MillPose.Cycle,
          MillPose.CycleFrame(shown.ShapeAngleRad())
        ),
        cycle
      );
    }
  }

  #endregion
}
