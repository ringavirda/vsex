using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Feeding the mill: input and output decks swap when the drive reverses, per
/// <see cref="BlockEntityRollingMill.InputDeck"/>.</summary>
public class RollingMillFeedTests {
  private static (
    TestWorld World,
    BlockEntityRollingMill Mill,
    BlockPos Pos
  ) Mill(string orientation = "we") {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));

    var block = TestBlocks.Configure(
      new BlockRollingMill(),
      $"iiex:forming-rollingmill-{FormerOrientations.Mill(orientation)}",
      1,
      ("type", "rollingmill"),
      ("orientation", FormerOrientations.Mill(orientation))
    );
    block.SetNetworkTypeForTest("rollingmill");
    block.ApplyOrientationForTest(FormerOrientations.Mill(orientation));

    var pos = new BlockPos(0, 0, 0);
    var mill = new BlockEntityRollingMill();
    world.Place(pos, block, mill);
    world.Attach(mill);
    world.AddNode(pos, "mpshaft");
    // The harness's ModLoader does not hand back the graph manager; wired in manually here.
    ReflectionHelpers.SetProperty(mill, "NetworkSystem", world.Networks);
    return (world, mill, pos);
  }

  // Advances in the same dt steps the mill's own tick uses.
  private static bool RunPass(
    BlockEntityRollingMill mill,
    float speed = 2f,
    int steps = 400
  ) {
    for (int i = 0; i < steps; i++)
      if (mill.AdvancePass(0.25f, speed))
        return true;
    return false;
  }

  private static ItemStack Piece(TestWorld world) {
    var stack = new ItemStack(world.RegisterItem("iiex:stock-bloom"));
    WorkPiece.Fresh(Stock.Bloom).ToStack(stack);
    return stack;
  }

  #region The two decks

  [Fact]
  public void The_piece_goes_in_one_deck_and_comes_out_the_other() {
    var (_, mill, _) = Mill();
    Assert.NotEqual(mill.InputDeck, mill.OutputDeck);
  }

  [Fact]
  public void Both_decks_flank_the_roll_stand() {
    // The two footprint cells either side of the principal along the feed axis.
    var (_, mill, pos) = Mill();
    int angle = ((BlockRollingMill)mill.Block).StructureAngle;

    var near = ExOrientation.GlobalPos(pos, 0, 0, -1, angle);
    var far = ExOrientation.GlobalPos(pos, 0, 0, 1, angle);

    Assert.Contains(mill.InputDeck, new[] { near, far });
    Assert.Contains(mill.OutputDeck, new[] { near, far });
  }

  [Fact]
  public void Reversing_the_drive_swaps_the_feed_side() {
    // Rotation direction sets which side is fed.
    var (world, mill, pos) = Mill();
    MpRunSeed.Turn(world, pos, 1f);

    BlockPos forwardInput = mill.InputDeck;
    BlockPos forwardOutput = mill.OutputDeck;

    MpRunSeed.Turn(world, pos, -1f);

    Assert.Equal(forwardOutput, mill.InputDeck);
    Assert.Equal(forwardInput, mill.OutputDeck);
  }

  // Fails when the deck sense takes the world sign of the run on the ns variant, whose shape turns the other way.
  [Theory]
  [InlineData("we", 1f, -1, 0)]
  [InlineData("we", -1f, 1, 0)]
  [InlineData("ns", 1f, 1, 90)]
  [InlineData("ns", -1f, -1, 90)]
  public void The_input_deck_follows_the_run_in_the_shapes_frame(
    string orientation,
    float speed,
    int inputZ,
    int angle
  ) {
    var (world, mill, pos) = Mill(orientation);
    MpRunSeed.Turn(world, pos, speed);

    Assert.Equal(
      ExOrientation.GlobalPos(pos, 0, 0, inputZ, angle),
      mill.InputDeck
    );
    Assert.Equal(
      ExOrientation.GlobalPos(pos, 0, 0, -inputZ, angle),
      mill.OutputDeck
    );
  }

  private static void PassTick(BlockEntityRollingMill mill) =>
    typeof(BlockEntityRollingMill)
      .GetMethod("OnPassTick", BindingFlags.Instance | BindingFlags.NonPublic)!
      .Invoke(mill, [0f]);

  private static FieldInfo DrawnField =>
    typeof(BlockEntityRollingMill).GetField(
      "_drawnRemaining",
      BindingFlags.Instance | BindingFlags.NonPublic
    )!;

  // Fails when the client reads its own empty run for the feed side, the help's deck and the rumble pitch, or
  // the server's pass tick leaves the sense and speed out of the tree (drop the SyncDrive call from OnPassTick).
  [Theory]
  [InlineData("we", -2f)]
  [InlineData("ns", 2f)]
  public void A_client_with_no_run_reads_the_feed_side_the_server_synced(
    string orientation,
    float speed
  ) {
    var (world, server, pos) = Mill(orientation);
    MpRunSeed.Turn(world, pos, speed);
    PassTick(server);
    var tree = new TreeAttribute();
    server.ToTreeAttributes(tree);
    var (_, client, _) = Mill(orientation);
    client.Api = world.ClientApi;
    client.FromTreeAttributes(tree, world.ClientApi.World);

    Assert.Equal(server.FeedSide, client.FeedSide);
    Assert.Equal(
      server.FeedsFrom(BlockRollingMill.DeckSouthControl),
      client.FeedsFrom(BlockRollingMill.DeckSouthControl)
    );
    Assert.Equal(
      server.FeedsFrom(BlockRollingMill.DeckNorthControl),
      client.FeedsFrom(BlockRollingMill.DeckNorthControl)
    );
    Assert.Equal(MathF.Abs(speed), client.DriveRadS, 1);
  }

  // Fails when the cooled heat is left on the mill: the piece leaves at the heat it was fed at.
  [Fact]
  public void A_piece_leaves_at_the_heat_the_mill_cooled_it_to() {
    var (world, mill, _) = Mill();
    ItemStack piece = Piece(world);
    piece.Collectible.SetTemperature(world.World, piece, 1100f);
    mill.BeginPass(0.25f, 3f, 80f, 1100f, 3.7f, piece);
    Assert.True(RunPass(mill));

    var tree = new TreeAttribute();
    mill.ToTreeAttributes(tree);
    float cooled = tree.GetFloat("rmTemp");
    ItemStack dropped = world.Drops[^1];

    Assert.True(cooled < 1090f, cooled.ToString());
    Assert.Equal(
      cooled,
      dropped.Collectible.GetTemperature(world.World, dropped),
      0
    );
  }

  // Fails when the piece is dropped at the deck cell's middle instead of where its exit segment was drawn, or when the
  // drawn side and the deck the piece is fed from disagree on the ns variant.
  [Theory]
  [InlineData("we", 2f)]
  [InlineData("we", -2f)]
  [InlineData("ns", 2f)]
  [InlineData("ns", -2f)]
  public void A_rolled_piece_lies_where_its_exit_segment_was_drawn(
    string orientation,
    float speed
  ) {
    var (world, mill, pos) = Mill(orientation);
    MpRunSeed.Turn(world, pos, speed);
    BlockPos input = mill.InputDeck;
    BlockPos output = mill.OutputDeck;
    Assert.True(
      mill.BeginPass(0.25f, 3f, 40f, 1100f, 3.7f, Piece(world), grooveX: 4f)
    );
    int angle = ((BlockRollingMill)mill.Block).StructureAngle;
    Assert.Equal(
      input,
      ExOrientation.GlobalPos(pos, 0, 0, mill.FedFar ? 1 : -1, angle)
    );
    Assert.True(RunPass(mill, Math.Abs(speed)));

    var (_, exit) = MillPieceLayout.Spans(
      MillPieceLayout.Segments(0f, 40f, 60f),
      mill.FedFar
    );
    var (dx, dz) = ExOrientation.RotateXZ(
      (4f - 8f) / 16.0,
      Math.Clamp(
        (exit.Centre - 8f) / 16.0,
        -MillPieceLayout.RestFar,
        MillPieceLayout.RestFar
      ),
      angle
    );
    Vec3d at = world.Spawns[^1].At;

    Assert.Equal(pos.X + 0.5 + dx, at.X, 3);
    Assert.Equal(pos.Z + 0.5 + dz, at.Z, 3);
    Assert.Equal(
      output,
      new BlockPos(
        (int)Math.Floor(at.X),
        (int)Math.Floor(at.Y),
        (int)Math.Floor(at.Z)
      )
    );
  }

  [Fact]
  public void Only_the_current_input_deck_accepts_a_piece() {
    var (_, mill, _) = Mill();
    Assert.True(mill.IsInputDeck(mill.InputDeck));
    Assert.False(mill.IsInputDeck(mill.OutputDeck));
  }

  [Fact]
  public void The_whole_input_row_is_feedable_along_the_barrel() {
    // Every cell of the deck row feeds.
    var (_, mill, pos) = Mill();
    int angle = ((BlockRollingMill)mill.Block).StructureAngle;
    int inZ = mill.InputDeck.Equals(
      ExOrientation.GlobalPos(pos, 0, 0, 1, angle)
    )
      ? 1
      : -1;

    int top = MillFeed.DeckOriginOffset;
    int bottom = top - MillFeed.DeckCells;
    for (int x = top; x > bottom; x--)
      Assert.True(
        mill.IsInputDeck(ExOrientation.GlobalPos(pos, x, 0, inZ, angle)),
        $"deck cell at local x={x} must be feedable"
      );

    // The row does not bleed past the footprint, and the far row is still refused.
    Assert.False(
      mill.IsInputDeck(ExOrientation.GlobalPos(pos, bottom, 0, inZ, angle))
    );
    Assert.False(
      mill.IsInputDeck(ExOrientation.GlobalPos(pos, -1, 0, -inZ, angle))
    );
  }

  [Fact]
  public void The_deck_row_spans_the_whole_barrel() {
    var (_, mill, pos) = Mill();
    int angle = ((BlockRollingMill)mill.Block).StructureAngle;

    int cells = 0;
    int top = MillFeed.DeckOriginOffset;
    int bottom = top - MillFeed.DeckCells;
    for (int x = top; x > bottom; x--) {
      Assert.True(
        mill.IsInputDeck(ExOrientation.GlobalPos(pos, x, 0, 1, angle))
          || mill.IsInputDeck(ExOrientation.GlobalPos(pos, x, 0, -1, angle))
      );
      cells++;
    }

    Assert.Equal(3, cells);
  }

  #endregion

  #region Feeding and ejecting

  [Fact]
  public void A_finished_pass_drops_the_piece_on_the_output_deck() {
    var (world, mill, _) = Mill();
    ItemStack piece = Piece(world);

    Assert.True(mill.BeginPass(0.25f, 3f, 1f, 1100f, 3.7f, piece));
    Assert.Empty(world.Drops); // still in the rolls

    Assert.True(mill.AdvancePass(10f, speed: 1f)); // plenty of travel: it clears
    Assert.Single(world.Drops);
    Assert.Same(piece, world.Drops[0]);
  }

  [Fact]
  public void The_piece_is_not_duplicated_by_a_second_advance() {
    var (world, mill, _) = Mill();
    mill.BeginPass(0.25f, 3f, 1f, 1100f, 3.7f, Piece(world));
    mill.AdvancePass(10f, 1f);
    mill.AdvancePass(10f, 1f); // idle: must not drop again

    Assert.Single(world.Drops);
  }

  [Fact]
  public void A_piece_still_in_the_rolls_has_not_been_dropped() {
    var (world, mill, _) = Mill();
    mill.BeginPass(0.25f, 3f, length: 100f, 1100f, 3.7f, Piece(world));

    mill.AdvancePass(1f, speed: 1f); // barely started
    Assert.True(mill.IsRolling);
    Assert.Empty(world.Drops);
  }

  [Fact]
  public void Pulling_the_stock_back_out_does_not_eject_it_through_the_mill() {
    // Cancelling takes the piece off the input side; it must not reach the output deck.
    var (world, mill, _) = Mill();
    mill.BeginPass(0.25f, 3f, 100f, 1100f, 3.7f, Piece(world));

    mill.CancelPass();

    Assert.False(mill.IsRolling);
    Assert.Empty(world.Drops);
  }

  [Fact]
  public void Breaking_the_mill_hands_back_a_piece_jammed_in_the_rolls() {
    // Breaking the machine must not swallow a stalled piece.
    var (world, mill, _) = Mill();
    mill.BeginPass(0.25f, 3f, 100f, 1100f, 3.7f, Piece(world));
    mill.AdvancePass(1f, speed: 0f); // jammed
    Assert.True(mill.IsStalled);

    mill.OnBlockBroken();

    Assert.Single(world.Drops);
  }

  // Fails when the jammed piece is ejected at the heat it was fed at instead of the heat the mill cooled it to
  // (drop the SetTemperature from EjectPiece).
  [Fact]
  public void A_piece_broken_out_of_a_jam_leaves_at_the_cooled_heat() {
    var (world, mill, _) = Mill();
    ItemStack piece = Piece(world);
    piece.Collectible.SetTemperature(world.World, piece, 1100f);
    mill.BeginPass(0.25f, 3f, 100f, 1100f, 3.7f, piece);
    for (int i = 0; i < 40; i++)
      mill.AdvancePass(0.25f, speed: 0f);
    var tree = new TreeAttribute();
    mill.ToTreeAttributes(tree);
    float cooled = tree.GetFloat("rmTemp");

    mill.OnBlockBroken();

    ItemStack dropped = world.Drops[^1];
    Assert.True(cooled < 1090f, cooled.ToString());
    Assert.Equal(
      cooled,
      dropped.Collectible.GetTemperature(world.World, dropped),
      0
    );
  }

  // Fails when a sync resets the drawn remaining to the server's while the drawing is within a tick of it, which
  // snaps the drawn piece back (restore the unconditional assignment in FromTreeAttributes).
  [Fact]
  public void A_sync_mid_pass_keeps_the_drawn_piece_where_it_is() {
    var (world, server, _) = Mill();
    server.BeginPass(0.25f, 3f, 80f, 1100f, 3.7f, Piece(world));
    var tree = new TreeAttribute();
    server.ToTreeAttributes(tree);
    float remaining = tree.GetFloat("rmRemaining");
    var (_, client, _) = Mill();
    client.Api = world.ClientApi;
    client.FromTreeAttributes(tree, world.ClientApi.World);
    DrawnField.SetValue(client, remaining - 2f);

    client.FromTreeAttributes(tree, world.ClientApi.World);

    Assert.Equal(remaining - 2f, (float)DrawnField.GetValue(client)!, 3);
  }

  // Fails when a sync leaves a drawing far from the server's remaining where it was (a pass that began or ended
  // between syncs).
  [Fact]
  public void A_sync_far_from_the_drawn_piece_resets_it() {
    var (world, server, _) = Mill();
    server.BeginPass(0.25f, 3f, 80f, 1100f, 3.7f, Piece(world));
    var tree = new TreeAttribute();
    server.ToTreeAttributes(tree);
    float remaining = tree.GetFloat("rmRemaining");
    var (_, client, _) = Mill();
    client.Api = world.ClientApi;
    DrawnField.SetValue(client, remaining - 30f);

    client.FromTreeAttributes(tree, world.ClientApi.World);

    Assert.Equal(remaining, (float)DrawnField.GetValue(client)!, 3);
  }

  [Fact]
  public void A_pass_can_be_run_without_a_piece_for_the_physics_alone() {
    // BeginPass takes no stack when only the load model is being driven, and must not invent a drop.
    var (world, mill, _) = Mill();
    Assert.True(mill.BeginPass(0.25f, 3f, 1f, 1100f, 3.7f));

    Assert.True(mill.AdvancePass(10f, 1f));
    Assert.Empty(world.Drops);
  }

  #endregion

  #region Feeding through the machine end to end

  // A mill with a flat set fitted, and a hot fresh bloom to feed it.
  private static (
    TestWorld World,
    BlockEntityRollingMill Mill,
    ItemStack Stock
  ) Fitted(double rollRadius = 3.7) {
    var (world, mill, _) = Mill();

    var setItem = world.RegisterItem("iiex:rollset-flat");
    setItem.Attributes = new Vintagestory.API.Datastructures.JsonObject(
      Newtonsoft.Json.Linq.JToken.Parse(
        $$"""
        { "rollset": {
            "family": "flat",
            "accepts": [ "bloom" ],
            "barrelWidth": 6.0,
            "rollRadius": {{rollRadius}} } }
        """
      )
    );
    Assert.True(mill.TryFitRollSet(new ItemStack(setItem), out _));

    ItemStack stock = Piece(world);
    stock.Collectible.SetTemperature(world.World, stock, 1100f);
    return (world, mill, stock);
  }

  [Fact]
  public void A_bloom_straight_off_the_grid_takes_its_first_pass() {
    // A real crafted bloom carries its form on the item type, not the stack.
    var (world, mill, _) = Fitted();

    Item bloom = world.RegisterItem("iiex:stock-bloom-fresh");
    bloom.Attributes = new Vintagestory.API.Datastructures.JsonObject(
      Newtonsoft.Json.Linq.JToken.Parse("""{ "stockForm": "bloom" }""")
    );
    var stack = new ItemStack(bloom);
    stack.Collectible.SetTemperature(world.World, stack, 1100f);

    FeedDecision decision = mill.TryFeed(stack, 0);

    Assert.True(decision.Accepted, $"refused as {decision.Verdict}");
    Assert.True(mill.IsRolling);
  }

  [Theory]
  [InlineData(3.7)]
  [InlineData(3.0)]
  public void Wide_set_travels_slower(double rollRadius) {
    var (_, mill, stock) = Fitted(rollRadius);
    Assert.True(mill.TryFeed(stock, 0).Accepted);

    float before = mill.Remaining;
    mill.AdvancePass(0.5f, speed: 1f);

    Assert.Equal((float)rollRadius * 0.5f, before - mill.Remaining, 4);
  }

  // Fails when the bite reads the piece's own width instead of the set's: a fresh pile (20 wide across the wide set, 2 as
  // it lies) then draws a tenth of its round.
  [Fact]
  public void A_fresh_pile_bites_across_the_wide_set_at_its_full_width() {
    var (world, mill, _) = Mill();
    var setItem = world.RegisterItem("iiex:rollset-flatwide");
    setItem.Attributes = new Vintagestory.API.Datastructures.JsonObject(
      Newtonsoft.Json.Linq.JToken.Parse(
        """
        { "rollset": {
            "family": "flatwide",
            "accepts": [ "pile4" ],
            "barrelWidth": 24.0,
            "rollRadius": 4.0 } }
        """
      )
    );
    Assert.True(mill.TryFitRollSet(new ItemStack(setItem), out _));
    var registry = new ProcessRouteRegistry();
    foreach (ProcessRoute route in ProcessRouteSeeds.Shipped())
      Assert.Empty(registry.Contribute(route));
    ReflectionHelpers.SetProperty(mill, "Routes", registry);

    var stack = new ItemStack(world.RegisterItem("iiex:stock-pile4"));
    WorkPiece.Fresh(Stock.Pile4).ToStack(stack);
    stack.Collectible.SetTemperature(world.World, stack, 1100f);

    FeedDecision decision = mill.TryFeed(stack, 0);

    Assert.True(decision.Accepted, $"refused as {decision.Verdict}");
    float perWidth =
      mill.LoadTorque(1f) * BlockEntityRollingMill.RunNodes / 20f;
    Assert.Equal(
      IiexValues.RollingHotFlowStress * decision.Draft * 4f,
      perWidth,
      1
    );
  }

  [Fact]
  public void A_bloom_is_run_the_length_the_fitted_sets_spread_gives_it() {
    var (world, mill, _) = Mill();
    var setItem = world.RegisterItem("iiex:rollset-flatwide");
    setItem.Attributes = new Vintagestory.API.Datastructures.JsonObject(
      Newtonsoft.Json.Linq.JToken.Parse(
        """
        { "rollset": {
            "family": "flatwide",
            "accepts": [ "bloom" ],
            "barrelWidth": 16.0,
            "rollRadius": 3.7 } }
        """
      )
    );
    Assert.True(mill.TryFitRollSet(new ItemStack(setItem), out _));

    var stock = new ItemStack(world.RegisterItem("iiex:stock-bloom"));
    new WorkPiece(Stock.Bloom, 0.5f, 0f).ToStack(stock);
    stock.Collectible.SetTemperature(world.World, stock, 1100f);

    // 0.5 to the 0.25 gap: the round lands at 0.375.
    FeedDecision decision = mill.TryFeed(stock, 4);

    Assert.True(decision.Accepted, $"refused as {decision.Verdict}");
    double ratio = 2d / 0.375;
    double width = 2d * System.Math.Cbrt(ratio);
    Assert.Equal(5d * ratio / (width / 2d), mill.Remaining, 2);
  }

  // The player's click on the input deck, through the block.
  internal static bool ClickFeed(
    TestWorld world,
    BlockEntityRollingMill mill,
    TestPlayer player
  ) {
    var block = (BlockRollingMill)mill.Block;
    var sel = new BlockSelection {
      Position = mill.Pos.Copy(),
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
      SelectionBoxId =
        mill.FeedSide == "north"
          ? BlockRollingMill.DeckNorthControl
          : BlockRollingMill.DeckSouthControl,
    };
    return ((IFillerInteractionTarget)block).OnFillerInteractStart(
      world.World,
      player.Player,
      sel,
      mill.InputDeck
    );
  }

  [Theory]
  [InlineData(1)]
  [InlineData(3)]
  public void A_fed_piece_comes_out_whole_and_the_hand_keeps_the_rest(int held) {
    var (world, mill, stock) = Fitted();
    var broad = world.RegisterItem("iiex:rollset-flatbroad");
    broad.Attributes = new Vintagestory.API.Datastructures.JsonObject(
      Newtonsoft.Json.Linq.JToken.Parse(
        """
        { "rollset": {
            "family": "flat",
            "accepts": [ "bloom" ],
            "barrelWidth": 16.0,
            "rollRadius": 3.7 } }
        """
      )
    );
    Assert.True(mill.TryFitRollSet(new ItemStack(broad), out _));
    var registry = new ProcessRouteRegistry();
    Assert.True(
      ProcessRoute.TryParse(
        new Vintagestory.API.Datastructures.JsonObject(
          Newtonsoft.Json.Linq.JToken.Parse(
            """
            { "family": "bloom",
              "stages": [ { "thickness": 1.5, "acceptedBy": [ "flat" ] } ] }
            """
          )
        ),
        out ProcessRoute? route,
        out string? error
      ),
      error
    );
    registry.Contribute(route!);
    ReflectionHelpers.SetProperty(mill, "Routes", registry);
    var player = TestPlayer.Create(world);
    // A hot hand would drop its stack when the slot is marked dirty.
    player.GameMode = EnumGameMode.Creative;
    stock.StackSize = held;
    player.Hold(stock);

    Assert.True(ClickFeed(world, mill, player));
    Assert.True(mill.IsRolling);
    Assert.True(RunPass(mill));

    Assert.Equal(1, world.Drops[^1].StackSize);
    Assert.Equal(held - 1, player.ActiveSlot.Itemstack?.StackSize ?? 0);
  }

  #region Claiming a finished item

  // A mill fitted with a set whose one rung names a finished item.
  private static (
    TestWorld World,
    BlockEntityRollingMill Mill,
    ItemStack Stock
  ) FittedWithOutput(string outputCode) {
    var (world, mill, _) = Mill();

    var setItem = world.RegisterItem("iiex:rollset-claiming");
    setItem.Attributes = new Vintagestory.API.Datastructures.JsonObject(
      Newtonsoft.Json.Linq.JToken.Parse(
        """
        { "rollset": {
            "family": "claiming",
            "accepts": [ "bloom" ],
            "barrelWidth": 16.0,
            "rollRadius": 3.7 } }
        """
      )
    );
    Assert.True(mill.TryFitRollSet(new ItemStack(setItem), out _));
    ReflectionHelpers.SetProperty(mill, "Routes", ClaimingRoute(outputCode));

    ItemStack stock = Piece(world);
    stock.Collectible.SetTemperature(world.World, stock, 1100f);
    return (world, mill, stock);
  }

  // A one-rung bloom route whose single stage is a stopping point.
  private static ProcessRouteRegistry ClaimingRoute(string outputCode) {
    var registry = new ProcessRouteRegistry();
    Assert.True(
      ProcessRoute.TryParse(
        new Vintagestory.API.Datastructures.JsonObject(
          Newtonsoft.Json.Linq.JToken.Parse(
            $$"""
            {
              "family": "bloom",
              "stages": [
                { "thickness": 1.5, "acceptedBy": [ "claiming" ], "code": "{{outputCode}}" }
              ]
            }
            """
          )
        ),
        out ProcessRoute? route,
        out string? error
      ),
      error
    );
    Assert.Empty(registry.Contribute(route!));
    return registry;
  }

  [Fact]
  public void A_stage_that_names_a_finished_item_ejects_that_item_not_stock() {
    var (world, mill, stock) = FittedWithOutput("iiex:nailplate");
    world.RegisterItem("iiex:nailplate");

    // Two feeds: the first lands the half-step, the second the gap the stage sits on.
    for (int i = 0; i < WorkPiece.FeedsPerGap; i++) {
      Assert.True(mill.TryFeed(stock, 0).Accepted, $"feed {i} refused");
      Assert.True(RunPass(mill), $"pass {i} did not finish");
    }

    ItemStack ejected = world.Drops[^1];
    Assert.Equal("iiex:nailplate", ejected.Collectible.Code.ToString());
    Assert.Equal(1, ejected.StackSize); // one piece in, one piece out
  }

  [Fact]
  public void A_claimed_item_keeps_the_heat_the_piece_came_off_the_rolls_with() {
    var (world, mill, stock) = FittedWithOutput("iiex:nailplate");
    Item plate = world.RegisterItem("iiex:nailplate");

    for (int i = 0; i < WorkPiece.FeedsPerGap; i++) {
      mill.TryFeed(stock, 0);
      RunPass(mill);
    }

    ItemStack ejected = world.Drops[^1];
    Assert.Equal(plate.Code, ejected.Collectible.Code);
    // Must stay hot enough to work immediately.
    Assert.True(
      ejected.Collectible.GetTemperature(world.World, ejected) > 500f,
      "a piece claimed straight off the rolls must still be hot"
    );
  }

  [Fact]
  public void A_stage_naming_no_output_ejects_the_stock_it_rolled() {
    // Every shipped stage is like this: the piece leaves as stock, to be cropped at the shear.
    var (world, mill, _) = Fitted();
    ItemStack stock = Piece(world);
    stock.Collectible.SetTemperature(world.World, stock, 1100f);

    Assert.True(mill.TryFeed(stock, 0).Accepted);
    Assert.True(RunPass(mill));

    Assert.Same(stock, world.Drops[^1]);
  }

  [Fact]
  public void An_output_code_naming_no_item_leaves_the_piece_as_stock() {
    // A dangling output code must not destroy the player's piece.
    var (world, mill, stock) = FittedWithOutput("iiex:nosuchproduct");
    world.Log.Expect(EnumLogType.Warning, "resolves to no item");

    for (int i = 0; i < WorkPiece.FeedsPerGap; i++) {
      mill.TryFeed(stock, 0);
      RunPass(mill);
    }

    Assert.Same(stock, world.Drops[^1]);
  }

  #endregion

  [Fact]
  public void A_bare_stand_cannot_roll_anything() {
    var (world, mill, _) = Mill();
    Assert.False(mill.HasRollSet);
    Assert.Equal(FeedVerdict.NoRollSet, mill.TryFeed(Piece(world), 0).Verdict);
  }

  [Fact]
  public void Fitting_a_set_hands_back_the_one_it_replaces() {
    var (world, mill, _) = Fitted();
    Assert.True(mill.HasRollSet);

    Assert.True(mill.TryFitRollSet(null, out ItemStack? previous));
    Assert.NotNull(previous);
    Assert.False(mill.HasRollSet);
  }

  [Fact]
  public void The_tooling_cannot_be_swapped_mid_pass() {
    var (_, mill, stock) = Fitted();
    mill.TryFeed(stock, gapIndex: 0);
    Assert.True(mill.IsRolling);

    Assert.False(mill.TryFitRollSet(null, out _));
    Assert.True(mill.HasRollSet);
  }

  [Fact]
  public void An_accepted_feed_reduces_the_piece_and_sends_it_through() {
    var (world, mill, stock) = Fitted();

    // Nothing is committed on the way in: the gauge moves only once the piece has been through.
    Assert.True(mill.TryFeed(stock, gapIndex: 0).Accepted);
    Assert.True(mill.IsRolling);
    Assert.Equal(2f, WorkPiece.FromStack(stock)!.Thickness, 3);

    // The first trip lands the half-step of the 1.5 gap; the second lands the gap.
    Assert.True(RunPass(mill));
    WorkPiece once = WorkPiece.FromStack(world.Drops[0])!;
    Assert.Equal(1.75f, once.Thickness, 3);
    Assert.Equal(1.5f, once.Gap, 3);

    Assert.True(mill.TryFeed(world.Drops[0], gapIndex: 0).Accepted);
    Assert.True(RunPass(mill));
    WorkPiece landed = WorkPiece.FromStack(world.Drops[^1])!;
    Assert.Equal(1.5f, landed.Thickness, 3);
    Assert.Equal(0f, landed.Gap, 3);
  }

  [Fact]
  public void A_refused_feed_leaves_the_piece_and_the_mill_alone() {
    var (world, mill, stock) = Fitted();

    // The narrowest gap's half-draft is far beyond delta_max for this bar.
    Assert.Equal(
      FeedVerdict.WontBite,
      mill.TryFeed(stock, gapIndex: 3).Verdict
    );

    Assert.False(mill.IsRolling);
    Assert.Empty(world.Drops);
    Assert.Equal(2f, WorkPiece.FromStack(stock)!.Thickness, 3); // unchanged
  }

  [Fact]
  public void Cold_stock_is_taken_at_the_deck() {
    var (_, mill, stock) = Fitted();
    stock.Collectible.SetTemperature(mill.Api.World, stock, 400f);

    Assert.Equal(FeedVerdict.Ok, mill.TryFeed(stock, 0).Verdict);
    Assert.True(mill.IsRolling);
  }

  [Fact]
  public void A_gap_costs_two_trips_through_the_mill() {
    // One pass, carry back, pass again: the piece reaches the gap on the second.
    var (world, mill, stock) = Fitted();

    mill.TryFeed(stock, gapIndex: 0);
    RunPass(mill);
    Assert.Equal(1.75f, WorkPiece.FromStack(stock)!.Thickness, 3); // half way

    mill.TryFeed(stock, gapIndex: 0);
    RunPass(mill);
    Assert.Equal(1.5f, WorkPiece.FromStack(stock)!.Thickness, 3); // and there
  }

  [Fact]
  public void Raise_frees_a_stalled_piece_whole() {
    // An interrupted pass commits nothing; the gap is redone from the top.
    var (world, mill, stock) = Fitted();
    mill.TryFeed(stock, gapIndex: 0);
    mill.AdvancePass(1f, speed: 0f); // drive stopped
    Assert.True(mill.IsStalled);
    float heat = stock.Collectible.GetTemperature(world.World, stock);

    Assert.True(mill.TryRaiseToTop(out ItemStack? freed));

    Assert.Same(stock, freed);
    Assert.False(mill.IsRolling);
    Assert.False(mill.IsStalled);
    WorkPiece back = WorkPiece.FromStack(freed)!;
    Assert.Equal(2f, back.Thickness, 3);
    Assert.Equal(0f, back.Gap);
    Assert.Equal(
      heat,
      freed!.Collectible.GetTemperature(world.World, freed),
      1
    );
  }

  // Fails when the raise hands the stock item back as it stands: a rod admitted and stalled in its first pass
  // comes out as the item it entered as.
  [Fact]
  public void Raise_frees_an_unrolled_rod_as_the_item_it_entered_as() {
    var (world, mill, _) = Fitted();
    Item rod = world.RegisterItem("game:rod-iron");
    var piece = new ItemStack(world.RegisterItem("iiex:stock-pile2"));
    WorkPiece.Fresh(Stock.Pile2).ToStack(piece);
    piece.Collectible.SetTemperature(world.World, piece, 1100f);
    Assert.True(mill.BeginPass(0.1f, 2f, 20f, 1100f, 3.7f, piece));
    mill.AdvancePass(1f, speed: 0f);
    Assert.True(mill.IsStalled);

    Assert.True(mill.TryRaiseToTop(out ItemStack? freed));

    Assert.Same(rod, freed!.Collectible);
    Assert.Equal(
      1100f,
      freed.Collectible.GetTemperature(world.World, freed),
      1
    );
  }

  // Fails when EjectPiece drops the stock item as it stands (drop the Release call): a rod jammed in its first pass
  // and thrown out by the mill breaking lies as the item it entered as.
  [Fact]
  public void Breaking_the_mill_drops_an_unrolled_rod_as_the_item_it_entered_as() {
    var (world, mill, _) = Fitted();
    Item rod = world.RegisterItem("game:rod-iron");
    var piece = new ItemStack(world.RegisterItem("iiex:stock-pile2"));
    WorkPiece.Fresh(Stock.Pile2).ToStack(piece);
    piece.Collectible.SetTemperature(world.World, piece, 1100f);
    Assert.True(mill.BeginPass(0.1f, 2f, 20f, 1100f, 3.7f, piece));
    mill.AdvancePass(1f, speed: 0f);
    Assert.True(mill.IsStalled);

    mill.OnBlockBroken();

    Assert.Same(rod, world.Drops[0].Collectible);
  }

  [Fact]
  public void Raise_is_refused_while_the_bite_turns() {
    var (_, mill, stock) = Fitted();
    mill.TryFeed(stock, gapIndex: 0);
    mill.AdvancePass(0.25f, speed: 2f);
    Assert.False(mill.IsStalled);

    Assert.False(mill.TryRaiseToTop(out ItemStack? freed));

    Assert.Null(freed);
    Assert.True(mill.IsRolling);
    Assert.False(mill.RollsRaised);
  }

  [Fact]
  public void Raise_on_an_idle_mill_frees_nothing_and_lifts_the_roll() {
    var (_, mill, _) = Fitted();

    Assert.True(mill.TryRaiseToTop(out ItemStack? freed));

    Assert.Null(freed);
    Assert.True(mill.RollsRaised);
  }

  [Fact]
  public void Raise_without_a_roll_set_is_refused() {
    var (_, mill, _) = Mill();

    Assert.False(mill.TryRaiseToTop(out _));
    Assert.False(mill.RollsRaised);
  }

  [Fact]
  public void A_raised_mill_takes_no_feed() {
    var (_, mill, stock) = Fitted();
    mill.TryRaiseToTop(out _);

    FeedDecision decision = mill.TryFeed(stock, gapIndex: 0);

    Assert.Equal(FeedVerdict.Raised, decision.Verdict);
    Assert.False(mill.IsRolling);
    Assert.Equal(2f, WorkPiece.FromStack(stock)!.Thickness, 3);
  }

  [Fact]
  public void Fitting_a_roll_set_clears_the_raise() {
    var (_, mill, _) = Fitted();
    mill.TryRaiseToTop(out _);
    Assert.True(mill.RollsRaised);

    Assert.True(mill.TryFitRollSet(null, out _));

    Assert.False(mill.RollsRaised);
  }

  #endregion
}
