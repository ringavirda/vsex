using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using HarmonyLib;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A block of a mod's domain whose selection boxes reach past its cell is indexed when it is placed,
/// removed, changed or loads in a chunk, with no call from the block.</summary>
[Collection(ExHarmonyCollection.Name)]
public class CellSplitAutoTests {
  private sealed class Capped : Block {
    public override Cuboidf[] GetSelectionBoxes(
      IBlockAccessor blockAccessor,
      BlockPos pos
    ) =>
      [
        new Cuboidf(0f, 0f, 0f, 1f, 1f, 1f),
        new Cuboidf(0.25f, 0.75f, 0.25f, 0.75f, 1.5f, 0.75f),
      ];
  }

  private sealed class Tall : Block { }

  private static HarmonyFixture Patched() =>
    new("exlibtest.cellsplitauto", typeof(FreeCellReach).Assembly);

  private static Block Made(Block block, string code, int id) =>
    TestBlocks.Configure(block, code, id);

  private static void Place(TestWorld world, Block block, BlockPos pos) {
    world.Accessor.SetBlock(block.BlockId, pos);
    block.OnBlockPlaced(world.World, pos);
    RunTasks(world);
  }

  // Every main thread task queued on the server so far; one run again finds nothing waiting.
  private static void RunTasks(TestWorld world) {
    foreach (
      NSubstitute.Core.ICall call in world.Api.Event.ReceivedCalls().ToList()
    )
      if (call.GetMethodInfo().Name == nameof(IEventAPI.EnqueueMainThreadTask))
        ((System.Action)call.GetArguments()[0]!)();
  }

  // Fails when placing a block that overrides its boxes does not index the cell its box reaches into.
  [Fact]
  public void Placing_a_block_indexes_the_cell_its_box_reaches_into() {
    using var fixture = Patched();
    using var world = new TestWorld();
    BlockPos at = new(31000, 5, 0);
    world.Register(Made(new Capped(), "test:capped", 80));

    Place(world, world.World.GetBlock(new AssetLocation("test:capped")), at);

    Assert.Equal([at], FreeCellReach.OwnersOf(at.UpCopy()));
    FreeCellReach.Forget(at);
  }

  // Fails when a static box taller than its cell is not found without an override.
  [Fact]
  public void Placing_a_block_with_a_static_overhang_indexes_it() {
    using var fixture = Patched();
    using var world = new TestWorld();
    BlockPos at = new(31100, 5, 0);
    Block tall = Made(new Tall(), "test:tall", 81);
    tall.SelectionBoxes = [new Cuboidf(0f, 0f, 0f, 1f, 2f, 1f)];
    world.Register(tall);

    Place(world, tall, at);

    Assert.Equal([at], FreeCellReach.OwnersOf(at.UpCopy()));
    FreeCellReach.Forget(at);
  }

  // Fails when a box that meets its cell's faces to within float error is taken for one reaching past them.
  [Fact]
  public void A_box_within_float_error_of_its_faces_stays_in_its_cell() {
    using var fixture = Patched();
    using var world = new TestWorld();
    BlockPos at = new(31150, 5, 0);
    Block flush = Made(new Tall(), "test:flush", 87);
    flush.SelectionBoxes = [new Cuboidf(-1.2e-7f, 0f, 0f, 1.0000001f, 1f, 1f)];
    world.Register(flush);

    Place(world, flush, at);

    Assert.Empty(FreeCellReach.OwnersOf(at.AddCopy(-1, 0, 0)));
    Assert.Empty(FreeCellReach.OwnersOf(at.AddCopy(1, 0, 0)));
  }

  // Fails when a block of the game's own domain is judged.
  [Fact]
  public void A_block_of_the_game_domain_is_not_indexed() {
    using var fixture = Patched();
    using var world = new TestWorld();
    BlockPos at = new(31200, 5, 0);
    Block capped = Made(new Capped(), "game:capped", 82);
    world.Register(capped);

    Place(world, capped, at);

    Assert.Empty(FreeCellReach.OwnersOf(at.UpCopy()));
  }

  // Fails when removing the block leaves its reach indexed.
  [Fact]
  public void Removing_a_block_drops_its_index() {
    using var fixture = Patched();
    using var world = new TestWorld();
    BlockPos at = new(31300, 5, 0);
    Block capped = Made(new Capped(), "test:capped", 83);
    world.Register(capped);
    Place(world, capped, at);
    Assert.NotEmpty(FreeCellReach.OwnersOf(at.UpCopy()));

    capped.OnBlockRemoved(world.World, at);

    Assert.Empty(FreeCellReach.OwnersOf(at.UpCopy()));
  }

