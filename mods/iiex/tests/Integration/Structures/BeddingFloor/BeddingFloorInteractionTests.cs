using System.Linq;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Clicks and breaks on the bedding floor, through the principal and through its fillers at
/// every facing.</summary>
public class BeddingFloorInteractionTests {
  private const int Load = 20;

  public static TheoryData<string, int, int> EveryCell() {
    var data = new TheoryData<string, int, int>();
    foreach (string side in BeddingFloorRig.Sides)
      foreach ((int cx, int cz) in BeddingFloorRig.Cells())
        data.Add(side, cx, cz);
    return data;
  }

  #region Router

  // Fails when a cell's bed box does not reach the bed, at any facing: the router is not keyed on "bed",
  // or a filler row lacks the control, or the angle is applied twice.
  [Theory]
  [MemberData(nameof(EveryCell))]
  public void The_bed_box_of_every_cell_lays_at_every_facing(
    string side,
    int cx,
    int cz
  ) {
    var rig = new BeddingFloorRig(side);
    BeddingFloorRig.Hands hands = rig.Player(
      rig.Ore,
      Load,
      ctrl: true,
      shift: true
    );

    bool handled = rig.Click(cx, cz, hands.Player);

    Assert.True(handled);
    Assert.Equal(Load, rig.Be.Bed.Ore);
    Assert.True(hands.Held.Empty);
  }

  // Fails when a body click (a wall or floor box, or none) lays: the router answers the body.
  [Theory]
  [InlineData(null)]
  [InlineData("wall")]
  public void A_click_off_the_bed_box_lays_nothing(string? boxId) {
    var rig = new BeddingFloorRig();
    BeddingFloorRig.Hands hands = rig.Player(rig.Ore, Load, shift: true);

    bool handled = rig.Click(1, 1, hands.Player, boxId);

    Assert.False(handled);
    Assert.True(rig.Be.Bed.IsEmpty);
    Assert.Equal(Load, hands.Held.StackSize);
  }

  // Fails when the bed control answers before the last stage is built.
  [Fact]
  public void The_bed_box_is_hidden_until_the_side_walls_are_built() {
    var rig = new BeddingFloorRig(stage: 0);
    BeddingFloorRig.Hands hands = rig.Player(rig.Ore, Load, shift: true);

    rig.Click(0, 0, hands.Player);

    Assert.True(rig.Be.Bed.IsEmpty);
  }

