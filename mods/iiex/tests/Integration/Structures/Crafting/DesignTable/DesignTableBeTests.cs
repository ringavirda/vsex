using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the design table's block entity: its typed 3-slot inventory, the end-to-end draft, and the packet handshake its window relies on.</summary>
public class DesignTableBeTests {
  private const string Charcoal = "game:charcoal";
  private const string Paper = "game:paper-parchment";
  private const string Shear = "iiex:diagram-shear";

  private static Item Diagram(TestWorld world, string code, bool typed = true) {
    Item item = world.RegisterItem(code);
    if (typed)
      item.Variant = new RelaxedReadOnlyDictionary<string, string>(
        new Dictionary<string, string> {
          ["type"] = code[(code.IndexOf("diagram-") + 8)..],
        }
      );
    return item;
  }

  private static BlockEntityDesignTable Table(
    TestWorld world,
    BlockPos pos,
    bool built = true
  ) {
    var be = new BlockEntityDesignTable {
      Pos = pos,
      Block = TestBlocks.Configure(
        new BlockDesignTable(),
        "iiex:designtable",
        100
      ),
    };
    // DisablePickRangeCheck bypasses only the range check; the claim check below still decides.
    be.Block.BlockEntityBehaviors =
    [
      new BlockEntityBehaviorType { Name = "ExRightClickConstructable" },
    ];
    be.DisablePickRangeCheck();
    world.Place(pos, be.Block, be);
    world.Initialize(be); // runs the real Initialize so the inventory captures the API
    if (built)
      RccFake.Complete(be);
    return be;
  }

