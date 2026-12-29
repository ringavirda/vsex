using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Storage.BlockEntities;
using IronIndustryExpanded.BlockStructures.Storage.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The storage rack: a row of cells filled by length, worked from any of them. Pins that its cells
/// come off its own footprint, that a click on any cell works the whole rack, and that breaking it
/// gives the contents back, against the shipped catalogue.
/// </summary>
[Collection(StorageRackCollection.Name)]
public class StorageRackTests {
  #region Harness

  private const string Rod = "iiex:stock-pile2";
  private const string Slab = "iiex:stock-pile4";
  private const string CastSlab = "iiex:caststock-slab";

  public StorageRackTests() {
    // The real file, read off the source tree: this is the data the game loads.
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "config",
      "bayoccupancy",
      "storagerack.json"
    );
    BayOccupancyLoader.Load([(path, File.ReadAllText(path))]);
  }

  private static ExBlockDef Def() =>
    BlockStorageRack.Definitions("iiex").Single();

  /// <summary>A rack block wearing the shipped definition's attributes.</summary>
  private static BlockStorageRack BlockFor(string side) {
    var block = TestBlocks.Configure(
      new BlockStorageRack(),
      $"iiex:storage-rack-{side}",
      200,
      ("side", side)
    );
    block.Attributes = new JsonObject((JObject)Def().ToJson()["attributes"]!);
    return block;
  }

  private static (BlockEntityStorageRack Rack, TestWorld World) Rack(
    string side = "n"
  ) {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    foreach (string code in new[] { Rod, Slab, CastSlab, "game:stone-granite" })
      world.RegisterItem(code);

    var pos = new BlockPos(0, 1, 0);
    var be = new BlockEntityStorageRack { Pos = pos, Block = BlockFor(side) };
    world.Place(pos, be.Block, be);
    world.Attach(be);
    return (be, world);
  }

  private static ItemSlot Holding(
    TestWorld world,
    string code,
    int count = 1
  ) =>
    new DummySlot(
      new ItemStack(world.World.GetItem(new AssetLocation(code))!, count)
    );

  /// <summary>A player holding <paramref name="held"/>, or nothing.</summary>
  private static IPlayer Player(ItemSlot? held = null) {
    ItemSlot slot = held ?? new DummySlot();
    var player = Substitute.For<IPlayer>();
    var entity = Substitute.For<EntityPlayer>();
    entity.RightHandItemSlot.Returns(slot);
    player.Entity.Returns(entity);
    player.InventoryManager.ActiveHotbarSlot.Returns(slot);
    return player;
  }

  #endregion

  #region Textures

  // Fails when the rack's ITexPositionSource lets the shape's texture override the item's own: a racked item with both draws the shape's.
  [Theory]
  [InlineData(true, "iiex:textures/item/own")]
  [InlineData(false, "iiex:textures/item/shape")]
  public void A_racked_item_takes_its_own_texture_before_its_shapes(
    bool ownTexture,
    string expected
  ) {
    var (rack, world) = Rack();
    TextureSourceProbe.Arm(world.ClientApi);
    TextureSourceProbe.Dress(
      world.World.GetItem(new AssetLocation(Rod))!,
      ownTexture
    );
    Assert.True(rack.TryLay(Holding(world, Rod)));

    ClientTwin.Stand(world, rack);

    Assert.Equal(
      new AssetLocation(expected),
      TextureSourceProbe.Resolved(world.ClientApi)
    );
  }

  private static int HeatTexturesAsked(TestWorld world, int band) =>
    world
      .ClientApi.BlockTextureAtlas.ReceivedCalls()
      .Select(c => c.GetArguments().FirstOrDefault())
      .OfType<AssetLocation>()
      .Count(a => a.Domain == "exlib" && a.Path.EndsWith($"-{band}"));

  // Fails when a hot racked item is meshed cold (mutant: the band out of ItemMesh), or a cooled one is not meshed
  // again (mutant: the tick compares no band).
  [Fact]
  public void A_hot_racked_item_is_heated_and_drawn_again_as_it_cools() {
    var (rack, world) = Rack();
    TextureSourceProbe.Arm(world.ClientApi);
    TextureSourceProbe.Dress(
      world.World.GetItem(new AssetLocation(Rod))!,
      true
    );
    ItemSlot held = Holding(world, Rod);
    held.Itemstack!.Collectible.SetTemperature(
      world.World,
      held.Itemstack,
      900f
    );
    Assert.True(rack.TryLay(held));
    int band = HeatGlow.Band(900f);

    ClientTwin twin = ClientTwin.Stand(world, rack)[0];
    var drawn = (BlockEntityStorageRack)twin.Twin;

    Assert.True(HeatTexturesAsked(world, band) > 0);
    int Dirtied() =>
      world
        .ClientApi.World.BlockAccessor.ReceivedCalls()
        .Count(c => c.GetMethodInfo().Name == "MarkBlockDirty");
    int before = Dirtied();
    twin.Frames(1.1f, 1);
    Assert.Equal(before, Dirtied());

    ItemStack racked = drawn.Loads[0].Stack;
    racked.Collectible.SetTemperature(drawn.Api.World, racked, 20f);
    world.ClientApi.BlockTextureAtlas.ClearReceivedCalls();
    twin.Frames(1.1f, 1);

    Assert.Equal(before + 1, Dirtied());
    Assert.Equal(0, HeatTexturesAsked(world, band));
  }

  #endregion

  #region The footprint is the capacity

  [Fact]
  public void The_footprint_reserves_two_cells_north_of_the_principal() {
    var cells = ((JArray)Def().ToJson()["attributes"]!["fillerOffsets"]!)
      .Select(o =>
        ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!, (bool)o["allowAttach"]!)
      )
      .OrderBy(c => c.Item3)
      .ToList();

    // The layout is `O # #` running -Z; attachment lets racks stack vertically.
    Assert.Equal([(0, 0, -2, true), (0, 0, -1, true)], cells);
  }

  [Fact]
  public void The_rack_takes_its_cell_count_from_its_own_footprint() {
    // Not a constant: cell count comes from the definition's own footprint.
    var (rack, _) = Rack();

    Assert.Equal(3, rack.Cells);
    Assert.Equal(3, rack.FreeCells);
    Assert.Equal(
      [new Vec3i(0, 0, 0), new Vec3i(0, 0, -1), new Vec3i(0, 0, -2)],
      BlockFor("n").LocalCells
    );
  }

  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_mesh_and_the_footprint_turn_together(string side) {
    int shapeAngle = (int)
      Def().ToJson()["shape"]!["rotateYByType"]![$"*-{side}"]!;
    int footprintAngle = ((BlockFor(side).StructureAngle % 360) + 360) % 360;

    // Declared separately: one on the shape, one on the block.
    Assert.Equal(shapeAngle, footprintAngle);
  }

  #endregion

  #region The three arrangements, on a real rack

  [Fact]
  public void Three_one_cell_stacks_fill_it() {
    var (rack, world) = Rack();

    for (int i = 0; i < 3; i++)
      Assert.True(rack.TryLay(Holding(world, Rod)));

    Assert.Equal(3, rack.Loads.Count);
    Assert.Equal(0, rack.FreeCells);
    Assert.False(rack.TryLay(Holding(world, Rod)));
  }

  [Fact]
  public void A_two_cell_stack_and_a_one_cell_stack_fill_it() {
    var (rack, world) = Rack();

    Assert.True(rack.TryLay(Holding(world, Slab)));
    Assert.True(rack.TryLay(Holding(world, Rod)));

    Assert.Equal([2, 1], rack.Loads.Select(l => l.Run.Length));
    Assert.Equal(0, rack.FreeCells);
    // And no room for another of either.
    Assert.False(rack.TryLay(Holding(world, Rod)));
  }

  [Fact]
  public void One_three_cell_stack_fills_it_on_its_own() {
    var (rack, world) = Rack();

    Assert.True(rack.TryLay(Holding(world, CastSlab)));

    Assert.Equal(3, Assert.Single(rack.Loads).Run.Length);
    Assert.Equal(0, rack.FreeCells);
  }

  [Fact]
  public void A_three_cell_stack_needs_the_whole_rack_free() {
    var (rack, world) = Rack();
    Assert.True(rack.TryLay(Holding(world, Rod)));

    Assert.False(rack.TryLay(Holding(world, CastSlab)));
    Assert.Equal(2, rack.FreeCells);
  }

  #endregion

  #region Working it from any cell

  [Fact]
  public void Any_cell_of_a_run_takes_that_run() {
    // Every cell is interactive: any bay gives back the whole run.
    for (int cell = 0; cell < 3; cell++) {
      var (rack, world) = Rack();
      Assert.True(rack.TryLay(Holding(world, CastSlab)));

      ItemStack? taken = rack.TryTake(cell);

      Assert.NotNull(taken);
      Assert.Equal(CastSlab, taken!.Collectible.Code.ToString());
      Assert.Empty(rack.Loads);
    }
  }

  [Fact]
  public void An_empty_cell_gives_nothing_back() {
    var (rack, world) = Rack();
    Assert.True(rack.TryLay(Holding(world, Rod))); // lands on cell 0

    Assert.Null(rack.TryTake(1));
    Assert.Null(rack.TryTake(2));
    Assert.NotNull(rack.TryTake(0));
  }

  [Theory]
  [InlineData("n", 0, 0, -1)]
  [InlineData("s", 0, 0, 1)]
  [InlineData("e", 1, 0, 0)]
  [InlineData("w", -1, 0, 0)]
  public void A_clicked_world_cell_reads_as_a_cell_of_the_turned_rack(
    string side,
    int dx,
    int dy,
    int dz
  ) {
    // The footprint turns with the block; the offset is rotated back into the rack's own frame.
    BlockStorageRack block = BlockFor(side);
    var principal = new BlockPos(0, 1, 0);

    Assert.Equal(0, block.CellAt(principal, principal));
    Assert.Equal(1, block.CellAt(principal, principal.AddCopy(dx, dy, dz)));
    Assert.Null(
      block.CellAt(principal, principal.AddCopy(-dx * 2, dy, -dz * 2))
    );
  }

  [Fact]
  public void A_click_with_a_held_stack_lays_it_and_an_empty_hand_takes_it_back() {
    // Through the block's own interaction, not through TryLay.
    var (rack, world) = Rack();
    var principal = new BlockPos(0, 1, 0);
    var selection = new BlockSelection { Position = principal };
    ItemSlot held = Holding(world, Rod);

    Assert.True(
      ((BlockStorageRack)rack.Block).OnBlockInteractStart(
        world.World,
        Player(held),
        selection
      )
    );

    Assert.Single(rack.Loads);
    Assert.True(held.Empty); // the piece left the player's hand

    Assert.True(
      ((BlockStorageRack)rack.Block).OnBlockInteractStart(
        world.World,
        Player(),
        selection
      )
    );
    Assert.Empty(rack.Loads);
  }

  // Fails when the rack leaves the press unspent after laying: the held button starts again with an empty hand and
  // takes the load back.
  [Fact]
  public void A_load_laid_by_a_held_button_stays_laid() {
    var (rack, world) = Rack();
    TestPlayer player = world.Player();
    player.Hold(Holding(world, Rod, 3).Itemstack);

    int starts = player.HoldButton(
      new BlockSelection { Position = new BlockPos(0, 1, 0) },
      3f
    );

    Assert.Equal(1, starts);
    Assert.Single(rack.Loads);
    Assert.True(player.ActiveSlot.Empty);
  }

  [Fact]
  public void A_click_on_a_filler_cell_works_the_same_rack() {
    var (rack, world) = Rack();
    var principal = new BlockPos(0, 1, 0);
    var block = (BlockStorageRack)rack.Block;

    Assert.True(
      ((IFillerInteractionTarget)block).OnFillerInteractStart(
        world.World,
        Player(Holding(world, Rod)),
        new BlockSelection { Position = principal },
        principal.AddCopy(0, 0, -2)
      )
    );

    Assert.Single(rack.Loads);
  }

  // Fails when a sneaking click with a block in hand is laid from the principal's own cell, or is no longer laid
  // from a footprint cell.
  [Theory]
  [InlineData(0, false)]
  [InlineData(-2, true)]
  public void Sneaking_with_a_block_lays_nothing_on_the_principal_cell(
    int z,
    bool laid
  ) {
    var (rack, world) = Rack();
    var principal = new BlockPos(0, 1, 0);
    var stock = TestBlocks.Configure(new Block(), Rod, 201);
    IPlayer player = Player(new DummySlot(new ItemStack(stock)));
    player.Entity.Controls.ShiftKey = true;

    bool handled = ((BlockStorageRack)rack.Block).Clicks.Run(
      world.World,
      player,
      new BlockSelection { Position = principal },
      principal.AddCopy(0, 0, z)
    );

    Assert.Equal(laid, handled);
    Assert.Equal(laid ? 1 : 0, rack.Loads.Count);
  }

  #endregion

  #region What it will not hold

  [Fact]
  public void An_item_the_catalogue_does_not_list_is_refused() {
    // A rack is not a chest: it holds what it is told it can hold.
    var (rack, world) = Rack();

    Assert.Null(rack.CellsFor(Holding(world, "game:stone-granite").Itemstack));
    Assert.False(rack.TryLay(Holding(world, "game:stone-granite")));
    Assert.Empty(rack.Loads);
  }

  [Fact]
  public void The_shipped_catalogue_offers_all_three_lengths() {
    // All three arrangements must be reachable through the shipped catalogue.
    var (rack, world) = Rack();

    Assert.Equal(1, rack.CellsFor(Holding(world, Rod).Itemstack));
    Assert.Equal(2, rack.CellsFor(Holding(world, Slab).Itemstack));
    Assert.Equal(3, rack.CellsFor(Holding(world, CastSlab).Itemstack));
  }

  #endregion

  #region Persistence and drops

  [Fact]
  public void The_loads_round_trip_through_the_tree() {
    var (rack, world) = Rack();
    Assert.True(rack.TryLay(Holding(world, Slab)));
    Assert.True(rack.TryLay(Holding(world, Rod)));

    var tree = new TreeAttribute();
    rack.ToTreeAttributes(tree);

    var (reloaded, _) = Rack();
    reloaded.FromTreeAttributes(tree, world.World);

    Assert.Equal(
      rack.Loads.Select(l => (l.Run.Start, l.Run.Length)),
      reloaded.Loads.Select(l => (l.Run.Start, l.Run.Length))
    );
    Assert.Equal(
      [Slab, Rod],
      reloaded.Loads.Select(l => l.Stack.Collectible.Code.ToString())
    );
    Assert.Equal(0, reloaded.FreeCells);
  }

  [Fact]
  public void Breaking_the_rack_gives_everything_back() {
    // A filler reroutes being broken to the principal; any cell breaks the whole rack.
    var (rack, world) = Rack();
    Assert.True(rack.TryLay(Holding(world, Slab)));
    Assert.True(rack.TryLay(Holding(world, Rod)));

    IReadOnlyList<ItemStack> spawned = rack.TakeAll();

    Assert.Equal(
      [Slab, Rod],
      spawned.Select(s => s.Collectible.Code.ToString())
    );
    Assert.Empty(rack.Loads);
    Assert.Equal(3, rack.FreeCells);
  }

  #endregion

  #region Where a piece is drawn

  /// <summary>A piece is centred on the cells it covers.</summary>
  [Theory]
  [InlineData(0, 1, 0f)]
  [InlineData(1, 1, 1f)]
  [InlineData(2, 1, 2f)]
  [InlineData(0, 2, 0.5f)]
  [InlineData(1, 2, 1.5f)]
  [InlineData(0, 3, 1f)]
  public void A_run_is_drawn_over_the_middle_of_the_cells_it_covers(
    int start,
    int length,
    float centre
  ) =>
    Assert.Equal(
      centre,
      BlockEntityStorageRack.CentreOf(new BayRun(start, length)),
      3
    );

  #endregion
}

/// <summary>Serialises the rack cases against the shared <c>BayOccupancyRegistry</c>.</summary>
[CollectionDefinition(Name)]
public class StorageRackCollection {
  public const string Name = "storage-rack";
}