  // Fails when a block changed into air keeps its index or a changed block is not indexed.
  [Fact]
  public void A_changed_block_is_indexed_and_a_cleared_one_dropped() {
    using var world = new TestWorld();
    BlockPos at = new(31400, 5, 0);
    Block capped = Made(new Capped(), "test:capped", 84);
    world.Register(capped);
    world.Accessor.SetBlock(capped.BlockId, at);

    CellSplitBlocks.Track(world.Api, at);
    RunTasks(world);
    Assert.Equal([at], FreeCellReach.OwnersOf(at.UpCopy()));

    world.Accessor.SetBlock(0, at);
    CellSplitBlocks.Track(world.Api, at);
    Assert.Empty(FreeCellReach.OwnersOf(at.UpCopy()));
  }

  private static IWorldChunk ChunkOf(params (int Index, int Id)[] blocks) {
    var data = Substitute.For<IChunkBlocks>();
    var chunk = Substitute.For<IWorldChunk>();
    chunk.Data.Returns(data);
    HashSet<int> ids = [.. blocks.Select(b => b.Id)];
    data.ContainsBlock(Arg.Any<int>()).Returns(c => ids.Contains(c.Arg<int>()));
    data[Arg.Any<int>()]
      .Returns(c => blocks.FirstOrDefault(b => b.Index == c.Arg<int>()).Id);
    return chunk;
  }

  // Fails when a chunk that loads with an entity-less overhanging block does not index it, at the cell the
  // chunk index and block index give.
  [Fact]
  public void A_loaded_chunk_indexes_its_overhanging_blocks() {
    using var world = new TestWorld();
    Block capped = Made(new Capped(), "test:capped", 85);
    world.Register(capped);
    int size = Vintagestory.API.Config.GlobalConstants.ChunkSize;
    int index = (3 * size + 4) * size + 5;
    IWorldChunk chunk = ChunkOf((index, capped.BlockId));
    BlockPos at = new(1000 * size + 5, 2 * size + 3, 7 * size + 4);
    world.Accessor.SetBlock(capped.BlockId, at);

    int found = CellSplitBlocks.Scan(world.World, 1000, 2, 7, chunk);
    RunTasks(world);

    Assert.Equal(1, found);
    Assert.Equal([at], FreeCellReach.OwnersOf(at.UpCopy()));
    FreeCellReach.Forget(at);
  }

  private sealed class CappedHost : Block, IFillerHost {
    public JsonObject? FillerOffsets => null;

    public override Cuboidf[] GetSelectionBoxes(
      IBlockAccessor blockAccessor,
      BlockPos pos
    ) => [new Cuboidf(0f, 0f, 0f, 1f, 1.5f, 1f)];
  }

  // Fails when a scanned block is asked inside the event, which the server raises before its accessor reads the
  // column (mutants: Wait asks at once; Scan asks a filler host at once).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_loaded_column_is_read_once_its_chunks_stand(bool host) {
    using var world = new TestWorld();
    Block block = Made(
      host ? new CappedHost() : new Capped(),
      "test:capped",
      91
    );
    world.Register(block);
    int size = Vintagestory.API.Config.GlobalConstants.ChunkSize;
    BlockPos at = new(1010 * size + 5, size + 3, 7 * size + 4);
    new CellSplitIndexing().StartServerSide(world.Api);

    world.Api.Event.ChunkColumnLoaded += Raise.Event<ChunkColumnLoadedDelegate>(
      new Vec2i(1010, 7),
      new[] { ChunkOf(), ChunkOf(((3 * size + 4) * size + 5, block.BlockId)) }
    );
    Assert.Empty(FreeCellReach.OwnersOf(at.UpCopy()));
    world.Accessor.SetBlock(block.BlockId, at);
    RunTasks(world);

