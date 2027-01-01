using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Migrations;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A chunk column that streams in after the start: the migrator and the healer act once its blocks can be
/// read and set, once a load, and report what really changed.</summary>
public class ColumnSweepTests {
  private const int Size = GlobalConstants.ChunkSize;
  private const string EntityClass = "columnsweep";

  private static readonly BlockPos At = new(3 * Size + 5, 7, 3 * Size + 9, 0);

  private sealed class SweepMove : IBlockCodeMigration {
    public string Name => "column sweep test";

    public IEnumerable<(
      AssetLocation oldCode,
      AssetLocation newCode
    )> GetRemaps(ICoreServerAPI api) =>
      [(new("columnsweep:old"), new("columnsweep:new"))];
  }

  [BlockEntityRegister]
  private sealed class Kept : BlockEntity;

  private sealed class Chest(IInventory inventory)
    : BlockEntity,
      IBlockEntityContainer {
    public IInventory Inventory => inventory;
    public string InventoryClassName => "chest";

    public void DropContents(Vec3d atPos) { }

    public void CheckInventoryClearedMidTick() { }
  }

  private sealed class Recorder : ChunkColumnSweeperModSystem {
    public readonly List<BlockPos> Visited = [];
    public int Entities;
    public int Reported;

    protected override bool BuildWork() => true;

    protected override int VisitCell(
      IBlockAccessor ba,
      BlockPos pos,
      int blockId
    ) {
      Visited.Add(pos);
      return 1;
    }

    protected override int VisitChunkEntities(IWorldChunk chunk) {
      Entities++;
      return 0;
    }

    protected override void OnColumnStreamedIn(
      int chunkX,
      int chunkZ,
      int changed
    ) => Reported += changed;
  }

  private static void Start(
    ChunkColumnSweeperModSystem system,
    TestWorld world,
    int tall = 1
  ) {
    var mod = Substitute.For<Mod>();
    ReflectionHelpers.SetProperty(
      mod,
      nameof(Mod.Info),
      new ModInfo { ModID = "exlib" }
    );
    ReflectionHelpers.SetProperty(system, "Mod", mod);
    system.StartServerSide(world.Api);
    ColumnLoad.RunGame(world.Api, tall);
  }

  // A chunk holding block id at pos, whichever section it is given as.
  private static IServerChunk ChunkOf(
    BlockPos pos,
    int id,
    BlockEntity? entity = null
  ) {
    int index = (pos.Y % Size * Size + pos.Z % Size) * Size + pos.X % Size;
    var data = Substitute.For<IChunkBlocks>();
    data.Length.Returns(Size * Size * Size);
    data[Arg.Any<int>()].Returns(c => c.Arg<int>() == index ? id : 0);
    var chunk = Substitute.For<IServerChunk>();
    chunk.Data.Returns(data);
    chunk.BlockEntities.Returns(
      entity == null
        ? []
        : new Dictionary<BlockPos, BlockEntity> { [pos] = entity }
    );
    return chunk;
  }

  private static void Load(TestWorld world, Block block, IServerChunk chunk) {
    world.UnloadChunkAt(At);
    ColumnLoad.Raise(
      world.Api,
      3,
      3,
      [chunk],
      () => {
        world.Place(At, block);
        world.LoadChunkAt(At);
      }
    );
  }

  private static (TestWorld World, Block Old, Block New) Moved() {
    var world = new TestWorld();
    Block old = TestBlocks.Configure(new Block(), "columnsweep:old", 800);
    Block now = TestBlocks.Configure(new Block(), "columnsweep:new", 801);
    world.Register(old);
    world.Register(now);
    return (world, old, now);
  }

  private static string[] Lines(TestWorld world, string text) =>
    [.. world.Log.Entries.Select(e => e.Message).Where(m => m.Contains(text))];

  // Fails when the migrator acts on ChunkColumnLoaded, before the column takes a block.
  [Fact]
  public void An_old_block_in_a_column_loaded_after_the_start_is_changed() {
    var (world, old, now) = Moved();
    Start(new BlockMigrationModSystem(), world);

    Load(world, old, ChunkOf(At, old.BlockId));

    Assert.Same(now, world.GetBlock(At));
    Assert.Single(Lines(world, "Migrated 1 block"));
  }

  // Fails when VisitCell counts a cell without reading it back.
  [Fact]
  public void A_cell_that_did_not_change_is_not_counted() {
    var (world, old, _) = Moved();
    var system = new BlockMigrationModSystem();
    Start(system, world);
    world.Place(At, old);
    var refusing = Substitute.For<IBlockAccessor>();
    refusing.GetBlock(At).Returns(old);

    Assert.Equal(
      0,
      ReflectionHelpers.Invoke(system, "VisitCell", refusing, At, old.BlockId)
    );
  }

  // Fails when ShouldVisit passes every id, or none.
  [Fact]
  public void The_migrator_looks_only_at_the_ids_a_migration_names() {
    var (world, old, now) = Moved();
    var system = new BlockMigrationModSystem();
    Start(system, world);

    Assert.Equal(
      true,
      ReflectionHelpers.Invoke(system, "ShouldVisit", old.BlockId)
    );
    Assert.Equal(
      false,
      ReflectionHelpers.Invoke(system, "ShouldVisit", now.BlockId)
    );
  }