  // Fails when a Shift click with an empty hand sends an error or lays anything (mutant: the empty-slot check removed).
  [Fact]
  public void A_Shift_click_with_an_empty_hand_is_silent() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 20);
    BeddingFloorRig.Hands hands = rig.Player(null, shift: true);

    rig.Click(0, 0, hands.Player);

    Assert.Empty(hands.Errors);
    Assert.Equal(20, rig.Be.Bed.Ore);
  }

  // Fails when a Shift click lays the whole stack, or Ctrl + Shift lays one.
  [Theory]
  [InlineData(false, 1)]
  [InlineData(true, Load)]
  public void A_Shift_click_lays_one_item_and_Ctrl_the_stack(
    bool ctrl,
    int laid
  ) {
    var rig = new BeddingFloorRig();
    BeddingFloorRig.Hands hands = rig.Player(
      rig.Ore,
      Load,
      ctrl: ctrl,
      shift: true
    );

    rig.Click(0, 0, hands.Player);

    Assert.Equal(laid, rig.Be.Bed.Ore);
  }

  // Fails when a plain right-click takes more or fewer than one item off the top layer, or Ctrl takes less than the stack.
  [Theory]
  [InlineData(false, 1, 29)]
  [InlineData(true, 30, 0)]
  public void A_right_click_takes_one_item_and_Ctrl_the_stack(
    bool ctrl,
    int taken,
    int left
  ) {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 30);
    BeddingFloorRig.Hands hands = rig.Player(null, ctrl: ctrl);

    bool handled = rig.Click(1, 1, hands.Player);

    Assert.True(handled);
    Assert.Equal(taken, Assert.Single(hands.Offered).StackSize);
    Assert.Equal(left, rig.Be.Bed.Ore);
  }

  // Fails when the verb follows the hand: a held stack on a plain right-click lays instead of taking, so a held
  // button takes once and then puts back.
  [Fact]
  public void A_held_right_click_keeps_taking_whatever_is_in_hand() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 30);
    BeddingFloorRig.Hands hands = rig.Player(rig.Ore, 5);

    for (int i = 0; i < 3; i++)
      rig.Click(1, 1, hands.Player);

    Assert.Equal(27, rig.Be.Bed.Ore);
    Assert.Equal(3, hands.Offered.Count);
    Assert.Equal(5, hands.Held.StackSize);
  }

  // Fails when a bedding floor lets a held block be placed on a Shift click instead of laid.
  [Fact]
  public void The_bed_takes_a_Shift_click_before_a_block_is_placed() {
    var rig = new BeddingFloorRig();

    rig.Block.OnLoaded(rig.World.Api);

    Assert.True(rig.Block.PlacedPriorityInteract);
  }

  // Fails when a finished floor's construction swallows an item the bed has no use for, on the bed box or off it.
  [Theory]
  [InlineData("wall")]
  [InlineData(BlockBeddingFloor.BedControl)]
  public void A_finished_floor_leaves_an_idle_item_to_the_item(string boxId) {
    var rig = new BeddingFloorRig();
    var interact = new BlockBehaviorBlockEntityInteract(rig.Block);
    rig.Block.BlockBehaviors = [interact];
    rig.Block.CollectibleBehaviors = [.. rig.Block.BlockBehaviors];
    rig.World.World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(true);
    BeddingFloorRig.Hands hands = rig.Player(rig.Ore, Load);

    bool handled = rig.Click(0, 0, hands.Player, boxId);

    Assert.False(handled);
    Assert.Equal(Load, hands.Held.StackSize);
  }

  // Fails when a Shift click with a block the bed takes nothing of goes to the block's placement without a line.
  [Fact]
  public void A_Shift_click_with_a_block_on_the_bed_is_refused() {
    var rig = new BeddingFloorRig();
    Block granite = TestBlocks.Configure(new Block(), "game:rock-granite", 160);
    BeddingFloorRig.Hands hands = rig.Player(null, shift: true);
    hands.Held.Itemstack = new ItemStack(granite);

    bool handled = rig.Click(0, 0, hands.Player);

    Assert.True(handled);
    Assert.Equal(
      "iiex-beddingfloor-takes-empty",
      Assert.Single(hands.Errors).Code
    );
  }

  // Fails when a stack the player cannot hold is lost instead of spilled at the bed.
  [Fact]
  public void A_take_back_the_player_cannot_hold_is_spilled() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 30);
    BeddingFloorRig.Hands hands = rig.Player(null);
    hands
      .Player.InventoryManager.TryGiveItemstack(Arg.Any<ItemStack>())
      .Returns(false);

    rig.Click(1, 1, hands.Player);

    Assert.Equal(1, Assert.Single(rig.World.Drops).StackSize);
  }

  // Fails when an empty hand on an empty bed is not consumed, so the click falls to the world.
  [Fact]
  public void An_empty_hand_on_an_empty_bed_does_nothing() {
    var rig = new BeddingFloorRig();
    BeddingFloorRig.Hands hands = rig.Player(null);

    Assert.True(rig.Click(0, 0, hands.Player));

    Assert.Empty(hands.Offered);
  }

  // Fails when a plain click on a bed with nothing to take back swallows the item in hand.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void An_item_on_an_empty_bed_keeps_its_own_use(bool client) {
    var rig = new BeddingFloorRig(client: client);
    BeddingFloorRig.Hands hands = rig.Player(rig.Ore, 5);

    Assert.False(rig.Click(0, 0, hands.Player));
  }

  // Fails when a right-click with a shovel on a laid bed gets the takes list, not the hint to hold left-click.
  [Fact]
  public void A_shovel_right_click_on_a_laid_bed_says_to_hold_left_click() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 100);
    BeddingFloorRig.Hands hands = rig.Player(rig.Shovel);

    rig.Click(0, 0, hands.Player);

    (string code, object[] args) = Assert.Single(hands.Errors);
    Assert.Equal("iiex-beddingfloor-shovel", code);
    Assert.Empty(args);
  }

  private static ItemStack Box(BeddingFloorRig rig) =>
    new(rig.World.RegisterItem("iiex:chargingbox"));

  // Fails when the box digs the whole cut and drops the rest (mutant: DigIntoBox digs BeddingBed.Dig() unlimited), or
  // the box takes more than its measure.
  [Fact]
  public void A_charging_box_on_a_burden_bed_takes_only_what_fits_and_nothing_drops() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 240);
    rig.Lay(rig.Lime, 60);
    BeddingFloorRig.Hands hands = rig.Player(null);
    ItemStack box = Box(rig);
    hands.Held.Itemstack = box;

    rig.Click(0, 0, hands.Player);

    Assert.Empty(hands.Errors);
    ItemStack load = ItemChargingBox.LoadOf(rig.World.World, box)!;
    Assert.Equal(12, load.StackSize);
    Assert.Empty(rig.World.Drops);
    Assert.Empty(rig.World.Spawns);
    Assert.Equal(rig.Be.Bed.BurdenAtCut - 12, rig.Be.Bed.Left);
  }

  // Fails when a part-full box of the same material is refused or filled past its measure (mutant: RoomFor ignores
  // the load), and when the top-up drops what it did not take.
  [Fact]
  public void A_part_full_box_tops_up_from_another_cut_of_the_same_bed() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 240);
    rig.Lay(rig.Lime, 60);
    BeddingFloorRig.Hands hands = rig.Player(null);
    ItemStack box = Box(rig);
    ItemStack five = BeddingBed.MakeBurden(rig.Burden, 5, 240, 60);
    ItemChargingBox.Fill(rig.World.World, box, new DummySlot(five), out _);
    hands.Held.Itemstack = box;

    rig.Click(0, 0, hands.Player);

    Assert.Empty(hands.Errors);
    Assert.Equal(12, ItemChargingBox.LoadOf(rig.World.World, box)!.StackSize);
    Assert.Equal(rig.Be.Bed.BurdenAtCut - 7, rig.Be.Bed.Left);
    Assert.Empty(rig.World.Spawns);
  }

  // Fails when a box holding coke takes burden (mutant: the material test dropped) or the refusal does not name
  // what the box holds, or the bed is dug on a refusal.
  [Fact]
  public void A_box_of_another_material_is_refused_by_name_and_the_bed_is_not_dug() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 240);
    rig.Lay(rig.Lime, 60);
    BeddingFloorRig.Hands hands = rig.Player(null);
    ItemStack box = Box(rig);
    Item coke = rig.World.RegisterItem("game:coke");
    ItemChargingBox.Fill(
      rig.World.World,
      box,
      new DummySlot(new ItemStack(coke, 4)),
      out _
    );
    hands.Held.Itemstack = box;

    rig.Click(0, 0, hands.Player);

    (string code, object[] args) = Assert.Single(hands.Errors);
    Assert.Equal("iiex-chargingbox-othermaterial", code);
    Assert.Equal(
      ItemChargingBox.LoadOf(rig.World.World, box)!.GetName(),
      args[0]
    );
    Assert.Equal(4, ItemChargingBox.LoadOf(rig.World.World, box)!.StackSize);
    Assert.False(rig.Be.Bed.IsCut);
  }

  // Fails when burden of a different grade band joins the box (mutant: SameGrade true for any two burden stacks).
  [Fact]
  public void A_box_of_burden_in_another_grade_band_is_refused() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 240);
    rig.Lay(rig.Lime, 60);
    BeddingFloorRig.Hands hands = rig.Player(null);
    ItemStack box = Box(rig);
    ItemStack lean = BeddingBed.MakeBurden(rig.Burden, 5, 290, 10);
    ItemChargingBox.Fill(rig.World.World, box, new DummySlot(lean), out _);
    hands.Held.Itemstack = box;

    rig.Click(0, 0, hands.Player);

    Assert.Equal(
      "iiex-chargingbox-othermaterial",
      Assert.Single(hands.Errors).Code
    );
    Assert.Equal(5, ItemChargingBox.LoadOf(rig.World.World, box)!.StackSize);
    Assert.False(rig.Be.Bed.IsCut);
  }

  // Fails when a kiln bed fills a charging box.
  [Fact]
  public void A_charging_box_on_a_kiln_bed_is_refused() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 100);
    rig.Lay(rig.World.RegisterItem("game:ore-bituminouscoal"), 5);
    BeddingFloorRig.Hands hands = rig.Player(null);
    ItemStack box = Box(rig);
    hands.Held.Itemstack = box;

    rig.Click(0, 0, hands.Player);

    Assert.Equal("iiex-beddingfloor-boxkiln", Assert.Single(hands.Errors).Code);
    Assert.Null(ItemChargingBox.LoadOf(rig.World.World, box));
    Assert.Empty(rig.World.Drops);
  }

  // Fails when a full box digs another cut into itself.
  [Fact]
  public void A_full_charging_box_is_refused() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 240);
    rig.Lay(rig.Lime, 60);
    BeddingFloorRig.Hands hands = rig.Player(null);
    ItemStack box = Box(rig);
    hands.Held.Itemstack = box;
    rig.Click(0, 0, hands.Player);
    rig.World.Drops.Clear();
    hands.Errors.Clear();

    rig.Click(0, 0, hands.Player);

    Assert.Equal("iiex-chargingbox-full", Assert.Single(hands.Errors).Code);
    Assert.Empty(rig.World.Drops);
  }

  // Fails when a cut bed refuses with the full code or lays.
  [Fact]
  public void A_cut_bed_refuses_with_its_own_code() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 240);
    rig.Be.TryDig(new Vec3d(0, 0, 0));
    BeddingFloorRig.Hands hands = rig.Player(rig.Lime, 5, shift: true);

    rig.Click(0, 0, hands.Player);

    Assert.Equal("iiex-beddingfloor-cut", Assert.Single(hands.Errors).Code);
    Assert.Equal(5, hands.Held.StackSize);
  }

  // Fails when a full bed refuses with the cut code or lays.
  [Fact]
  public void A_full_bed_refuses_with_its_own_code() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, BeddingBed.Capacity);
    BeddingFloorRig.Hands hands = rig.Player(rig.Lime, 5, shift: true);

    rig.Click(0, 0, hands.Player);

    Assert.Equal("iiex-beddingfloor-full", Assert.Single(hands.Errors).Code);
    Assert.Equal(5, hands.Held.StackSize);
  }

  // Fails when the client mutates the bed: the server owns every change and the click is still consumed.
  [Fact]
  public void The_client_consumes_the_click_and_lays_nothing() {
    var rig = new BeddingFloorRig(client: true);
    BeddingFloorRig.Hands hands = rig.Player(rig.Ore, Load, shift: true);

    bool handled = rig.Click(0, 0, hands.Player);

    Assert.True(handled);
    Assert.True(rig.Be.Bed.IsEmpty);
    Assert.Equal(Load, hands.Held.StackSize);
  }

  private static IClientPlayer ClientOf(BeddingFloorRig.Hands hands) {
    EntityPlayer entity = hands.Player.Entity;
    IPlayerInventoryManager inventory = hands.Player.InventoryManager;
    var client = Substitute.For<IClientPlayer>();
    client.Entity.Returns(entity);
    client.InventoryManager.Returns(inventory);
    return client;
  }

  private static void AssertPlayedFor(
    BeddingFloorRig rig,
    IPlayer player,
    int times
  ) =>
    HandSounds.AssertSounded(rig.World.World, IiexSounds.Gravel, player, times);

  // Fails when a lay plays its sound to everyone, the laying player included (the dual-call player dropped), or no
  // sound at all.
  [Fact]
  public void A_lay_plays_gravel_for_the_others_with_the_player_passed() {
    var rig = new BeddingFloorRig();
    BeddingFloorRig.Hands hands = rig.Player(rig.Ore, Load, shift: true);

    rig.Click(0, 0, hands.Player);

    AssertPlayedFor(rig, hands.Player, 1);
  }

  // Fails when a take plays no sound, or one without the taking player.
  [Fact]
  public void A_take_plays_gravel_with_the_player_passed() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 30);
    BeddingFloorRig.Hands hands = rig.Player(null);

    rig.Click(0, 0, hands.Player);

    AssertPlayedFor(rig, hands.Player, 1);
  }

  // Fails when a refused lay (a full bed) plays the sound of a lay.
  [Fact]
  public void A_refused_lay_is_silent() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, BeddingBed.Capacity);
    BeddingFloorRig.Hands hands = rig.Player(rig.Lime, 5, shift: true);

    rig.Click(0, 0, hands.Player);

    AssertPlayedFor(rig, hands.Player, 0);
  }

  // Fails when a digging into a box is silent or swings no hand.
  [Fact]
  public void A_cut_dug_into_a_box_plays_a_sound_with_the_player_passed() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 240);
    BeddingFloorRig.Hands hands = rig.Player(null);
    hands.Held.Itemstack = Box(rig);

    rig.Click(0, 0, hands.Player);

    HandSounds.AssertSounded(rig.World.World, null, hands.Player, 1);
  }

  // Fails when the client swings no hand for a click the server will take, or swings for one it will refuse.
  [Theory]
  [InlineData(true, 1)]
  [InlineData(false, 0)]
  public void The_client_swings_the_hand_for_a_lay_the_bed_takes(
    bool bedding,
    int swings
  ) {
    var rig = new BeddingFloorRig(client: true);
    BeddingFloorRig.Hands hands = rig.Player(
      bedding ? rig.Ore : rig.Pickaxe,
      Load,
      shift: true
    );
    IClientPlayer client = ClientOf(hands);

    rig.Click(0, 0, client);

    client
      .Received(swings)
      .TriggerFpAnimation(EnumHandInteract.HeldItemInteract);
    AssertPlayedFor(rig, client, swings);
  }

  // Fails when the client swings for a take on an empty bed.
  [Fact]
  public void The_client_does_not_swing_for_a_take_from_an_empty_bed() {
    var rig = new BeddingFloorRig(client: true);
    BeddingFloorRig.Hands hands = rig.Player(null);
    IClientPlayer client = ClientOf(hands);

    rig.Click(0, 0, client);

    client.Received(0).TriggerFpAnimation(EnumHandInteract.HeldItemInteract);
  }

  // Fails when the client swings for a shovel on a laid bed, which the server answers with the hint only.
  [Fact]
  public void The_client_does_not_swing_for_a_shovel_right_click() {
    var rig = new BeddingFloorRig(client: true);
    rig.Lay(rig.Ore, 100);
    BeddingFloorRig.Hands hands = rig.Player(rig.Shovel);
    IClientPlayer client = ClientOf(hands);

    rig.Click(0, 0, client);

    client.Received(0).TriggerFpAnimation(EnumHandInteract.HeldItemInteract);
  }

  #endregion

  #region Breaking

  // Fails when a shovel break on a filler cell removes the structure, loses the filler, or does not dig.
  [Theory]
  [InlineData(1, 1)]
  [InlineData(-1, -2)]
  [InlineData(0, 0)]
  public void A_shovel_digs_and_never_breaks_the_structure(int cx, int cz) {
    var rig = new BeddingFloorRig("e");
    rig.Lay(rig.Ore, 240);
    BeddingFloorRig.Hands hands = rig.Player(rig.Shovel);

    rig.Break(cx, cz, hands.Player);
    rig.Break(cx, cz, hands.Player);

    Assert.Same(rig.Block, rig.World.GetBlock(BeddingFloorRig.At));
    foreach ((int x, int z) in BeddingFloorRig.Cells())
      Assert.NotEqual(0, rig.World.GetBlock(rig.Cell(x, z)).Id);
    Assert.Equal([16, 16], rig.World.Drops.Select(d => d.StackSize));
    Assert.Equal(8, rig.Be.Bed.Left);
  }

  // Fails when a shovel on an empty bed drops anything or breaks the structure.
  [Fact]
  public void A_shovel_on_an_empty_bed_does_nothing() {
    var rig = new BeddingFloorRig();
    BeddingFloorRig.Hands hands = rig.Player(rig.Shovel);

    rig.Break(1, 1, hands.Player);

    Assert.Empty(rig.World.Drops);
    Assert.Same(rig.Block, rig.World.GetBlock(BeddingFloorRig.At));
  }

  // Fails when the dig charges the shovel twice, as a block that damages the item itself on top of the
  // engine's break charge does, or none.
  [Fact]
  public void A_dig_costs_the_shovel_one_durability() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 40);
    BeddingFloorRig.Hands hands = rig.Player(rig.Shovel);

    rig.BreakWith(0, 0, hands);

    Assert.Equal(
      99,
      hands.Held.Itemstack.Collectible.GetRemainingDurability(
        hands.Held.Itemstack
      )
    );
  }

  // Fails when a shovel struck on an empty bed is charged by the block as well as by the engine.
  [Fact]
  public void A_shovel_struck_on_an_empty_bed_pays_the_engines_one() {
    var rig = new BeddingFloorRig();
    BeddingFloorRig.Hands hands = rig.Player(rig.Shovel);

    rig.BreakWith(0, 0, hands);

    Assert.Equal(
      99,
      hands.Held.Itemstack.Collectible.GetRemainingDurability(
        hands.Held.Itemstack
      )
    );
  }

  // Fails when the client runs the dig ahead of the server: the bed is cut or the drops spawn.
  [Fact]
  public void The_client_does_not_dig() {
    var rig = new BeddingFloorRig(client: true);
    rig.Lay(rig.Ore, 40);
    BeddingFloorRig.Hands hands = rig.Player(rig.Shovel);

    rig.Break(0, 0, hands.Player);

    Assert.False(rig.Be.Bed.IsCut);
    Assert.Empty(rig.World.Drops);
    Assert.Empty(rig.World.Spawns);
  }

  // Fails when the dig ignores the struck point and drops at the block.
  [Fact]
  public void The_dig_drops_at_the_struck_point() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 240);
    var hit = new Vec3d(0.25, 0.5, 0.75);
    BlockPos struck = rig.Cell(1, 1);
    BeddingFloorRig.Hands hands = rig.Player(
      rig.Shovel,
      hit: hit,
      struck: struck
    );

    rig.Break(1, 1, hands.Player);

    Assert.Equal(struck.ToVec3d().Add(hit), Assert.Single(rig.World.Spawns).At);
  }

  // Fails when any other tool leaves the structure standing.
  [Theory]
  [InlineData(1, 1)]
  [InlineData(0, 0)]
  public void Another_tool_breaks_the_structure(int cx, int cz) {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 40);
    BeddingFloorRig.Hands hands = rig.Player(rig.Pickaxe);

    rig.Break(cx, cz, hands.Player);

    Assert.Equal(0, rig.World.GetBlock(BeddingFloorRig.At).Id);
    foreach ((int x, int z) in BeddingFloorRig.Cells())
      Assert.Equal(0, rig.World.GetBlock(rig.Cell(x, z)).Id);
    Assert.Equal(
      40,
      rig.World.Drops.Where(d => d.Collectible == rig.Ore).Sum(d => d.StackSize)
    );
  }

  // Fails when an empty hand breaks the structure down like a shovel digs.
  [Fact]
  public void An_empty_hand_breaks_the_structure() {
    var rig = new BeddingFloorRig();
    BeddingFloorRig.Hands hands = rig.Player(null);

    rig.Break(1, 1, hands.Player);

    Assert.Equal(0, rig.World.GetBlock(BeddingFloorRig.At).Id);
  }

  #endregion

  #region Mining as the game calls it

  // Fails when a cell other than the principal's takes the engine's filler countdown, 45 s over the tool's
  // speed, instead of the bed's own: the bed is then not breakable in play.
  [Theory]
  [InlineData(0, 0)]
  [InlineData(1, 1)]
  [InlineData(-1, -2)]
  [InlineData(1, -2)]
  public void Another_tool_mines_any_cell_in_the_beds_own_time(int cx, int cz) {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 40);
    BeddingFloorRig.Hands hands = rig.Player(rig.Pickaxe);

    float seconds = rig.Mine(cx, cz, hands);
    rig.BreakWith(cx, cz, hands);

    Assert.Equal(3.5f / BeddingFloorRig.PickaxeSpeed, seconds, 0.1f);
    Assert.Equal(0, rig.World.GetBlock(BeddingFloorRig.At).Id);
    foreach ((int x, int z) in BeddingFloorRig.Cells())
      Assert.Equal(0, rig.World.GetBlock(rig.Cell(x, z)).Id);
  }

  // Fails when an empty hand takes the filler's countdown on a wall or the floor.
  [Fact]
  public void An_empty_hand_mines_a_filler_cell_in_the_beds_own_time() {
    var rig = new BeddingFloorRig();
    BeddingFloorRig.Hands hands = rig.Player(null);

    float seconds = rig.Mine(1, 1, hands);

    Assert.Equal(3.5f, seconds, 0.1f);
  }

  // Fails when the shovel's progress takes the block's scale or the filler's instead of gravel's.
  [Theory]
  [InlineData(0, 0)]
  [InlineData(1, 1)]
  public void A_shovel_digs_in_the_time_of_gravel(int cx, int cz) {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 40);
    BeddingFloorRig.Hands hands = rig.Player(rig.Shovel);

    float seconds = rig.Mine(cx, cz, hands);

    Assert.Equal(
      BeddingFloorRig.GravelResistance / BeddingFloorRig.GravelSpeed,
      seconds,
      0.1f
    );
  }

  // Fails when a dig plays the bed's own hit and break sounds, the brick's or the planks', not loose ground's.
  [Fact]
  public void A_dig_sounds_like_loose_ground() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 40);
    BeddingFloorRig.Hands hands = rig.Player(rig.Shovel);

    rig.Mine(1, 1, hands);

    SoundAttributes[] heard = [.. rig.Sounds()];
    Assert.NotEmpty(heard);
    Assert.All(heard, s => Assert.EndsWith("block/gravel", s.Location!.Path));
  }

  // Fails when an empty floor's hit keeps the dig sound: the shovel on a floor with no bed sounds as brick or planks.
  [Theory]
  [InlineData(false, "block/ceramic")]
  [InlineData(true, "block/planks")]
  public void An_empty_floor_sounds_as_its_own_material(
    bool timber,
    string material
  ) {
    var rig = new BeddingFloorRig(timber: timber);
    BeddingFloorRig.Hands hands = rig.Player(rig.Shovel);

    rig.Mine(1, 1, hands, limit: 2f);

    SoundAttributes[] heard = [.. rig.Sounds()];
    Assert.NotEmpty(heard);
    Assert.All(heard, s => Assert.Contains(material, s.Location!.Path));
  }

  // Fails when the empty check is dropped from the progress: the shovel then advances on a floor with nothing to dig.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_shovel_makes_no_progress_on_an_empty_floor(bool timber) {
    var rig = new BeddingFloorRig(timber: timber);
    BeddingFloorRig.Hands hands = rig.Player(rig.Shovel);

    float seconds = rig.Mine(1, 1, hands, limit: 2f);

    Assert.Equal(2f, seconds, 0.1f);
  }

  // Fails when a dug-out floor is treated as laid: after the last dig the shovel makes no progress again.
  [Fact]
  public void A_dug_out_floor_makes_no_progress() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 16);
    Assert.True(rig.Be.TryDig(new Vec3d(0, 0, 0)));
    Assert.True(rig.Be.Bed.IsEmpty);
    BeddingFloorRig.Hands hands = rig.Player(rig.Shovel);

    float seconds = rig.Mine(0, 0, hands, limit: 2f);

    Assert.Equal(2f, seconds, 0.1f);
  }

  // Fails when the shovel's sound override leaks to other tools: a pickaxe on the bed then sounds like gravel.
  [Fact]
  public void Another_tool_keeps_the_beds_own_sound() {
    var rig = new BeddingFloorRig();
    BeddingFloorRig.Hands hands = rig.Player(rig.Pickaxe);

    rig.Mine(1, 1, hands);

    SoundAttributes[] heard = [.. rig.Sounds()];
    Assert.NotEmpty(heard);
    Assert.All(heard, s => Assert.Contains("block/ceramic", s.Location!.Path));
  }

  #endregion

  #region Mining time

  // Fails when the progress scales by the wrong ratio: slower than gravel on a thick bed, or faster.
  [Fact]
  public void A_dig_takes_as_long_as_gravel_does() {
    float left = ShovelDig.Progress(45f, 0.1f, 3f, 45f, 2.4f);

    Assert.Equal(45f - 0.1f * 3f * 45f / 2.4f, left, 3);
  }

  #endregion
}
