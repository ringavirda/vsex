using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using HarmonyLib;
using IronIndustryExpanded.Patches.GroundStorage;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The charging box fills from the stock in the off hand to its measure and holds one material.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class ChargingBoxTests {
  private static (TestWorld world, ItemStack box) Stocked() {
    var world = new TestWorld();
    world.RegisterItem("iiex:burden");
    world.RegisterItem("game:coke");
    world.RegisterItem("game:charcoal");
    Item pig = world.RegisterItem("iiex:pig");
    pig.Attributes = new JsonObject(JToken.Parse("{ materialUnits: 75 }"));
    Item bit = world.RegisterItem("game:metalbit-iron");
    bit.Attributes = new JsonObject(JToken.Parse("{ materialUnits: 5 }"));
    Item box = world.RegisterItem("iiex:chargingbox");
    return (world, new ItemStack(box));
  }

  private static ItemStack Stack(TestWorld world, string code, int size) =>
    new(world.World.GetItem(new AssetLocation(code)), size);

  // Fails when the measure is one over (mutant: ItemMeasure 13) - a full box then holds 13 and the stack keeps 17.
  [Fact]
  public void A_box_fills_to_twelve_items_and_leaves_the_rest_in_the_stack() {
    var (world, box) = Stocked();
    var from = new DummySlot(Stack(world, "game:coke", 30));

    int moved = ItemChargingBox.Fill(
      world.World,
      box,
      from,
      out string? failure
    );

    Assert.Equal(12, moved);
    Assert.Null(failure);
    Assert.Equal(12, ItemChargingBox.LoadOf(world.World, box)!.StackSize);
    Assert.Equal(18, from.StackSize);
    Assert.NotNull(ItemChargingBox.FullLoad(world.World, box));
  }

  // Fails when a part-full box counts as full (mutant: FullLoad drops the measure comparison).
  [Fact]
  public void A_box_part_filled_is_not_full() {
    var (world, box) = Stocked();
    var from = new DummySlot(Stack(world, "game:coke", 5));

    ItemChargingBox.Fill(world.World, box, from, out _);

    Assert.Equal(5, ItemChargingBox.LoadOf(world.World, box)!.StackSize);
    Assert.Null(ItemChargingBox.FullLoad(world.World, box));
  }

  // Fails when a second fill tops the box past the measure (mutant: room taken from the stack, not the measure).
  [Fact]
  public void A_second_fill_tops_up_to_the_measure_and_no_further() {
    var (world, box) = Stocked();
    ItemChargingBox.Fill(
      world.World,
      box,
      new DummySlot(Stack(world, "game:coke", 5)),
      out _
    );
    var more = new DummySlot(Stack(world, "game:coke", 20));

    int moved = ItemChargingBox.Fill(world.World, box, more, out _);
    int again = ItemChargingBox.Fill(
      world.World,
      box,
      more,
      out string? failure
    );

    Assert.Equal(7, moved);
    Assert.Equal(0, again);
    Assert.Equal("iiex-chargingbox-full", failure);
    Assert.Equal(13, more.StackSize);
  }

  // Fails when the box takes a second material (mutant: the same-material check dropped).
  [Fact]
  public void A_box_holds_one_material() {
    var (world, box) = Stocked();
    ItemChargingBox.Fill(
      world.World,
      box,
      new DummySlot(Stack(world, "game:coke", 5)),
      out _
    );
    var burden = new DummySlot(Stack(world, "iiex:burden", 5));

    int moved = ItemChargingBox.Fill(
      world.World,
      box,
      burden,
      out string? failure
    );

    Assert.Equal(0, moved);
    Assert.Equal("iiex-chargingbox-othermaterial", failure);
    Assert.Equal(5, burden.StackSize);
  }

  // Fails when the box takes what no furnace charges (mutant: IsStock returns true).
  [Fact]
  public void A_box_refuses_stock_no_furnace_charges() {
    var (world, box) = Stocked();
    world.RegisterItem("game:stick");
    var from = new DummySlot(Stack(world, "game:stick", 5));

    int moved = ItemChargingBox.Fill(
      world.World,
      box,
      from,
      out string? failure
    );

    Assert.Equal(0, moved);
    Assert.Equal("iiex-chargingbox-notstock", failure);
  }

  // Fails when metal is counted in items (mutant: UnitsPerItem returns 0) - ten pigs would not fill a box.
  [Fact]
  public void A_box_of_metal_fills_by_units() {
    var (world, box) = Stocked();
    var from = new DummySlot(Stack(world, "iiex:pig", 16));

    int moved = ItemChargingBox.Fill(world.World, box, from, out _);

    Assert.Equal(IiexValues.CupolaChargeMetalUnitsPerBlock / 4 / 75, moved);
    Assert.Equal(10, moved);
    Assert.NotNull(ItemChargingBox.FullLoad(world.World, box));
  }

  // Fails when scrap without materialUnits counts in items (mutant: the smelted-share fallback out of
  // UnitsPerItem) - a box of vanilla iron bits would stop at 12.
  [Fact]
  public void A_box_of_vanilla_iron_bits_fills_to_750_units() {
    var (world, box) = Stocked();
    Item bit = world.RegisterItem("game:metalbit-iron");
    bit.CombustibleProps = new CombustibleProperties { SmeltedRatio = 20 };
    var from = new DummySlot(Stack(world, "game:metalbit-iron", 200));

    int moved = ItemChargingBox.Fill(
      world.World,
      box,
      from,
      out string? failure
    );

    Assert.Null(failure);
    Assert.Equal(150, moved);
  }

  [Fact]
  public void Emptying_a_box_clears_its_load() {
    var (world, box) = Stocked();
    ItemChargingBox.Fill(
      world.World,
      box,
      new DummySlot(Stack(world, "game:coke", 12)),
      out _
    );

    ItemChargingBox.Empty(box);

    Assert.Null(ItemChargingBox.LoadOf(world.World, box));
  }

  private static void UseBurdenItem(TestWorld world) =>
    world.Register(
      new ItemBurden {
        Code = new AssetLocation("iiex:burden"),
        ItemId = 777,
        MaxStackSize = 64,
      }
    );

  private static ItemStack Stamped(TestWorld world, int size, float flux) {
    var stack = Stack(world, "iiex:burden", size);
    IronIndustryExpanded.Structures.BeddingFloor.Burden.Write(
      stack,
      new BurdenMix(1f - flux, flux, 0f)
    );
    return stack;
  }

  // Fails when burden of one grade band is refused a box (mutant: SameGrade is Equals on the stamps), or the load
  // keeps the first stamp (mutant: Blend dropped in Fill).
  [Fact]
  public void Burden_of_one_grade_band_shares_a_box_at_the_weighted_grade() {
    var (world, box) = Stocked();
    ItemChargingBox.Fill(
      world.World,
      box,
      new DummySlot(Stamped(world, 6, 0.034f)),
      out _
    );
    var second = new DummySlot(Stamped(world, 6, 0.0434f));

    int moved = ItemChargingBox.Fill(
      world.World,
      box,
      second,
      out string? failure
    );

    Assert.Null(failure);
    Assert.Equal(6, moved);
    ItemStack load = ItemChargingBox.LoadOf(world.World, box)!;
    Assert.Equal(12, load.StackSize);
    Assert.Equal(
      0.0387f,
      IronIndustryExpanded.Structures.BeddingFloor.Burden.Read(load).FluxFrac,
      4
    );
  }

  // Fails when burden of another band joins (mutant: SameGrade true for any two burden stacks).
  [Fact]
  public void Burden_of_another_grade_band_is_refused_and_the_refusal_names_the_load() {
    var (world, box) = Stocked();
    ItemChargingBox.Fill(
      world.World,
      box,
      new DummySlot(Stamped(world, 6, 0.05f)),
      out _
    );
    var rich = new DummySlot(Stamped(world, 6, 0.15f));

    int moved = ItemChargingBox.Fill(
      world.World,
      box,
      rich,
      out string? failure
    );

    Assert.Equal(0, moved);
    Assert.Equal("iiex-chargingbox-othermaterial", failure);
    Assert.Equal(6, rich.StackSize);
  }

  // Fails when two stacks of one band stay apart in a slot (mutant: GetMergableQuantity back to exact attribute
  // equality) or merge at the sink's stamp (mutant: TryMergeStacks drops Blend).
  [Fact]
  public void Burden_stacks_of_one_grade_band_merge_at_the_weighted_grade() {
    var (world, _) = Stocked();
    UseBurdenItem(world);
    var sink = new DummySlot(Stamped(world, 10, 0.04f));
    var source = new DummySlot(Stamped(world, 30, 0.06f));
    var op = new ItemStackMergeOperation(
      world.World,
      EnumMouseButton.Left,
      0,
      EnumMergePriority.DirectMerge,
      30
    ) {
      SinkSlot = sink,
      SourceSlot = source,
    };

    sink.Itemstack.Collectible.TryMergeStacks(op);

    Assert.Equal(40, sink.StackSize);
    Assert.Equal(
      0.055f,
      IronIndustryExpanded
        .Structures.BeddingFloor.Burden.Read(sink.Itemstack)
        .FluxFrac,
      4
    );
  }

  // Fails when burden of another band merges (mutant: GetMergableQuantity ignores the band).
  [Fact]
  public void Burden_stacks_of_another_grade_band_do_not_merge() {
    var (world, _) = Stocked();
    UseBurdenItem(world);
    ItemStack lean = Stamped(world, 10, 0.01f);

    Assert.Equal(
      0,
      lean.Collectible.GetMergableQuantity(
        lean,
        Stamped(world, 10, 0.2f),
        EnumMergePriority.DirectMerge
      )
    );
  }

  // Fails when burden takes in what is not burden (mutant: GetMergableQuantity asks only for the grade): a bare
  // stack and a box both read as an empty stamp, and the box is counted in as one more burden.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_loaded_box_given_to_a_burden_stack_stays_a_box(bool bare) {
    var (world, box) = Stocked();
    UseBurdenItem(world);
    ItemChargingBox.Fill(
      world.World,
      box,
      new DummySlot(Stamped(world, 12, 0.05f)),
      out _
    );
    var held = new DummySlot(
      bare ? Stack(world, "iiex:burden", 20) : Stamped(world, 20, 0.05f)
    );
    var given = new DummySlot(box);

    int moved = given.TryPutInto(world.World, held);

    Assert.Equal(0, moved);
    Assert.Equal(20, held.StackSize);
    Assert.True(ItemChargingBox.IsBox(given.Itemstack));
    Assert.Equal(12, In(world, given.Itemstack!));
  }

  // Fails when bare burden no longer stacks (mutant: GetMergableQuantity asks for a stamp).
  [Fact]
  public void Bare_burden_stacks_on_bare_burden() {
    var (world, _) = Stocked();
    UseBurdenItem(world);
    var held = new DummySlot(Stack(world, "iiex:burden", 20));
    var given = new DummySlot(Stack(world, "iiex:burden", 5));

    given.TryPutInto(world.World, held, 5);

    Assert.Equal(25, held.StackSize);
    Assert.True(given.Empty);
  }

  private static (BlockEntityGroundStorage pile, BlockPos pos) Ground(
    TestWorld world,
    int size,
    int y = 5,
    string code = "iiex:pig"
  ) {
    Block block = TestBlocks.Configure(
      new BlockGroundStorage(),
      "game:groundstorage",
      701
    );
    if (world.World.GetBlock(block.Id) == null)
      world.Register(block);
    var pos = new BlockPos(3, y, 3);
    var pile = new BlockEntityGroundStorage { Pos = pos.Copy(), Block = block };
    world.Place(pos, block, pile);
    world.Initialize(pile);
    pile.Inventory[0].Itemstack = Stack(world, code, size);
    return (pile, pos);
  }

  private static int In(TestWorld world, ItemStack box) =>
    ItemChargingBox.LoadOf(world.World, box)?.StackSize ?? 0;

  private static ItemStack Box(TestWorld world) =>
    new(world.World.GetItem(new AssetLocation("iiex:chargingbox")));

  // Fails when a box takes another count than the room its units leave, a box of another stock takes pigs, or a full
  // one says nothing.
  [Theory]
  [InlineData("iiex:pig", 0, 10, null)]
  [InlineData("iiex:metalchunk-pigiron", 20, 3, null)]
  [InlineData("iiex:pig", 9, 1, null)]
  [InlineData("game:metalbit-iron", 140, 0, "iiex-chargingbox-full")]
  [InlineData("game:coke", 1, 0, "iiex-chargingbox-othermaterial")]
  public void A_box_takes_whole_pigs_from_their_pile_up_to_its_units(
    string held,
    int size,
    int taken,
    string? refusal
  ) {
    var (world, box) = Stocked();
    Item chunk = world.RegisterItem("iiex:metalchunk-pigiron");
    chunk.Attributes = new JsonObject(JToken.Parse("{ materialUnits: 25 }"));
    if (size > 0)
      ItemChargingBox.Fill(
        world.World,
        box,
        new DummySlot(Stack(world, held, size)),
        out _
      );
    var (pile, pos) = Ground(world, 128);

    int moved = ItemChargingBox.TakeFromPile(
      world.World,
      box,
      pos,
      out string? failure
    );

    Assert.Equal(taken, moved);
    Assert.Equal(refusal, failure);
    Assert.Equal(128 - taken, pile.Inventory[0].StackSize);
  }

  // Fails when the walk starts at the clicked pile, or the emptied upper pile stays.
  [Fact]
  public void A_box_takes_a_column_of_pig_piles_from_the_top_down() {
    var (world, box) = Stocked();
    var (low, pos) = Ground(world, 128, 5);
    Ground(world, 4, 6);

    int moved = ItemChargingBox.TakeFromPile(world.World, box, pos, out _);

    Assert.Equal(10, moved);
    Assert.Equal(0, world.World.BlockAccessor.GetBlock(pos.UpCopy()).Id);
    Assert.Equal(122, low.Inventory[0].StackSize);
  }

  // Fails when the walk climbs from one kind of pile into the other: coal over the pigs would be what the click gives.
  [Fact]
  public void A_coal_pile_over_the_pigs_is_no_part_of_their_column() {
    var (world, box) = Stocked();
    var (low, pos) = Ground(world, 128, 5);
    var (coal, _) = Pile(world, "game:coke", 16, 6);

    int moved = ItemChargingBox.TakeFromPile(world.World, box, pos, out _);

    Assert.Equal(10, moved);
    Assert.Equal(118, low.Inventory[0].StackSize);
    Assert.Equal(16, coal.inventory[0].StackSize);
  }

  // Fails when a pile in another player's claim gives its stock (mutant: the TryAccess question dropped).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_claimed_pile_gives_nothing(bool pigs) {
    var (world, _) = Stocked();
    BlockPos pos = pigs
      ? Ground(world, 128).pos
      : Pile(world, "game:coke", 16).pos;
    var (player, item, box) = Holding(world);
    world
      .World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        EnumBlockAccessFlags.Use
      )
      .Returns(false);

    EnumHandHandling handling = Click(player, item, pos);

    Assert.Equal(EnumHandHandling.PreventDefault, handling);
    Assert.Equal(0, In(world, box));
  }

  // Fails when the client's click on a pig pile is silent or sounds as coal.
  [Fact]
  public void The_client_sounds_a_pig_pile_as_ingots() {
    var (world, _) = Stocked();
    var (pile, pos) = Ground(world, 128);
    var (player, item, box) = Holding(world);
    world.World.Side.Returns(EnumAppSide.Client);

    Click(player, item, pos);

    AssertSounded(world, ExSounds.Ingot, player.Player, 1);
    Assert.Equal(128, pile.Inventory[0].StackSize);
    Assert.Equal(0, In(world, box));
  }

  // Fails when the prefix skips the pile's take for a pile of something else (mutant: the pig test dropped), for a
  // sneaking player, or for a hand with no box; or does not skip it for a box on pigs.
  [Theory]
  [InlineData("iiex:pig", true, false, false)]
  [InlineData("game:ingot-iron", true, false, true)]
  [InlineData("iiex:pig", false, false, true)]
  [InlineData("iiex:pig", true, true, true)]
  public void The_ground_piles_take_is_skipped_only_for_a_box_on_pigs(
    string stock,
    bool boxHeld,
    bool sneaking,
    bool vanillaRuns
  ) {
    var (world, _) = Stocked();
    world.RegisterItem("game:ingot-iron");
    var (_, pos) = Ground(world, 16, code: stock);
    var (player, _, _) = Holding(world);
    if (!boxHeld)
      player.ActiveSlot.Itemstack = null;
    player.Entity.Controls.ShiftKey = sneaking;
    bool result = true;

    bool runOriginal = GroundPileBoxPatch.Prefix(
      world.World,
      player.Player,
      new BlockSelection { Position = pos, Face = BlockFacing.UP },
      ref result
    );

    Assert.Equal(vanillaRuns, runOriginal);
    Assert.Equal(vanillaRuns, result);
  }

  // Fails when the box claims a click on a pile of ingots (mutant: the pig test dropped from OnHeldInteractStart).
  [Fact]
  public void A_box_leaves_a_pile_of_ingots_alone() {
    var (world, _) = Stocked();
    world.RegisterItem("game:ingot-iron");
    var (pile, pos) = Ground(world, 16, code: "game:ingot-iron");
    var (player, item, _) = Holding(world);

    Assert.Equal(EnumHandHandling.NotHandled, Click(player, item, pos));
    Assert.Equal(16, pile.Inventory[0].StackSize);
  }

  // A ground pile's record of another player's reinforcement, or the clicker's own.
  private static void Reinforce(
    TestWorld world,
    BlockPos pos,
    TestPlayer holder,
    bool locked = false
  ) {
    world.StartModSystem<ModSystemBlockReinforcement>();
    Block block = world.GetBlock(pos);
    block.BlockBehaviors =
    [
      new BlockBehaviorReinforcable(block),
      new BlockBehaviorLockable(block),
    ];
    block.CollectibleBehaviors = [.. block.BlockBehaviors];
    byte[] data = SerializerUtil.Serialize(
      new Dictionary<int, BlockReinforcement> {
        [(pos.Y % 32 << 16) | (pos.Z % 32 << 8) | (pos.X % 32)] = new() {
          PlayerUID = holder.Player.PlayerUID,
          Strength = 1,
          Locked = locked,
        },
      }
    );
    world
      .Accessor.GetChunkAtBlockPos(pos)
      .GetModdata("reinforcements")
      .Returns(data);
  }

  // The clicker in survival with no group, which the substitute would otherwise share with the holder.
  private static (TestPlayer, ItemChargingBox, ItemStack) Survivor(
    TestWorld world
  ) {
    var (player, item, box) = Holding(world);
    player.GameMode = EnumGameMode.Survival;
    player
      .Player.GetGroup(Arg.Any<int>())
      .Returns((PlayerGroupMembership)null!);
    return (player, item, box);
  }

  // Mutants: the Barred test removed from TakeFromPile; Refuse sends no line; Barred refuses every reinforced pile,
  // the holder's too.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_reinforced_pile_of_pigs_gives_to_its_holder_only(bool own) {
    var (world, _) = Stocked();
    var (pile, pos) = Ground(world, 16);
    var (player, item, box) = Survivor(world);
    Reinforce(world, pos, own ? player : world.Player("owner", "Owner"));

    Click(player, item, pos);

    Assert.Equal(own ? 10 : 0, In(world, box));
    Assert.Equal(own ? 6 : 16, pile.Inventory[0].StackSize);
    ((IServerPlayer)player.Player)
      .Received(own ? 0 : 1)
      .SendIngameError(
        "exlib-handassembly-reinforced",
        Arg.Is<string>(line => line != null),
        Arg.Any<object[]>()
      );
  }

  // Fails when a padlocked pile gives to a stranger, or when a code a pile refuses with has no line in the
  // language file (mutant: the -locked key taken out of en.json; the player would read the bare key).
  [Theory]
  [InlineData(true, "exlib-handassembly-locked")]
  [InlineData(false, "exlib-handassembly-reinforced")]
  public void A_barred_pile_tells_a_stranger_why(bool locked, string code) {
    var (world, _) = Stocked();
    var (pile, pos) = Ground(world, 16);
    var (player, item, box) = Survivor(world);
    Reinforce(world, pos, world.Player("owner", "Owner"), locked);

    Click(player, item, pos);

    Assert.Equal(0, In(world, box));
    Assert.Equal(16, pile.Inventory[0].StackSize);
    ((IServerPlayer)player.Player)
      .Received(1)
      .SendIngameError(code, Arg.Any<string>(), Arg.Any<object[]>());
    Assert.Contains(
      $"\"game:placefailure-{code}\"",
      File.ReadAllText(
        Path.Combine(
          DefinitionGoldens.RepoRoot(),
          "lib/src/ExpandedLib/assets/exlib/lang/en.json"
        )
      )
    );
  }

  // Fails when only the clicked pile is asked (mutant: Barred asked of pos, not of the pile walked).
  [Fact]
  public void A_column_of_pigs_stops_at_a_reinforced_pile_under_the_top() {
    var (world, _) = Stocked();
    var (low, pos) = Ground(world, 16);
    var (_, above) = Ground(world, 4, 6);
    var (player, item, box) = Survivor(world);
    Reinforce(world, pos, world.Player("owner", "Owner"));

    Click(player, item, above);

    Assert.Equal(4, In(world, box));
    Assert.Equal(16, low.Inventory[0].StackSize);
  }

  // Fails when the client sounds a reinforced pile (mutant: the Barred test removed from PileStock).
  [Theory]
  [InlineData(false, 0)]
  [InlineData(true, 1)]
  public void The_client_sounds_a_reinforced_pile_for_its_holder_only(
    bool own,
    int times
  ) {
    var (world, _) = Stocked();
    var (_, pos) = Ground(world, 16);
    var (player, item, _) = Survivor(world);
    Reinforce(world, pos, own ? player : world.Player("owner", "Owner"));
    world.World.Side.Returns(EnumAppSide.Client);

    Click(player, item, pos);

    Assert.Equal(times, SoundsPlayed(world));
  }

  private static (BlockEntityCoalPile pile, BlockPos pos) Pile(
    TestWorld world,
    string code,
    int size,
    int y = 5
  ) {
    Block block = TestBlocks.Configure(
      new BlockCoalPile(),
      "game:coalpile",
      700
    );
    if (world.World.GetBlock(block.Id) == null)
      world.Register(block);
    var pos = new BlockPos(3, y, 3);
    var pile = new BlockEntityCoalPile { Pos = pos.Copy(), Block = block };
    world.Place(pos, block, pile);
    world.Initialize(pile);
    pile.inventory[0].Itemstack = Stack(world, code, size);
    return (pile, pos);
  }

  // Fails when a pile gives nothing to the box, more than its measure, or stays full after a take (mutant:
  // TakeFromPile skips the SetBlock to air) - a pile of 16 charcoal gives 12 and keeps 4, one of 5 vanishes.
  [Fact]
  public void A_box_takes_from_a_coal_pile_up_to_its_measure_and_an_emptied_pile_vanishes() {
    var (world, box) = Stocked();
    var (pile, pos) = Pile(world, "game:charcoal", 16);

    int moved = ItemChargingBox.TakeFromPile(
      world.World,
      box,
      pos,
      out string? failure
    );

    Assert.Null(failure);
    Assert.Equal(12, moved);
    Assert.Equal(4, pile.inventory[0].StackSize);

    ItemStack second = new(
      world.World.GetItem(new AssetLocation("iiex:chargingbox"))
    );
    Assert.Equal(
      4,
      ItemChargingBox.TakeFromPile(world.World, second, pos, out _)
    );
    Assert.Equal(0, world.World.BlockAccessor.GetBlock(pos).Id);
    Assert.Equal(4, ItemChargingBox.LoadOf(world.World, second)!.StackSize);
  }

  // Fails when the top pile of a column is not taken first (mutant: the climb to the top dropped) or the next
  // layer is not drawn on for the rest.
  [Fact]
  public void A_box_takes_a_column_of_piles_from_the_top_down() {
    var (world, box) = Stocked();
    var (low, pos) = Pile(world, "game:coke", 16, 5);
    var (high, _) = Pile(world, "game:coke", 4, 6);

    int moved = ItemChargingBox.TakeFromPile(world.World, box, pos, out _);

    Assert.Equal(12, moved);
    Assert.Equal(0, world.World.BlockAccessor.GetBlock(pos.UpCopy()).Id);
    Assert.Equal(8, low.inventory[0].StackSize);
  }

  // Fails when a box takes a second material from a pile (mutant: the same-material check dropped) or the refusal
  // is not the other-material code.
  [Fact]
  public void A_box_of_coke_refuses_a_pile_of_charcoal() {
    var (world, box) = Stocked();
    ItemChargingBox.Fill(
      world.World,
      box,
      new DummySlot(Stack(world, "game:coke", 3)),
      out _
    );
    var (pile, pos) = Pile(world, "game:charcoal", 16);

    int moved = ItemChargingBox.TakeFromPile(
      world.World,
      box,
      pos,
      out string? failure
    );

    Assert.Equal(0, moved);
    Assert.Equal("iiex-chargingbox-othermaterial", failure);
    Assert.Equal(16, pile.inventory[0].StackSize);
  }

  // Fails when a box takes coal the furnace does not charge (mutant: IsStock true).
  [Fact]
  public void A_box_refuses_a_pile_of_coal() {
    var (world, box) = Stocked();
    world.RegisterItem("game:ore-bituminouscoal");
    var (pile, pos) = Pile(world, "game:ore-bituminouscoal", 16);

    int moved = ItemChargingBox.TakeFromPile(
      world.World,
      box,
      pos,
      out string? failure
    );

    Assert.Equal(0, moved);
    Assert.Equal("iiex-chargingbox-notstock", failure);
    Assert.Equal(16, pile.inventory[0].StackSize);
  }

  // Fails when a burning pile is taken from (mutant: the IsBurning refusal dropped).
  [Fact]
  public void A_box_refuses_a_burning_pile() {
    var (world, box) = Stocked();
    var (pile, pos) = Pile(world, "game:charcoal", 16);
    ReflectionHelpers.SetField(pile, "burning", true);

    int moved = ItemChargingBox.TakeFromPile(
      world.World,
      box,
      pos,
      out string? failure
    );

    Assert.Equal(0, moved);
    Assert.Equal("iiex-chargingbox-burning", failure);
    Assert.Equal(16, pile.inventory[0].StackSize);
  }

  private static (
    TestPlayer player,
    ItemChargingBox item,
    ItemStack box
  ) Holding(TestWorld world) {
    var item = new ItemChargingBox { ItemId = 778 };
    ((RegistryObject)item).Code = new AssetLocation("iiex:chargingbox");
    world.Register(item);
    TestPlayer player = world.Player();
    var box = new ItemStack(item);
    player.ActiveSlot.Itemstack = box;
    return (player, item, box);
  }

  private static EnumHandHandling Click(
    TestPlayer player,
    ItemChargingBox item,
    BlockPos at
  ) {
    var handling = EnumHandHandling.NotHandled;
    item.OnHeldInteractStart(
      player.ActiveSlot,
      player.Entity,
      new BlockSelection { Position = at, Face = BlockFacing.UP },
      null,
      true,
      ref handling
    );
    return handling;
  }

  // Fails when the box's right-click on a pile takes nothing or leaves the click to vanilla (mutant: the coal pile
  // branch of OnHeldInteractStart dropped).
  [Fact]
  public void Right_clicking_a_coal_pile_with_a_box_fills_it_and_claims_the_click() {
    var (world, _) = Stocked();
    var (pile, pos) = Pile(world, "game:coke", 16);
    var (player, item, box) = Holding(world);

    EnumHandHandling handling = Click(player, item, pos);

    Assert.Equal(EnumHandHandling.PreventDefault, handling);
    Assert.Equal(12, ItemChargingBox.LoadOf(world.World, box)!.StackSize);
    Assert.Equal(4, pile.inventory[0].StackSize);
  }

  // Fails when a sneaking click takes from the pile (mutant: the ShiftKey guard dropped) - sneaking places the box where
  // the pile's top takes it, and leaves the click to vanilla where it does not.
  [Fact]
  public void A_sneaking_click_on_a_coal_pile_takes_nothing() {
    var (world, _) = Stocked();
    var (pile, pos) = Pile(world, "game:coke", 16);
    var (player, item, box) = Holding(world);
    player.Entity.Controls.ShiftKey = true;
    world.World.GetBlock(700).SideSolid = new SmallBoolArray(0);

    Click(player, item, pos);

    Assert.Null(ItemChargingBox.LoadOf(world.World, box));
    Assert.Equal(16, pile.inventory[0].StackSize);
  }

  private static void AssertSounded(
    TestWorld world,
    AssetLocation sound,
    IPlayer player,
    int times
  ) => HandSounds.AssertSounded(world.World, sound, player, times);

  private static int SoundsPlayed(TestWorld world) =>
    world
      .World.ReceivedCalls()
      .Count(c => c.GetMethodInfo().Name == "PlaySoundAt");

  // Fails when a take from a pile plays its sound to everyone, the taking player included (the player left out of the
  // call), or plays none.
  [Fact]
  public void A_take_from_a_pile_sounds_for_the_others_with_the_player_passed() {
    var (world, _) = Stocked();
    var (_, pos) = Pile(world, "game:coke", 16);
    var (player, item, _) = Holding(world);

    Click(player, item, pos);

    AssertSounded(world, IiexSounds.CharcoalPile, player.Player, 1);
  }

  // Fails when the client sounds a pile the server will give nothing from (mutant: PileHasStock true), or stays silent
  // for one it will take from (mutant: the client branch of the pile click left out). The client moves no stock.
  [Theory]
  [InlineData("game:coke", false, 1)]
  [InlineData("game:ore-bituminouscoal", false, 0)]
  [InlineData("game:coke", true, 0)]
  public void The_client_sounds_a_pile_click_only_for_a_pile_the_server_takes(
    string code,
    bool burning,
    int times
  ) {
    var (world, _) = Stocked();
    world.RegisterItem("game:ore-bituminouscoal");
    var (pile, pos) = Pile(world, code, 16);
    ReflectionHelpers.SetField(pile, "burning", burning);
    var (player, item, box) = Holding(world);
    world.World.Side.Returns(EnumAppSide.Client);

    Click(player, item, pos);

    AssertSounded(world, IiexSounds.CharcoalPile, player.Player, times);
    Assert.Equal(times, SoundsPlayed(world));
    Assert.Null(ItemChargingBox.LoadOf(world.World, box));
    Assert.Equal(16, pile.inventory[0].StackSize);
  }

  // Fails when a fill from the off hand is silent or sounds the filling player too, or sounds the wrong stock (metal
  // sounds as an ingot pile, the rest as a coal pile).
  [Theory]
  [InlineData("game:coke", false)]
  [InlineData("iiex:pig", true)]
  public void A_fill_from_the_off_hand_sounds_by_its_stock_with_the_player_passed(
    string code,
    bool ingot
  ) {
    var (world, _) = Stocked();
    var (player, item, _) = Holding(world);
    player.OffHandSlot.Itemstack = Stack(world, code, 5);

    Click(player, item, new BlockPos(0, 0, 0));

    AssertSounded(
      world,
      ingot ? ExSounds.Ingot : IiexSounds.CharcoalPile,
      player.Player,
      1
    );
  }

  // Fails when the client sounds an off-hand fill the server will refuse (a stack that is no stock), or none it takes.
  [Theory]
  [InlineData("game:coke", 1)]
  [InlineData("game:ore-bituminouscoal", 0)]
  public void The_client_sounds_an_off_hand_fill_only_where_the_box_has_room(
    string code,
    int times
  ) {
    var (world, _) = Stocked();
    world.RegisterItem("game:ore-bituminouscoal");
    var (player, item, box) = Holding(world);
    player.OffHandSlot.Itemstack = Stack(world, code, 5);
    world.World.Side.Returns(EnumAppSide.Client);

    Click(player, item, new BlockPos(0, 0, 0));

    Assert.Equal(times, SoundsPlayed(world));
    Assert.Null(ItemChargingBox.LoadOf(world.World, box));
    Assert.Equal(5, player.OffHandSlot.StackSize);
  }

  // Fails when the prefix lets the pile take the coal to the hand with a box held (mutant: the box test dropped).
  [Fact]
  public void The_coal_piles_own_take_is_skipped_for_a_box_in_hand() {
    var (world, _) = Stocked();
    var (player, _, _) = Holding(world);
    bool result = true;

    bool runOriginal = CoalPileBoxPatch.Prefix(player.Player, ref result);

    Assert.False(runOriginal);
    Assert.False(result);
  }

  // Fails when the prefix skips the pile's take for any held item (mutant: the box test replaced by true).
  [Fact]
  public void The_coal_piles_own_take_stands_for_an_empty_hand() {
    var (world, _) = Stocked();
    TestPlayer player = world.Player();
    bool result = true;

    bool runOriginal = CoalPileBoxPatch.Prefix(player.Player, ref result);

    Assert.True(runOriginal);
    Assert.True(result);
  }

  // Fails when a sneaking player with a box loses the pile's take (mutant: the ShiftKey test dropped).
  [Fact]
  public void The_coal_piles_own_take_stands_for_a_sneaking_player_with_a_box() {
    var (world, _) = Stocked();
    var (player, _, _) = Holding(world);
    player.Entity.Controls.ShiftKey = true;
    bool result = true;

    bool runOriginal = CoalPileBoxPatch.Prefix(player.Player, ref result);

    Assert.True(runOriginal);
  }

  // Fails when the prefix names another block or method than the vanilla pile's block interaction.
  [Fact]
  public void The_prefix_targets_the_coal_piles_block_interaction() {
    HarmonyPatch patch =
      typeof(CoalPileBoxPatch).GetCustomAttribute<HarmonyPatch>()!;

    Assert.Equal(typeof(BlockCoalPile), patch.info.declaringType);
    Assert.Equal(
      nameof(BlockCoalPile.OnBlockInteractStart),
      patch.info.methodName
    );
  }

  // Fails when the room ignores the box's other forms (mutant: RoomFor measures loads[0] alone), a whole stack goes in past
  // the measure (mutant: take not capped by room), or a box of coke takes metal (mutant: the metal clause dropped).
  [Fact]
  public void A_box_of_metal_takes_any_mix_of_scrap_by_units_and_stops_at_its_measure() {
    var (world, box) = Stocked();
    ItemChargingBox.Fill(
      world.World,
      box,
      new DummySlot(Stack(world, "iiex:pig", 9)),
      out _
    );
    var bits = new DummySlot(Stack(world, "game:metalbit-iron", 50));

    int moved = ItemChargingBox.Fill(
      world.World,
      box,
      bits,
      out string? failure
    );

    Assert.Equal(15, moved);
    Assert.Null(failure);
    Assert.Equal(35, bits.StackSize);
    Assert.Equal(750, ItemChargingBox.MeasuredIn(world.World, box));
    Assert.Equal(2, ItemChargingBox.FullLoads(world.World, box)!.Count);

    Assert.Equal(0, ItemChargingBox.Fill(world.World, box, bits, out failure));
    Assert.Equal("iiex-chargingbox-full", failure);

    var coke = new DummySlot(Stack(world, "game:coke", 5));
    Assert.Equal(0, ItemChargingBox.Fill(world.World, box, coke, out failure));
    Assert.Equal("iiex-chargingbox-othermaterial", failure);

    var cokeBox = new ItemStack(
      world.World.GetItem(new AssetLocation("iiex:chargingbox"))
    );
    ItemChargingBox.Fill(
      world.World,
      cokeBox,
      new DummySlot(Stack(world, "game:coke", 5)),
      out _
    );
    var pigs = new DummySlot(Stack(world, "iiex:pig", 1));
    Assert.Equal(
      0,
      ItemChargingBox.Fill(world.World, cokeBox, pigs, out failure)
    );
    Assert.Equal("iiex-chargingbox-othermaterial", failure);
  }

  // Fails when a mixed box loses its second form on the way to the tank or the placed box (mutant: Empty leaves "mix"
  // behind, or Store writes the first load only).
  [Fact]
  public void A_mixed_box_keeps_every_load_until_it_is_emptied() {
    var (world, box) = Stocked();
    ItemChargingBox.Fill(
      world.World,
      box,
      new DummySlot(Stack(world, "iiex:pig", 4)),
      out _
    );
    ItemChargingBox.Fill(
      world.World,
      box,
      new DummySlot(Stack(world, "game:metalbit-iron", 10)),
      out _
    );

    var loads = ItemChargingBox.LoadsOf(world.World, box);

    Assert.Equal([4, 10], loads.Select(l => l.StackSize));
    Assert.Equal(350, ItemChargingBox.MeasuredIn(world.World, box));
    Assert.Null(ItemChargingBox.FullLoads(world.World, box));
    ItemChargingBox.Empty(box);
    Assert.Empty(ItemChargingBox.LoadsOf(world.World, box));
    ItemChargingBox.Fill(
      world.World,
      box,
      new DummySlot(Stack(world, "iiex:pig", 1)),
      out _
    );
    Assert.Equal(
      [1],
      ItemChargingBox.LoadsOf(world.World, box).Select(l => l.StackSize)
    );
  }
}

