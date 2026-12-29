using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Machines;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Stock;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The rolling mill as a machine station: membership and pass clock as hosted
/// behaviours, roll set and piece as inventory slots.</summary>
public class RollingMillStationTests {
  private static (
    TestWorld World,
    BlockEntityRollingMill Mill,
    BlockPos Pos
  ) Mill(bool initialize = true) {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));

    Block block = TestBlocks.Configure(
      new BlockRollingMill(),
      "iiex:forming-rollingmill-n",
      1,
      ("type", "rollingmill"),
      ("orientation", "n")
    );
    var pos = new BlockPos(0, 1, 0);
    var mill = new BlockEntityRollingMill();
    world.Place(pos, block, mill);
    if (initialize)
      world.Initialize(mill);
    else
      world.Attach(mill);
    return (world, mill, pos);
  }

  #region Membership is a behaviour, not a base class

  [Fact]
  public void The_mill_joins_the_mpshaft_run_through_a_hosted_membership() {
    (TestWorld world, BlockEntityRollingMill mill, BlockPos pos) = Mill();

    // The mill is not a BlockEntityNetworkNode; only the hosted behaviour registers it.
    Assert.IsNotAssignableFrom<BlockEntityNetworkNode>(mill);
    Assert.Single(mill.Behaviors.OfType<BEBehaviorNetworkMember>());

    Assert.NotNull(world.NetworkAt(pos));
    Assert.Equal("mpshaft", world.NetworkAt(pos)!.NetworkType);
    Assert.NotNull(mill.NetworkSystem);
  }

  [Fact]
  public void Breaking_the_mill_drops_its_cell_out_of_the_graph() {
    (TestWorld world, BlockEntityRollingMill mill, BlockPos pos) = Mill();
    Assert.NotNull(world.NetworkAt(pos));

    mill.OnBlockRemoved();

    Assert.Null(world.NetworkAt(pos));
  }

  #endregion

  #region The two stacks are inventory slots

  [Fact]
  public void The_station_offers_a_roll_set_slot_and_a_piece_slot() {
    (_, BlockEntityRollingMill mill, _) = Mill();

    Assert.Equal(2, mill.Inventory.Count);
    Assert.IsType<ItemSlotMachineInput>(
      mill.Inventory[BlockEntityRollingMill.RollSetSlot]
    );
    Assert.IsType<ItemSlotMachineInput>(
      mill.Inventory[BlockEntityRollingMill.PieceSlot]
    );
  }

  [Fact]
  public void The_roll_set_slot_refuses_a_stack_that_is_not_a_roll_set() {
    (TestWorld world, BlockEntityRollingMill mill, _) = Mill();
    Item bloom = world.RegisterItem("iiex:stock-bloom");

    ItemSlot source = new DummySlot(new ItemStack(bloom));

    Assert.False(
      mill.Inventory[BlockEntityRollingMill.RollSetSlot].CanHold(source)
    );
  }

  [Fact]
  public void A_fitted_set_and_a_piece_under_the_rolls_land_in_their_slots() {
    (TestWorld world, BlockEntityRollingMill mill, _) = Mill();
    ItemStack set = RollSetStack(world);
    Item bloom = world.RegisterItem("iiex:stock-bloom");
    var piece = new ItemStack(bloom);

    Assert.True(mill.TryFitRollSet(set, out _));
    Assert.True(
      mill.BeginPass(
        draft: 0.25f,
        width: 3f,
        length: 40f,
        tempC: 1100f,
        rollRadius: 3.7f,
        piece: piece
      )
    );

    Assert.Same(
      set,
      mill.Inventory[BlockEntityRollingMill.RollSetSlot].Itemstack
    );
    Assert.Same(
      piece,
      mill.Inventory[BlockEntityRollingMill.PieceSlot].Itemstack
    );
  }

  #endregion

  #region A piece the deck refuses

  /// <summary>Right-clicks the input deck of a mill fitted with a set of <paramref name="family"/> and
  /// <paramref name="barrelWidth"/> that takes <paramref name="form"/> to one stage at
  /// <paramref name="stageThickness"/>, holding <paramref name="piece"/> at <paramref name="tempC"/>.</summary>
  private static (BlockEntityRollingMill Mill, TestPlayer Player) Offer(
    string family,
    float barrelWidth,
    StockForm form,
    float stageThickness,
    WorkPiece piece,
    float tempC,
    int benchStrokes = 0
  ) {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    Block block = TestBlocks.Configure(
      new BlockRollingMill(),
      "iiex:forming-rollingmill-n",
      1,
      ("type", "rollingmill"),
      ("orientation", "n")
    );
    ((BlockRollingMill)block).SetNetworkTypeForTest("rollingmill");
    ((BlockRollingMill)block).ApplyOrientationForTest("n");
    var pos = new BlockPos(0, 0, 0);
    var mill = new BlockEntityRollingMill();
    world.Place(pos, block, mill);
    world.Attach(mill);
    world.AddNode(pos, "mpshaft");
    ReflectionHelpers.SetProperty(mill, "NetworkSystem", world.Networks);

    Item set = world.RegisterItem($"iiex:rollset-{family}");
    set.Attributes = new JsonObject(
      Newtonsoft.Json.Linq.JToken.Parse(
        $$"""
        { "rollset": {
            "family": "{{family}}",
            "accepts": [ "{{form.Name}}" ],
            "barrelWidth": {{barrelWidth}},
            "rollRadius": 3.7 } }
        """
      )
    );
    mill.TryFitRollSet(new ItemStack(set), out _);
    var registry = new ExpandedLib.Catalogues.ProcessRouteRegistry();
    ExpandedLib.Catalogues.ProcessRoute.TryParse(
      new JsonObject(
        Newtonsoft.Json.Linq.JToken.Parse(
          $$"""
          { "family": "{{form.Name}}",
            "stages": [ { "thickness": {{stageThickness}}, "acceptedBy": [ "{{family}}" ] } ] }
          """
        )
      ),
      out ExpandedLib.Catalogues.ProcessRoute? route,
      out _
    );
    registry.Contribute(route!);
    ReflectionHelpers.SetProperty(mill, "Routes", registry);

    var stack = new ItemStack(world.RegisterItem($"iiex:stock-{form.Name}"));
    piece.ToStack(stack);
    if (benchStrokes > 0)
      stack.Attributes.SetInt(
        BlockEntityFastenerBench.StrokesDoneKey,
        benchStrokes
      );
    stack.Collectible.SetTemperature(world.World, stack, tempC);
    var player = TestPlayer.Create(world);
    player.Hold(stack);
    BenchDies.Register(world);

    ((IFillerInteractionTarget)block).OnFillerInteractStart(
      world.World,
      player.Player,
      new BlockSelection {
        Position = pos,
        SelectionBoxId =
          mill.FeedSide == "north"
            ? BlockRollingMill.DeckNorthControl
            : BlockRollingMill.DeckSouthControl,
      },
      mill.InputDeck
    );
    return (mill, player);
  }

  private static void AssertTold(TestPlayer player, string key) =>
    player
      .ServerPlayer!.Received()
      .SendIngameError(key, Arg.Any<string>(), Arg.Any<object[]>());

  // Fails when the mill takes a square the heading machine began (mutant: the RefusePartWorked call dropped from
  // Feed).
  [Fact]
  public void A_part_worked_square_is_left_in_the_hand() {
    (BlockEntityRollingMill mill, TestPlayer player) = Offer(
      "grooved",
      16f,
      Stock.SmallSquare,
      0.25f,
      WorkPiece.Fresh(Stock.SmallSquare),
      1100f,
      benchStrokes: 2
    );

    Assert.False(mill.IsRolling);
    Assert.Equal(1, player.ActiveSlot.Itemstack!.StackSize);
    player.ServerPlayer!.Received(1).SendIngameError("iiex-partworked-riveter");
  }

  // Fails when the info block promises a pass for a square the heading machine began (mutant: the PartWorkedBench
  // condition dropped from AppendNextPass). The unmarked square is the control.
  [Fact]
  public void A_part_worked_square_is_promised_no_pass() {
    var (world, mill, _, _) = RollingMillGapTests.FittedMill(
      "grooved",
      "grooved"
    );
    BenchDies.Register(world);
    var player = TestPlayer.Create(world);
    ItemStack square = RollingMillGapTests.HotPiece(
      world,
      Stock.SmallSquare,
      Stock.SmallSquare.BaseThickness
    );
    player.Hold(square);
    string side = Lang.Get(
      "iiex:rollingmill-info-side",
      Lang.Get($"iiex:rollingmill-side-{mill.FeedSide}")
    );
    var whole = new System.Text.StringBuilder();
    mill.GetBlockInfo(player.Player, whole);

    square.Attributes.SetInt(BlockEntityFastenerBench.StrokesDoneKey, 2);
    var begun = new System.Text.StringBuilder();
    mill.GetBlockInfo(player.Player, begun);

    Assert.Contains(side, whole.ToString());
    Assert.DoesNotContain(side, begun.ToString());
  }

  [Fact]
  public void A_cold_unwelded_pile_sends_wontweld() {
    (BlockEntityRollingMill mill, TestPlayer player) = Offer(
      "grooved",
      16f,
      Stock.Pile4,
      1.5f,
      WorkPiece.Fresh(Stock.Pile4),
      400f
    );

    Assert.False(mill.IsRolling);
    AssertTold(player, "iiex-rollingmill-wontweld");
  }

  [Fact]
  public void A_too_wide_piece_sends_toowide() {
    // The 2 wide pile on a barrel of 1.5, hot, with a rung under the click: only the width fails.
    (BlockEntityRollingMill mill, TestPlayer player) = Offer(
      "grooved",
      1.5f,
      Stock.Pile4,
      1.5f,
      WorkPiece.Fresh(Stock.Pile4) with {
        Welded = true,
      },
      1100f
    );

    Assert.False(mill.IsRolling);
    AssertTold(player, "iiex-rollingmill-toowide");
  }

  [Fact]
  public void A_too_wide_piece_is_told_so_at_a_screw_gap_no_route_rung_matches() {
    // The wide set rests at 2.0 and the bloom's only rung is 1.5: the width is the objection, not the gap.
    (BlockEntityRollingMill mill, TestPlayer player) = Offer(
      "flatwide",
      1.5f,
      Stock.Bloom,
      1.5f,
      WorkPiece.Fresh(Stock.Bloom),
      1100f
    );

    Assert.False(mill.IsRolling);
    AssertTold(player, "iiex-rollingmill-toowide");
  }

  #endregion

  #region Feedstock is admitted at the deck

  [Fact]
  public void A_vanilla_rod_offered_at_the_deck_enters_as_our_stock() {
    // The rod stays vanilla's; conversion happens at the deck, not by minting a second item.
    (TestWorld world, BlockEntityRollingMill mill, _) = Mill();
    Item rod = world.RegisterItem("game:rod-iron");
    RegisterStockPile2(world);

    ItemStack? admitted = mill.Admit(new ItemStack(rod));

    Assert.Equal("iiex:stock-pile2", admitted?.Collectible?.Code?.ToString());
    Assert.Equal("pile2", WorkPiece.FromStack(admitted)?.Form.Name);
  }

  [Fact]
  public void A_piece_already_being_rolled_is_returned_untouched() {
    // Admission is idempotent: both the deck mapping and the feed call it.
    (TestWorld world, BlockEntityRollingMill mill, _) = Mill();
    world.RegisterItem("game:rod-iron");
    RegisterStockPile2(world);

    var piece = new ItemStack(
      world.GetItem(new AssetLocation("iiex:stock-pile2"))!
    );
    Assert.Same(piece, mill.Admit(piece));
  }

  [Fact]
  public void Anything_the_mill_does_not_admit_is_offered_to_the_rolls_as_it_is() {
    // The refusal stays the feed's, not admission's.
    (TestWorld world, BlockEntityRollingMill mill, _) = Mill();
    Item plate = world.RegisterItem("game:metalplate-iron");

    var offered = new ItemStack(plate);
    Assert.Same(offered, mill.Admit(offered));
  }

  /// <summary>The stock item a rod enters as, carrying the <c>stockForm</c> attribute the shipped
  /// itemtype declares.</summary>
  private static Item RegisterStockPile2(TestWorld world) {
    Item stock = world.RegisterItem("iiex:stock-pile2");
    stock.Attributes = new JsonObject(
      Newtonsoft.Json.Linq.JToken.Parse("""{ "stockForm": "pile2" }""")
    );
    return stock;
  }

  #endregion

  private static int _setCounter;

  /// <summary>A stack carrying a parseable roll-set spec.</summary>
  private static ItemStack RollSetStack(TestWorld world) {
    Item set = world.RegisterItem($"iiex:rollset-flat{++_setCounter}");
    set.Attributes = new JsonObject(
      Newtonsoft.Json.Linq.JToken.Parse(
        """
        { "rollset": {
            "family": "flat",
            "accepts": [ "bloom" ],
            "gaps": [ 2.0, 1.0 ],
            "outputs": [ { "gap": 1.0, "code": "iiex:rolledplate-iron" } ],
            "barrelWidth": 6.0,
            "rollRadius": 3.7 } }
        """
      )
    );
    return new ItemStack(set);
  }
}