    Assert.Equal([at], FreeCellReach.OwnersOf(at.UpCopy()));
    FreeCellReach.Forget(at);
  }

  private sealed class Vast(Cuboidf box) : Block {
    public override Cuboidf[] GetSelectionBoxes(
      IBlockAccessor blockAccessor,
      BlockPos pos
    ) => [box, new Cuboidf(0f, 0f, 0f, 1f, 1.5f, 1f)];
  }

  // Fails when a box of any size is walked cell by cell (mutants: no limit in CellsOf; no check of a reversed or
  // a NaN side, whose rows then never end).
  [Theory]
  [InlineData(0f, 513f, 1f, 1f)]
  [InlineData(-600f, 0f, 1f, 1f)]
  [InlineData(0f, 9f, 8f, 8f)]
  [InlineData(0f, float.PositiveInfinity, 1f, 1f)]
  [InlineData(float.NegativeInfinity, float.PositiveInfinity, 1f, 1f)]
  [InlineData(
    float.NegativeInfinity,
    1f,
    float.PositiveInfinity,
    float.PositiveInfinity
  )]
  [InlineData(0f, float.PositiveInfinity, -3f, -3f)]
  [InlineData(0f, float.PositiveInfinity, float.NaN, float.NaN)]
  [InlineData(0f, float.PositiveInfinity, -3f, 1f)]
  public void A_box_over_too_many_cells_is_left_to_its_own(
    float x1,
    float x2,
    float y2,
    float z2
  ) {
    using var fixture = Patched();
    using var world = new TestWorld();
    BlockPos at = new(33000, 5, 0);
    Block vast = Made(
      new Vast(new Cuboidf(x1, 0f, 0f, x2, y2, z2)),
      "test:vast",
      92
    );
    world.Register(vast);

    Place(world, vast, at);

    Assert.Equal([at], FreeCellReach.OwnersOf(at.UpCopy()));
    Assert.Empty(FreeCellReach.OwnersOf(at.AddCopy(-1, 0, 0)));
    Assert.Empty(FreeCellReach.OwnersOf(at.AddCopy(1, 0, 0)));
    FreeCellReach.Forget(at);
  }

  // Fails when the limit takes a box of 512 cells (mutant: < for <=).
  [Theory]
  [InlineData(512f, 1f)]
  [InlineData(8f, 8f)]
  public void A_box_of_512_cells_is_served_to_its_end(float x2, float wide) {
    using var fixture = Patched();
    using var world = new TestWorld();
    BlockPos at = new(34000, 5, 0);
    Block vast = Made(
      new Vast(new Cuboidf(0f, 0f, 0f, x2, wide, wide)),
      "test:vast",
      93
    );
    world.Register(vast);

    Place(world, vast, at);

    int far = (int)wide - 1;
    Assert.Equal(
      [at],
      FreeCellReach.OwnersOf(at.AddCopy((int)x2 - 1, far, far))
    );
    FreeCellReach.Forget(at);
  }

  // Fails when a chunk without any such block is scanned cell by cell, or a block with an entity is handed
  // over twice.
  [Fact]
  public void A_chunk_without_them_indexes_nothing() {
    using var world = new TestWorld();
    Block capped = Made(new Capped(), "test:capped", 86);
    capped.EntityClass = "Anything";
    world.Register(capped);
    IWorldChunk chunk = ChunkOf((0, capped.BlockId));

    Assert.Equal(0, CellSplitBlocks.Scan(world.World, 1100, 0, 0, chunk));
    Assert.Equal(0, CellSplitBlocks.Scan(world.World, 1100, 0, 0, ChunkOf()));
  }

  private sealed class Bare : Block {
    public override void OnBlockPlaced(
      IWorldAccessor world,
      BlockPos blockPos,
      ItemStack byItemStack = null!
    ) { }

    public override Cuboidf[] GetSelectionBoxes(
      IBlockAccessor blockAccessor,
      BlockPos pos
    ) => [new Cuboidf(0f, 0f, 0f, 1f, 2f, 1f)];
  }

  // Fails when a block whose override of OnBlockPlaced never calls the base is left unindexed.
  [Fact]
  public void An_override_without_the_base_call_is_indexed() {
    using var fixture = Patched();
    using var world = new TestWorld();
    FreeCellReachPatch.Overrides.Apply(
      fixture.Harmony,
      world.Api.Logger,
      world.Api.ModLoader
    );
    BlockPos at = new(31500, 5, 0);
    Block bare = Made(new Bare(), "test:bare", 88);
    world.Register(bare);

    Place(world, bare, at);

    Assert.Equal([at], FreeCellReach.OwnersOf(at.UpCopy()));
    bare.OnBlockRemoved(world.World, at);
    FreeCellReach.Forget(at);
  }

  // Fails when the game's accessors that exchange a block are not found, or an exchanged block is not
  // indexed.
  [Fact]
  public void An_exchanged_block_is_indexed() {
    using var world = new TestWorld();
    BlockPos at = new(31600, 5, 0);
    Block capped = Made(new Capped(), "test:capped", 89);
    world.Register(capped);
    world.Accessor.SetBlock(capped.BlockId, at);
    System.Reflection.Assembly.Load("VintagestoryLib");

    System.Type type = FreeCellReachPatch
      .Exchanged.Accessors()
      .Select(m => m.DeclaringType!)
      .First(t => t.Name == "BlockAccessorRelaxed");
    var accessor = (IBlockAccessor)RuntimeHelpers.GetUninitializedObject(type);
    AccessTools.Field(type, "worldAccessor").SetValue(accessor, world.World);
    FreeCellReachPatch.Exchanged.Postfix(accessor, [capped.BlockId, at]);
    RunTasks(world);

    Assert.Equal([at], FreeCellReach.OwnersOf(at.UpCopy()));
    FreeCellReach.Forget(at);
  }

  // Fails when a chunk whose block data holds none of the judged ids is read cell by cell.
  [Fact]
  public void A_chunk_whose_data_lacks_the_ids_is_not_read() {
    using var world = new TestWorld();
    Block capped = Made(new Capped(), "test:capped", 90);
    world.Register(capped);
    IWorldChunk chunk = ChunkOf((0, capped.BlockId));
    chunk.Data.ContainsBlock(Arg.Any<int>()).Returns(false);

    Assert.Equal(0, CellSplitBlocks.Scan(world.World, 1200, 0, 0, chunk));
  }
}