/// <summary>A right-click with the charging box on vanilla's ground storage holding pigs, in the order the game asks
/// the block and the held item.</summary>
[Collection(IiexWorldCollection.Name)]
public class ChargingBoxPigPileTests(IiexWorld shared)
  : IClassFixture<IiexWorld> {
  private const string HarmonyId = "iiextest.pigpile";

  private readonly TestWorld _world = shared.World;
  private readonly BlockPos _floor = shared.Cell();

  private ItemStack Of(string code, int size = 1) {
    Item item = _world.World.GetItem(new AssetLocation(code))!;
    ReflectionHelpers.SetField(item, "api", _world.Api);
    return new ItemStack(item, size);
  }

  // Fails when the pile hands a pig to the player (prefix returns true), is not read, or keeps its old height
  // (DetermineStorageProperties dropped).
  [Fact]
  public void A_click_moves_ten_pigs_into_the_box_and_none_into_the_inventory() {
    Block storage = _world.World.GetBlock(new AssetLocation("groundstorage"));
    ReflectionHelpers.SetField(storage, "api", _world.Api);
    storage.OnLoaded(_world.Api);
    _world.Accessor.MapSizeY.Returns(256);
    BlockPos pos = _floor.UpCopy();
    var pile = new BlockEntityGroundStorage { Pos = pos, Block = storage };
    _world.Place(pos, storage, pile);
    _world.Initialize(pile);
    ItemStack pigs = Of("iiex:pig", 128);
    pile.Inventory[0].Itemstack = pigs;
    pile.DetermineStorageProperties(null);
    float full = pile.GetCollisionBoxes()[0].Y2;
    TestPlayer player = _world.Player("pigpile", "Pigpile");
    ItemStack box = Of("iiex:chargingbox");
    player.Hold(box);
    var sel = new BlockSelection {
      Position = pos.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
    };

    var harmony = new Harmony(HarmonyId);
    try {
      harmony.CreateClassProcessor(typeof(GroundPileBoxPatch)).Patch();
      Assert.False(
        storage.OnBlockInteractStart(_world.World, player.Player, sel)
      );
      player.UseHeld(
        pos,
        null,
        sel.HitPosition,
        BlockFacing.UP,
        false,
        false,
        0f
      );
    } finally {
      harmony.UnpatchAll(HarmonyId);
    }

    Assert.Equal(10, ItemChargingBox.LoadOf(_world.World, box)!.StackSize);
    Assert.Equal(118, pile.Inventory[0].StackSize);
    Assert.DoesNotContain(
      player.Hotbar,
      s => s.Itemstack?.Collectible.Code.Path == "pig"
    );
    Assert.True(pile.GetCollisionBoxes()[0].Y2 < full);
  }
}