  // Fails when the entity pass is left out, or runs before the entities have resolved their stacks.
  [Fact]
  public void Old_blocks_in_a_container_far_away_are_changed() {
    var (world, old, now) = Moved();
    Start(new BlockMigrationModSystem(), world);
    var slot = new DummySlot();
    var inventory = Substitute.For<IInventory>();
    inventory
      .GetEnumerator()
      .Returns(_ => new List<ItemSlot> { slot }.GetEnumerator());
    Block box = TestBlocks.Configure(new Block(), "columnsweep:box", 802);
    var chest = new Chest(inventory);

    ColumnLoad.Raise(
      world.Api,
      3,
      3,
      [ChunkOf(At, box.BlockId, chest)],
      () => {
        world.Place(At, box, chest);
        slot.Itemstack = new ItemStack(old, 5);
      }
    );

    Assert.Same(now, slot.Itemstack!.Block);
    Assert.Equal(5, slot.StackSize);
  }

  // Fails when OncePerSession is dropped, or a swept column is not remembered.
  [Fact]
  public void The_migrator_reads_a_column_once_a_session() {
    var (world, old, _) = Moved();
    Start(new BlockMigrationModSystem(), world);
    Load(world, old, ChunkOf(At, old.BlockId));

    IServerChunk again = ChunkOf(At, old.BlockId);
    Load(world, old, again);

    again.DidNotReceive().Unpack();
  }

  // Fails when nothing to migrate still leaves the listener on.
  [Fact]
  public void A_world_with_nothing_to_migrate_gets_no_listener() {
    var world = new TestWorld();
    Start(new BlockMigrationModSystem(), world);

    IServerChunk chunk = ChunkOf(At, 5);
    ColumnLoad.Raise(world.Api, 3, 3, [chunk]);

    world.Api.Event.DidNotReceive().ChunkDirty += Arg.Any<ChunkDirtyDelegate>();
    chunk.DidNotReceive().Unpack();
  }

  // Fails when the healer acts on ChunkColumnLoaded, or skips a column it has seen: an entity can be lost at any
  // load.
  [Fact]
  public void A_block_that_lost_its_entity_is_healed_at_each_load() {
    var world = new TestWorld();
    Block block = TestBlocks.Configure(new Block(), "columnsweep:machine", 803);
    block.EntityClass = EntityClass;
    world.Register(block);
    world.RegisterBlockEntityFactory(EntityClass, () => new Kept());
    world.Api.ClassRegistry.CreateBlockEntity(EntityClass).Returns(new Kept());
    Start(new BlockEntityHealModSystem(), world);

    for (int load = 1; load <= 2; load++) {
      Load(world, block, ChunkOf(At, block.BlockId));
      Assert.IsType<Kept>(world.GetBlockEntity(At));
      Assert.Equal(load, Lines(world, "Recreated 1 orphaned").Length);
      world.Accessor.RemoveBlockEntity(At);
    }
  }

  // Fails when a spawn that gave no entity counts as healed.
  [Fact]
  public void A_spawn_that_gives_no_entity_is_not_healed() {
    var world = new TestWorld();
    Block block = TestBlocks.Configure(new Block(), "columnsweep:machine", 803);
    block.EntityClass = EntityClass;
    var system = new BlockEntityHealModSystem();
    Start(system, world);
    var refusing = Substitute.For<IBlockAccessor>();
    refusing.GetBlock(At).Returns(block);
    refusing.GetBlockEntity(At).Returns((BlockEntity?)null);

    Assert.False(system.HealOrphanAt(refusing, At));
  }

  // Fails when the sweep runs at a lower section, at each section, or at a chunk marked dirty.
  [Fact]
  public void A_column_is_swept_once_when_its_last_section_is_in() {
    var world = new TestWorld();
    var system = new Recorder();
    Start(system, world, tall: 2);
    IServerChunk top = ChunkOf(At, 5);

    ColumnLoad.Raise(world.Api, 3, 3, [ChunkOf(At, 5), top]);
    world.Api.Event.ChunkDirty += Raise.Event<ChunkDirtyDelegate>(
      new Vec3i(3, 1, 3),
      top,
      EnumChunkDirtyReason.MarkedDirty
    );

    Assert.Equal([At, At.UpCopy(Size)], system.Visited);
    Assert.Equal(2, system.Entities);
    Assert.Equal(2, system.Reported);
  }

  // Fails when the column's dimension is dropped.
  [Fact]
  public void A_column_of_another_dimension_is_swept_there() {
    var world = new TestWorld();
    var system = new Recorder();
    Start(system, world);

    ColumnLoad.Raise(world.Api, 3, 3, [ChunkOf(At, 5)], dimension: 2);

    Assert.Equal(
      new BlockPos(At.X, At.Y, At.Z, 2),
      Assert.Single(system.Visited)
    );
  }
}
