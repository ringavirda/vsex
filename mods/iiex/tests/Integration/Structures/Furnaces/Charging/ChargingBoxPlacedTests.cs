using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The charging box standing on the ground: placed from the hand, filled with stock in the hand, picked up
/// with its load.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class ChargingBoxPlacedTests {
  private static readonly BlockPos Floor = new(5, 5, 5);
  private static readonly BlockPos Cell = new(5, 6, 5);

  private static (
    TestWorld world,
    ItemStack box,
    Block empty,
    Block loaded
  ) Stocked() {
    var world = new TestWorld();
    world.RegisterItem("game:coke");
    world.RegisterItem("iiex:burden");
    Item item = world.RegisterItem("iiex:chargingbox");
    Block stone = TestBlocks.Configure(new Block(), "game:rock-granite", 900);
    stone.SideSolid = new SmallBoolArray(0x3F);
    world.Place(Floor, stone);
    int id = 901;
    Block empty = null!;
    Block loaded = null!;
    foreach (string side in new[] { "n", "e", "s", "w" }) {
      Block e = PlacedBlock("empty", side, id++);
      Block l = PlacedBlock("loaded", side, id++);
      world.Register(e);
      world.Register(l);
      if (side == "n")
        (empty, loaded) = (e, l);
    }
    return (world, new ItemStack(item), empty, loaded);
  }

  private static Block PlacedBlock(string state, string side, int id) =>
    TestBlocks.Configure(
      new BlockChargingBoxPlaced(),
      $"iiex:chargingbox-placed-{state}-{side}",
      id,
      ("state", state),
      ("side", side)
    );

  private static (IPlayer player, DummySlot hand) PlayerWith(ItemStack? held) {
    var hand = new DummySlot(held);
    var player = Substitute.For<IPlayer>();
    player.InventoryManager.ActiveHotbarSlot.Returns(hand);
    return (player, hand);
  }

  private static BlockSelection Top(BlockPos pos, BlockFacing face) =>
    new() { Position = pos, Face = face };

  // Fails when the target accepts a side face (mutant: the UP face check dropped) or a floor that is not solid on top
  // (mutant: the SideSolid check dropped), or a cell that is taken (mutant: the Replaceable check dropped).
  [Fact]
  public void A_box_stands_on_the_top_of_a_solid_block_with_free_air_above() {
    var (world, _, _, _) = Stocked();

    Assert.Equal(
      Cell,
      BlockChargingBoxPlaced.Target(world.World, Top(Floor, BlockFacing.UP))
    );
    Assert.Null(
      BlockChargingBoxPlaced.Target(world.World, Top(Floor, BlockFacing.NORTH))
    );

    Block air = TestBlocks.Configure(new Block(), "game:air", 0);
    air.Replaceable = 9999;
    Block hollow = TestBlocks.Configure(new Block(), "game:hollow", 903);
    hollow.SideSolid = new SmallBoolArray(0);
    world.Place(new BlockPos(8, 5, 8), hollow);
    Assert.Null(
      BlockChargingBoxPlaced.Target(
        world.World,
        Top(new BlockPos(8, 5, 8), BlockFacing.UP)
      )
    );

    Block full = TestBlocks.Configure(new Block(), "game:rock-granite", 900);
    full.Replaceable = 0;
    world.Place(Cell, full);
    Assert.Null(
      BlockChargingBoxPlaced.Target(world.World, Top(Floor, BlockFacing.UP))
    );
  }

  // Fails when Place drops the box's load (mutant: be.Set stores a bare box) - the pick-up would give back an empty box.
  [Fact]
  public void A_placed_loaded_box_keeps_its_load_and_is_drawn_loaded() {
    var (world, box, _, loaded) = Stocked();
    ItemChargingBox.Fill(
      world.World,
      box,
      new DummySlot(
        new ItemStack(world.World.GetItem(new AssetLocation("game:coke")), 5)
      ),
      out _
    );
    var be = new BlockEntityChargingBoxPlaced();
    world.Place(Cell, loaded, be);
    be.Set(box);

    Assert.Equal(5, ItemChargingBox.LoadOf(world.World, be.Box)!.StackSize);
    Assert.Equal(loaded.Id, world.World.BlockAccessor.GetBlock(Cell).Id);
  }

  // Fails when a stocked hand fills nothing (mutant: Interact returns before Fill) or fills past the measure.
  [Fact]
  public void Stock_in_the_hand_fills_the_placed_box_to_its_measure() {
    var (world, box, empty, _) = Stocked();
    var be = new BlockEntityChargingBoxPlaced();
    world.Place(Cell, empty, be);
    world.Attach(be);
    be.Set(box);
    Item coke = world.World.GetItem(new AssetLocation("game:coke"));
    var (player, hand) = PlayerWith(new ItemStack(coke, 30));

    Assert.True(be.Interact(player));

    Assert.Equal(12, ItemChargingBox.LoadOf(world.World, be.Box)!.StackSize);
    Assert.Equal(18, hand.StackSize);
  }

  // Fails when a click on the block no longer reaches the box (mutant: the "box" rule answers Pass).
  [Fact]
  public void A_click_on_the_placed_block_fills_its_box() {
    var (world, box, empty, _) = Stocked();
    var be = new BlockEntityChargingBoxPlaced();
    world.Place(Cell, empty, be);
    world.Attach(be);
    be.Set(box);
    Item coke = world.World.GetItem(new AssetLocation("game:coke"));
    var (player, hand) = PlayerWith(new ItemStack(coke, 30));

    Assert.True(
      empty.OnBlockInteractStart(world.World, player, Top(Cell, BlockFacing.UP))
    );

    Assert.Equal(18, hand.StackSize);
  }

  // Fails when the first fill leaves the block drawn empty (mutant: ShowLoad exchanges nothing).
  [Fact]
  public void The_first_fill_redraws_the_block_loaded() {
    var (world, box, empty, loaded) = Stocked();
    var be = new BlockEntityChargingBoxPlaced();
    world.Place(Cell, empty, be);
    world.Attach(be);
    be.Set(box);
    Item coke = world.World.GetItem(new AssetLocation("game:coke"));
    var (player, _) = PlayerWith(new ItemStack(coke, 30));

    be.Interact(player);

    Assert.Equal(loaded.Id, world.World.BlockAccessor.GetBlock(Cell).Id);
  }

  // Fails when a hand with a stack that is not stock changes the box (mutant: the stock check in Fill removed).
  [Fact]
  public void A_hand_without_stock_leaves_the_placed_box_empty() {
    var (world, box, empty, _) = Stocked();
    world.RegisterItem("game:stick");
    var be = new BlockEntityChargingBoxPlaced();
    world.Place(Cell, empty, be);
    world.Attach(be);
    be.Set(box);
    Item stick = world.World.GetItem(new AssetLocation("game:stick"));
    var (player, hand) = PlayerWith(new ItemStack(stick, 3));

    be.Interact(player);

    Assert.Null(ItemChargingBox.LoadOf(world.World, be.Box));
    Assert.Equal(3, hand.StackSize);
  }

  // Fails when an empty hand does not take the box up with its load (mutant: TakeUp gives a fresh box) or leaves the
  // block standing.
  [Fact]
  public void An_empty_hand_picks_the_box_up_with_its_load() {
    var (world, box, empty, _) = Stocked();
    var be = new BlockEntityChargingBoxPlaced();
    world.Place(Cell, empty, be);
    world.Attach(be);
    Item coke = world.World.GetItem(new AssetLocation("game:coke"));
    ItemChargingBox.Fill(
      world.World,
      box,
      new DummySlot(new ItemStack(coke, 7)),
      out _
    );
    be.Set(box);
    var (player, _) = PlayerWith(null);
    ItemStack? given = null;
    player
      .InventoryManager.TryGiveItemstack(Arg.Any<ItemStack>(), Arg.Any<bool>())
      .Returns(call => {
        given = call.Arg<ItemStack>();
        given.StackSize = 0;
        return true;
      });

    Assert.True(be.Interact(player));

    Assert.NotNull(given);
    Assert.Equal(7, ItemChargingBox.LoadOf(world.World, given)!.StackSize);
    Assert.Equal(0, world.World.BlockAccessor.GetBlock(Cell).Id);
  }

  // Fails when Shift with an empty hand does not take the box up (mutant: the ShiftKey test dropped), hands back a
  // fresh load (mutant: Empty not called) or leaves it drawn loaded (mutant: ShowEmpty exchanges nothing).
  [Fact]
  public void Shift_with_an_empty_hand_takes_the_load_back_and_leaves_the_box() {
    var (world, box, _, loaded) = Stocked();
    var be = new BlockEntityChargingBoxPlaced();
    world.Place(Cell, loaded, be);
    world.Attach(be);
    Item coke = world.World.GetItem(new AssetLocation("game:coke"));
    ItemChargingBox.Fill(
      world.World,
      box,
      new DummySlot(new ItemStack(coke, 7)),
      out _
    );
    be.Set(box);
    TestPlayer player = world.Player();
    player.Entity.Controls.ShiftKey = true;

    Assert.True(be.Interact(player.Player));

    ItemStack given = Assert.Single(
      player.Hotbar.Select(slot => slot.Itemstack).OfType<ItemStack>()
    );
    Assert.Equal(7, given.StackSize);
    Assert.Equal(coke, given.Collectible);
    Assert.NotNull(be.Box);
    Assert.Null(ItemChargingBox.LoadOf(world.World, be.Box));
    Assert.Equal(
      "empty",
      world.World.BlockAccessor.GetBlock(Cell).Variant["state"]
    );
  }

  // Fails when a broken placed box drops a bare box (mutant: GetDrops returns new ItemStack of the item).
  [Fact]
  public void A_broken_placed_box_drops_the_box_with_its_load() {
    var (world, box, empty, loaded) = Stocked();
    var be = new BlockEntityChargingBoxPlaced();
    world.Place(Cell, loaded, be);
    Item coke = world.World.GetItem(new AssetLocation("game:coke"));
    ItemChargingBox.Fill(
      world.World,
      box,
      new DummySlot(new ItemStack(coke, 12)),
      out _
    );
    be.Set(box);

    ItemStack[] drops = ((BlockChargingBoxPlaced)loaded).GetDrops(
      world.World,
      Cell,
      null
    );

    Assert.Single(drops);
    Assert.Equal(12, ItemChargingBox.LoadOf(world.World, drops[0])!.StackSize);
  }

  // Fails when the box stands one way whatever the player's side (mutant: Place always takes BlockFacing.NORTH).
  [Theory]
  [InlineData(0, -3, "s")]
  [InlineData(0, 3, "n")]
  [InlineData(3, 0, "w")]
  [InlineData(-3, 0, "e")]
  public void A_placed_box_takes_the_side_vanilla_gives_its_player(
    int dx,
    int dz,
    string side
  ) {
    var (world, box, _, _) = Stocked();
    world.World.Side.Returns(EnumAppSide.Server);
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(
      Floor.X + 0.5 + dx,
      Floor.Y + 1.5,
      Floor.Z + 0.5 + dz
    );
    var sel = new BlockSelection {
      Position = Floor.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };

    BlockChargingBoxPlaced.Place(world.World, Cell, box, player.Player, sel);

    Assert.Equal(
      $"iiex:chargingbox-placed-empty-{side}",
      world.World.BlockAccessor.GetBlock(Cell).Code.ToString()
    );
  }

  // Fails when the first fill turns the box to the north (mutant: ShowLoad takes "n" for the side).
  [Fact]
  public void A_filled_box_keeps_the_side_it_faces() {
    var (world, box, _, _) = Stocked();
    Block west = world.World.GetBlock(
      new AssetLocation("iiex:chargingbox-placed-empty-w")
    );
    var be = new BlockEntityChargingBoxPlaced();
    world.Place(Cell, west, be);
    world.Attach(be);
    be.Set(box);
    Item coke = world.World.GetItem(new AssetLocation("game:coke"));
    var (player, _) = PlayerWith(new ItemStack(coke, 30));

    be.Interact(player);

    Assert.Equal(
      "iiex:chargingbox-placed-loaded-w",
      world.World.BlockAccessor.GetBlock(Cell).Code.ToString()
    );
  }

  // Fails when a turned box keeps the north box (mutant: Turned returns the north box for every angle): the long
  // 0.62 side must run across the facing, along x for north and south and along z for east and west.
  [Theory]
  [InlineData("n", true)]
  [InlineData("e", false)]
  [InlineData("s", true)]
  [InlineData("w", false)]
  public void A_turned_boxes_long_side_runs_across_its_facing(
    string side,
    bool alongX
  ) {
    JObject def = BlockChargingBoxPlaced.Definitions("iiex").Single().ToJson();

    foreach (string key in new[] { "collisionboxByType", "selectionboxByType" }) {
      JToken box = def[key]![$"*-{side}"]!;
      float dx = box["x2"]!.Value<float>() - box["x1"]!.Value<float>();
      float dz = box["z2"]!.Value<float>() - box["z1"]!.Value<float>();
      Assert.Equal(alongX ? 0.6188f : 0.55f, dx, 3);
      Assert.Equal(alongX ? 0.55f : 0.6188f, dz, 3);
    }
  }

  // Fails when a state variant is not turned with the box (mutant: the loaded shapes keep rotateY 0).
  [Fact]
  public void Every_state_turns_its_shape_with_the_facing() {
    JObject def = BlockChargingBoxPlaced.Definitions("iiex").Single().ToJson();

    Assert.Equal(270, (int)def["shapebytype"]!["*-loaded-e"]!["rotateY"]!);
    Assert.Equal(90, (int)def["shapebytype"]!["*-empty-w"]!["rotateY"]!);
  }

  private static AssetLocation[] SoundsPlayed(TestWorld world) =>
    world
      .World.ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == nameof(IWorldAccessor.PlaySoundAt))
      .Select(c => (AssetLocation)c.GetArguments()[0]!)
      .ToArray();

  // Fails when standing the box plays nothing (mutant: Place without the PlayAt) or plays another sound than the
  // block's own place sound (mutant: a literal code in its stead).
  [Fact]
  public void Placing_the_box_plays_the_blocks_place_sound() {
    var (world, box, empty, _) = Stocked();
    empty.Sounds = new BlockSounds {
      Place = new SoundAttributes {
        Location = new AssetLocation("game:sounds/block/chute"),
      },
    };
    world.World.Side.Returns(EnumAppSide.Server);

    BlockChargingBoxPlaced.Place(world.World, Cell, box, null, null);

    Assert.Equal(
      ["game:sounds/block/chute"],
      SoundsPlayed(world).Select(s => s.ToString())
    );
  }

  // Fails when the box's def keeps the anvil sounds for its place sound (mutant: .MetalSounds() back).
  [Fact]
  public void The_boxs_place_sound_is_the_chutes() {
    JObject def = BlockChargingBoxPlaced.Definitions("iiex").Single().ToJson();

    Assert.Equal("game:block/chute", (string?)def["sounds"]!["place"]);
  }

  // Fails when a fill plays another sound than the pile of its stock (mutant: the two codes swapped, or either
  // changed).
  [Theory]
  [InlineData("game:coke", "game:sounds/block/charcoal")]
  [InlineData("iiex:pig", "game:sounds/block/ingot")]
  [InlineData("game:metalbit-iron", "game:sounds/block/ingot")]
  public void A_fill_plays_the_sound_vanilla_plays_for_that_stock(
    string stock,
    string expected
  ) {
    var (world, box, empty, _) = Stocked();
    Item item = world.RegisterItem(stock);
    if (stock != "game:coke") {
      item.Attributes = new JsonObject(JToken.Parse("{ materialUnits: 5 }"));
      item.CombustibleProps = new CombustibleProperties { SmeltedRatio = 20 };
    }
    var be = new BlockEntityChargingBoxPlaced();
    world.Place(Cell, empty, be);
    world.Attach(be);
    be.Set(box);
    var (player, _) = PlayerWith(new ItemStack(item, 3));

    be.Interact(player);

    Assert.Equal([expected], SoundsPlayed(world).Select(s => s.ToString()));
  }
}