  private static IPlayer AccessPlayer(TestWorld world, bool granted) {
    var player = Substitute.For<IPlayer>();
    player.PlayerName.Returns("tester");
    world
      .World.Claims.TryAccess(
        player,
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(granted);
    return player;
  }

  private static IServerPlayer ServerPlayer(TestWorld world) {
    var player = Substitute.For<IServerPlayer>();
    player.PlayerName.Returns("tester");
    world
      .World.Claims.TryAccess(
        player,
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(true);
    return player;
  }

  private static void Draw(
    BlockEntityDesignTable table,
    IServerPlayer player
  ) =>
    table.OnReceivedClientPacket(player, 1002, SerializerUtil.Serialize(Shear));

  private static ItemSlot Source(ItemStack stack) => new DummySlot(stack);

  #region Slot layout & typing

  [Fact]
  public void The_inventory_is_medium_parchment_and_a_take_only_output() {
    var table = Table(new TestWorld(), new BlockPos(0, 1, 0));

    Assert.Equal(3, table.Inventory.Count);
    Assert.IsType<ItemSlotMachineInput>(
      table.Inventory[BlockEntityDesignTable.MediumSlot]
    );
    Assert.IsType<ItemSlotMachineInput>(
      table.Inventory[BlockEntityDesignTable.ParchmentSlot]
    );
    Assert.IsType<ItemSlotMachineOutput>(
      table.Inventory[BlockEntityDesignTable.OutputSlot]
    );
  }

  [Fact]
  public void The_medium_slot_rejects_parchment_and_the_parchment_slot_rejects_charcoal() {
    var world = new TestWorld();
    var charcoal = world.RegisterItem(Charcoal);
    var paper = world.RegisterItem(Paper);
    var table = Table(world, new BlockPos(0, 1, 0));

    Assert.False(
      table
        .Inventory[BlockEntityDesignTable.MediumSlot]
        .CanHold(Source(new ItemStack(paper)))
    );
    Assert.False(
      table
        .Inventory[BlockEntityDesignTable.ParchmentSlot]
        .CanHold(Source(new ItemStack(charcoal)))
    );
  }

  [Fact]
  public void The_output_slot_never_accepts_a_hand_placed_stack() {
    var world = new TestWorld();
    var paper = world.RegisterItem(Paper);
    var table = Table(world, new BlockPos(0, 1, 0));
    var output = table.Inventory[BlockEntityDesignTable.OutputSlot];

    Assert.False(output.CanHold(Source(new ItemStack(paper))));
    Assert.False(output.CanTakeFrom(Source(new ItemStack(paper))));
  }

  #endregion

  #region Break

  // Fails when the entity's break skips the container drop: the medium, parchment and drawn diagram stay unspawned.
  [Fact]
  public void Breaking_the_drawing_table_drops_its_slots() {
    var world = new TestWorld();
    Item charcoal = world.RegisterItem(Charcoal);
    Item paper = world.RegisterItem(Paper);
    Item diagram = Diagram(world, Shear);
    var table = Table(world, new BlockPos(0, 1, 0));
    table.Inventory[BlockEntityDesignTable.MediumSlot].Itemstack =
      new ItemStack(charcoal, 2);
    table.Inventory[BlockEntityDesignTable.ParchmentSlot].Itemstack =
      new ItemStack(paper, 3);
    table.Inventory[BlockEntityDesignTable.OutputSlot].Itemstack =
      new ItemStack(diagram, 1);
    world.Drops.Clear();

    // A creative break leaves the frame's top out of the drops.
    TestPlayer player = world.Player();
    player.GameMode = EnumGameMode.Creative;
    table.OnBlockBroken(player.Player);

    Assert.Equal(
      [(Charcoal, 2), (Paper, 3), (Shear, 1)],
      world
        .Drops.Select(d => (d.Collectible.Code.ToString(), d.StackSize))
        .OrderBy(d => d.Item1)
    );
  }

  #endregion

  #region Draft (end to end)

  [Fact]
  public void Drafting_consumes_one_medium_and_one_parchment_and_outputs_the_diagram() {
    var world = new TestWorld();
    var charcoal = world.RegisterItem(Charcoal);
    var paper = world.RegisterItem(Paper);
    Diagram(world, Shear);
    var table = Table(world, new BlockPos(0, 1, 0));
    table.Inventory[BlockEntityDesignTable.MediumSlot].Itemstack =
      new ItemStack(charcoal, 3);
    table.Inventory[BlockEntityDesignTable.ParchmentSlot].Itemstack =
      new ItemStack(paper, 3);

    Assert.True(table.TryDraft(Shear));

    Assert.Equal(
      "diagram-shear",
      table
        .Inventory[BlockEntityDesignTable.OutputSlot]
        .Itemstack!
        .Collectible
        .Code
        .Path
    );
    Assert.Equal(
      2,
      table.Inventory[BlockEntityDesignTable.MediumSlot].StackSize
    );
    Assert.Equal(
      2,
      table.Inventory[BlockEntityDesignTable.ParchmentSlot].StackSize
    );
  }

  [Fact]
  public void Drafting_again_stacks_the_output() {
    var world = new TestWorld();
    var charcoal = world.RegisterItem(Charcoal);
    var paper = world.RegisterItem(Paper);
    Diagram(world, Shear);
    var table = Table(world, new BlockPos(0, 1, 0));
    table.Inventory[BlockEntityDesignTable.MediumSlot].Itemstack =
      new ItemStack(charcoal, 3);
    table.Inventory[BlockEntityDesignTable.ParchmentSlot].Itemstack =
      new ItemStack(paper, 3);

    Assert.True(table.TryDraft(Shear));
    Assert.True(table.TryDraft(Shear));

    Assert.Equal(
      2,
      table.Inventory[BlockEntityDesignTable.OutputSlot].StackSize
    );
    Assert.Equal(
      1,
      table.Inventory[BlockEntityDesignTable.MediumSlot].StackSize
    );
  }

  // Fails when TryDraft's diagram check goes and a stick drafts into the output.
  [Fact]
  public void TryDraft_refuses_a_code_that_is_not_a_diagram() {
    var world = new TestWorld();
    var charcoal = world.RegisterItem(Charcoal);
    var paper = world.RegisterItem(Paper);
    world.RegisterItem("game:stick");
    var table = Table(world, new BlockPos(0, 1, 0));
    table.Inventory[BlockEntityDesignTable.MediumSlot].Itemstack =
      new ItemStack(charcoal, 3);
    table.Inventory[BlockEntityDesignTable.ParchmentSlot].Itemstack =
      new ItemStack(paper, 3);

    Assert.False(table.TryDraft("game:stick"));

    Assert.True(table.Inventory[BlockEntityDesignTable.OutputSlot].Empty);
    Assert.Equal(
      3,
      table.Inventory[BlockEntityDesignTable.MediumSlot].StackSize
    );
  }

  // Fails when TryDraft asks for a type variant again: a diagram-x item without one is a diagram.
  [Fact]
  public void TryDraft_takes_a_diagram_code_without_a_type_variant() {
    var world = new TestWorld();
    var charcoal = world.RegisterItem(Charcoal);
    var paper = world.RegisterItem(Paper);
    Diagram(world, "iiex:diagram-x", typed: false);
    var table = Table(world, new BlockPos(0, 1, 0));
    table.Inventory[BlockEntityDesignTable.MediumSlot].Itemstack =
      new ItemStack(charcoal, 3);
    table.Inventory[BlockEntityDesignTable.ParchmentSlot].Itemstack =
      new ItemStack(paper, 3);

    Assert.True(table.TryDraft("iiex:diagram-x"));

    Assert.Equal(
      "iiex:diagram-x",
      table
        .Inventory[BlockEntityDesignTable.OutputSlot]
        .Itemstack.Collectible.Code.ToString()
    );
  }

  [Fact]
  public void Drafting_without_inputs_fails_and_leaves_the_output_empty() {
    var world = new TestWorld();
    Diagram(world, Shear);
    var table = Table(world, new BlockPos(0, 1, 0));

    Assert.False(table.TryDraft(Shear));
    Assert.True(table.Inventory[BlockEntityDesignTable.OutputSlot].Empty);
  }

  #endregion

  #region Packet handshake (server-side)

  // The window forwards slot moves and the draw request as block-entity packets.

  [Fact]
  public void Open_packet_opens_the_inventory_on_the_server() {
    var world = new TestWorld();
    var table = Table(world, new BlockPos(0, 1, 0));
    var player = AccessPlayer(world, granted: true);

    table.OnReceivedClientPacket(player, 1000, null!);

    player.InventoryManager.Received().OpenInventory(table.Inventory);
  }

  [Fact]
  public void Close_packet_closes_the_inventory_on_the_server() {
    var world = new TestWorld();
    var table = Table(world, new BlockPos(0, 1, 0));
    var player = AccessPlayer(world, granted: true);

    table.OnReceivedClientPacket(player, 1001, null!);

    player.InventoryManager.Received().CloseInventory(table.Inventory);
  }

  [Fact]
  public void Open_packet_is_rejected_without_claim_access() {
    var world = new TestWorld();
    var table = Table(world, new BlockPos(0, 1, 0));
    var player = AccessPlayer(world, granted: false);

    table.OnReceivedClientPacket(player, 1000, null!);

    player
      .InventoryManager.DidNotReceive()
      .OpenInventory(Arg.Any<IInventory>());
  }

  // Fails when the table keeps, saves and sends on whatever text a client asks for (mutant: SelectedType set before the
  // code is known to be a diagram).
  [Fact]
  public void Draft_packet_with_no_diagram_leaves_the_selection() {
    var world = new TestWorld();
    Diagram(world, Shear);
    var table = Table(world, new BlockPos(0, 1, 0));
    var player = AccessPlayer(world, granted: true);
    table.OnReceivedClientPacket(player, 1002, SerializerUtil.Serialize(Shear));

    table.OnReceivedClientPacket(
      player,
      1002,
      SerializerUtil.Serialize(new string('x', 5000))
    );

    Assert.Equal(Shear, table.SelectedType);
  }

  [Fact]
  public void Draft_packet_drafts_the_requested_diagram() {
    var world = new TestWorld();
    var charcoal = world.RegisterItem(Charcoal);
    var paper = world.RegisterItem(Paper);
    Diagram(world, Shear);
    var table = Table(world, new BlockPos(0, 1, 0));
    table.Inventory[BlockEntityDesignTable.MediumSlot].Itemstack =
      new ItemStack(charcoal, 3);
    table.Inventory[BlockEntityDesignTable.ParchmentSlot].Itemstack =
      new ItemStack(paper, 3);
    var player = AccessPlayer(world, granted: true);

    table.OnReceivedClientPacket(player, 1002, SerializerUtil.Serialize(Shear));

    Assert.Equal(Shear, table.SelectedType);
    Assert.Equal(
      "diagram-shear",
      table
        .Inventory[BlockEntityDesignTable.OutputSlot]
        .Itemstack!
        .Collectible
        .Code
        .Path
    );
  }

  // Fails when the draft packet is honoured before the last construction stage is paid.
  [Fact]
  public void Draft_packet_is_refused_until_the_table_is_built() {
    var world = new TestWorld();
    var charcoal = world.RegisterItem(Charcoal);
    var paper = world.RegisterItem(Paper);
    Diagram(world, Shear);
    var table = Table(world, new BlockPos(0, 1, 0), built: false);
    table.Inventory[BlockEntityDesignTable.MediumSlot].Itemstack =
      new ItemStack(charcoal, 3);
    table.Inventory[BlockEntityDesignTable.ParchmentSlot].Itemstack =
      new ItemStack(paper, 3);
    var player = AccessPlayer(world, granted: true);

    table.OnReceivedClientPacket(player, 1002, SerializerUtil.Serialize(Shear));

    Assert.Null(table.SelectedType);
    Assert.True(table.Inventory[BlockEntityDesignTable.OutputSlot].Empty);
  }

  [Fact]
  public void Draft_packet_is_rejected_without_claim_access() {
    var world = new TestWorld();
    Diagram(world, Shear);
    var table = Table(world, new BlockPos(0, 1, 0));
    var player = AccessPlayer(world, granted: false);

    table.OnReceivedClientPacket(player, 1002, SerializerUtil.Serialize(Shear));

    Assert.Null(table.SelectedType);
    Assert.True(table.Inventory[BlockEntityDesignTable.OutputSlot].Empty);
  }

  // Fails when the missing-inputs send is removed, or sends the output code.
  [Fact]
  public void Drawing_without_inputs_tells_the_player_so() {
    var world = new TestWorld();
    world.RegisterItem(Charcoal);
    Diagram(world, Shear);
    var table = Table(world, new BlockPos(0, 1, 0));
    var player = ServerPlayer(world);

    Draw(table, player);

    player.Received(1).SendIngameError("iiex-designtable-noinputs");
    player.DidNotReceive().SendIngameError("iiex-designtable-outputfull");
  }

  // Fails when the blocked-output send is removed, or sends the inputs code.
  [Theory]
  [InlineData("iiex:diagram-other", 1)]
  [InlineData(Shear, 1)]
  public void Drawing_into_a_blocked_output_tells_the_player_so(
    string held,
    int count
  ) {
    var world = new TestWorld();
    Item charcoal = world.RegisterItem(Charcoal);
    Item paper = world.RegisterItem(Paper);
    Item shear = Diagram(world, Shear);
    Item other = Diagram(world, "iiex:diagram-other");
    shear.MaxStackSize = 1;
    var table = Table(world, new BlockPos(0, 1, 0));
    table.Inventory[BlockEntityDesignTable.MediumSlot].Itemstack =
      new ItemStack(charcoal, 3);
    table.Inventory[BlockEntityDesignTable.ParchmentSlot].Itemstack =
      new ItemStack(paper, 3);
    table.Inventory[BlockEntityDesignTable.OutputSlot].Itemstack =
      new ItemStack(held == Shear ? shear : other, count);
    var player = ServerPlayer(world);

    Draw(table, player);

    player.Received(1).SendIngameError("iiex-designtable-outputfull");
    player.DidNotReceive().SendIngameError("iiex-designtable-noinputs");
    Assert.Equal(3, table.MediumCount);
  }

  // Fails when a successful draft sends an error.
  [Fact]
  public void A_successful_draft_sends_no_error() {
    var world = new TestWorld();
    Item charcoal = world.RegisterItem(Charcoal);
    Item paper = world.RegisterItem(Paper);
    Diagram(world, Shear);
    var table = Table(world, new BlockPos(0, 1, 0));
    table.Inventory[BlockEntityDesignTable.MediumSlot].Itemstack =
      new ItemStack(charcoal, 3);
    table.Inventory[BlockEntityDesignTable.ParchmentSlot].Itemstack =
      new ItemStack(paper, 3);
    var player = ServerPlayer(world);

    Draw(table, player);

    Assert.Equal(1, table.DrawnCount);
    player
      .DidNotReceiveWithAnyArgs()
      .SendIngameError(default!, default, default!);
  }

  // Fails when a code that names no diagram is answered with an error.
  [Fact]
  public void A_code_naming_no_diagram_stays_silent() {
    var world = new TestWorld();
    Item charcoal = world.RegisterItem(Charcoal);
    Item paper = world.RegisterItem(Paper);
    var table = Table(world, new BlockPos(0, 1, 0));
    table.Inventory[BlockEntityDesignTable.MediumSlot].Itemstack =
      new ItemStack(charcoal, 3);
    table.Inventory[BlockEntityDesignTable.ParchmentSlot].Itemstack =
      new ItemStack(paper, 3);
    var player = ServerPlayer(world);

    table.OnReceivedClientPacket(
      player,
      1002,
      SerializerUtil.Serialize("iiex:nosuchdiagram")
    );

    player
      .DidNotReceiveWithAnyArgs()
      .SendIngameError(default!, default, default!);
  }

  [Fact]
  public void A_slot_move_marks_the_chunk_for_saving() {
    // Mirrors vanilla's own MarkModified call on every handled slot packet.
    var world = new TestWorld();
    var charcoal = world.RegisterItem(Charcoal);
    var table = Table(world, new BlockPos(0, 1, 0));
    var player = world.Player();
    player.Hold(new ItemStack(charcoal, 3));

    int moved = player.Window(table).Put(BlockEntityDesignTable.MediumSlot);

    Assert.Equal(3, moved);
    world.LoadedChunk.Received().MarkModified();
  }

  [Fact]
  public void A_refused_slot_move_does_not_mark_the_chunk() {
    // The access check gates MarkModified.
    var world = new TestWorld();
    var charcoal = world.RegisterItem(Charcoal);
    var table = Table(world, new BlockPos(0, 1, 0));
    var player = world.Player();
    player.Hold(new ItemStack(charcoal, 3));
    world
      .World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(false);

    int moved = player.Window(table).Put(BlockEntityDesignTable.MediumSlot);

    Assert.Equal(0, moved);
    Assert.True(table.Inventory[BlockEntityDesignTable.MediumSlot].Empty);
    world.LoadedChunk.DidNotReceive().MarkModified();
  }

  #endregion

  #region Craft station

  // Fails when the medium ingredient names one coal: each of the four media must satisfy it and no other item.
  [Theory]
  [InlineData("game:charcoal", true)]
  [InlineData("game:ore-lignite", true)]
  [InlineData("game:ore-bituminouscoal", true)]
  [InlineData("game:ore-anthracite", true)]
  [InlineData("game:ore-poor-hematite", false)]
  [InlineData("game:stick", false)]
  [InlineData("iiex:charcoal", false)]
  public void Draft_orders_take_every_drawing_medium(string code, bool expected) {
    var world = new TestWorld();
    world.RegisterItem(Paper);
    Diagram(world, Shear);
    Item laid = world.RegisterItem(code);
    var table = Table(world, new BlockPos(0, 1, 0));

    CraftOrder order = Assert.Single(table.Orders(world.World));
    CraftInput medium = Assert.Single(
      order.Inputs,
      i => i.Slot == BlockEntityDesignTable.MediumSlot
    );

    Assert.Equal(
      expected,
      medium.Ingredient.SatisfiesAsIngredient(new ItemStack(laid))
    );
  }

  // Fails when the press data is not the diagram's code: the order pressed through the packet drafts that diagram.
  [Fact]
  public void Draft_order_press_data_drafts_its_diagram() {
    var world = new TestWorld();
    var charcoal = world.RegisterItem(Charcoal);
    var paper = world.RegisterItem(Paper);
    Diagram(world, Shear);
    var table = Table(world, new BlockPos(0, 1, 0));
    table.Inventory[BlockEntityDesignTable.MediumSlot].Itemstack =
      new ItemStack(charcoal);
    table.Inventory[BlockEntityDesignTable.ParchmentSlot].Itemstack =
      new ItemStack(paper);
    CraftOrder order = Assert.Single(table.Orders(world.World));
    var player = AccessPlayer(world, granted: true);

    table.OnReceivedClientPacket(
      player,
      order.PressId!.Value,
      order.PressData!
    );

    Assert.Equal(
      "diagram-shear",
      table
        .Inventory[BlockEntityDesignTable.OutputSlot]
        .Itemstack
        .Collectible
        .Code
        .Path
    );
    Assert.Equal([BlockEntityDesignTable.OutputSlot], order.OutputSlots);
  }

  // Fails when the diagram filter goes: an item that is not a diagram gets no order.
  [Fact]
  public void Draft_orders_leave_out_a_non_diagram_item() {
    var world = new TestWorld();
    world.RegisterItem(Paper);
    world.RegisterItem(Charcoal);
    Diagram(world, Shear);
    var table = Table(world, new BlockPos(0, 1, 0));

    CraftOrder order = Assert.Single(table.Orders(world.World));

    Assert.Equal(Shear, order.Recipe);
  }

  // Fails when Orders asks for a type variant again: a diagram-x item without one gets no order.
  [Fact]
  public void Draft_orders_take_a_diagram_code_without_a_type_variant() {
    var world = new TestWorld();
    world.RegisterItem(Paper);
    world.RegisterItem(Charcoal);
    Diagram(world, "iiex:diagram-x", typed: false);
    var table = Table(world, new BlockPos(0, 1, 0));

    Assert.Equal(
      "iiex:diagram-x",
      Assert.Single(table.Orders(world.World)).Recipe
    );
  }

  #endregion
}
