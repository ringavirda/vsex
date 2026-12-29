using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.DevTools;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace ExpandedLib.Tests.Scenarios.Live;

/// <summary>The counts and machine rows a saved world's report holds; the loading of a real save and the
/// player table only the live run proves.</summary>
public class WorldTallyTests {
  private const int Plate = 5;
  private const int Ghost = 6;
  private const int Crock = 7;

  private static IWorldAccessor World() {
    var world = Substitute.For<IWorldAccessor>();
    world
      .GetItem(Plate)
      .Returns(new Item(Plate) { Code = new AssetLocation("game:plate") });
    world
      .GetItem(Ghost)
      .Returns(
        new Item(Ghost) {
          Code = new AssetLocation("iiex:gone"),
          IsMissing = true,
        }
      );
    world
      .GetBlock(Crock)
      .Returns(
        new Block { BlockId = Crock, Code = new AssetLocation("game:crock") }
      );
    return world;
  }

  private static ItemstackAttribute Items(int id, int size) =>
    new(
      new ItemStack {
        Class = EnumItemClass.Item,
        Id = id,
        StackSize = size,
      }
    );

  /// <summary>Fails when a nested tree, a tree array or a stack's own attributes are not walked, or a
  /// stack counts as one.</summary>
  [Fact]
  public void Stacks_are_summed_wherever_the_tree_holds_them() {
    var crock = new ItemStack {
      Class = EnumItemClass.Block,
      Id = Crock,
      StackSize = 1,
    };
    crock.Attributes["content"] = Items(Plate, 4);
    var slots = new TreeAttribute();
    slots["0"] = Items(Plate, 3);
    slots["1"] = new ItemstackAttribute(null);
    slots["2"] = new ItemstackAttribute(crock);
    var row = new TreeAttribute();
    row["stack"] = Items(Plate, 2);
    var tree = new TreeAttribute();
    tree["inventory"] = slots;
    tree["rows"] = new TreeArrayAttribute([row]);
    var tally = new WorldTally();

    tally.AddStacks(tree, World());

    Assert.Equal(9, tally.Stacks["item game:plate"]);
    Assert.Equal(1, tally.Stacks["block game:crock"]);
    Assert.Empty(tally.Unknown);
  }

  /// <summary>Fails when a missing item or an id the game cannot resolve passes as known.</summary>
  [Fact]
  public void A_missing_or_unresolved_stack_is_unknown() {
    var tree = new TreeAttribute();
    tree["a"] = Items(Ghost, 2);
    tree["b"] = Items(99, 1);
    var tally = new WorldTally();

    tally.AddStacks(tree, World());

    Assert.Equal(["item #99", "item iiex:gone"], tally.Unknown);
    Assert.Contains("item iiex:gone", tally.Stacks.Keys);
  }

  /// <summary>Fails when air is counted or a placeholder block passes as known.</summary>
  [Fact]
  public void Air_is_not_counted_and_a_missing_block_is_unknown() {
    var tally = new WorldTally();

    tally.AddBlock(
      new Block { BlockId = 0, Code = new AssetLocation("game:air") },
      10
    );
    tally.AddBlock(
      new Block {
        BlockId = 3,
        Code = new AssetLocation("iiex:gone"),
        IsMissing = true,
      },
      2
    );
    tally.AddBlock(
      new Block { BlockId = 4, Code = new AssetLocation("game:rock") },
      7
    );

    Assert.Equal(["game:rock", "iiex:gone"], tally.Blocks.Keys);
    Assert.Equal(["block iiex:gone"], tally.Unknown);
  }

  /// <summary>Fails when a report key is renamed; `exmod worlds` reads these.</summary>
  [Fact]
  public void The_report_names_its_columns_and_tables() {
    var tally = new WorldTally { Columns = 2, Skipped = 1 };
    tally.AddBlockEntity(new Block { Code = new AssetLocation("game:chest") });
    tally.AddBlockEntity(new Block { Code = new AssetLocation("game:chest") });

    JObject json = JObject.Parse(tally.ToJson());

    Assert.Equal(2, (int)json["columns"]!);
    Assert.Equal(1, (int)json["skipped"]!);
    Assert.Equal(2, (int)json["blockEntities"]!["game:chest"]!);
    Assert.NotNull(json["blocks"]);
    Assert.NotNull(json["stacks"]);
    Assert.NotNull(json["machines"]);
    Assert.NotNull(json["unknown"]);
  }

  private sealed class Furnace : BlockEntityMultiblock {
    private readonly Fire _fire = new();

    public void Light() => _fire.TryLight();

    protected override void DeclareState(ExBlockState state) =>
      _fire.Declare(state, "fireboxLit");
  }

  // The wholeness a saved tree holds, read as a load reads it.
  private static void LoadWhole(Furnace furnace) {
    var tree = new TreeAttribute();
    furnace.ToTreeAttributes(tree);
    tree.SetBool("structureComplete", true);
    furnace.FromTreeAttributes(tree, Substitute.For<IWorldAccessor>());
  }

  private sealed class Saved(string key, int value) : BlockEntity {
    public override void ToTreeAttributes(ITreeAttribute tree) {
      base.ToTreeAttributes(tree);
      tree.SetInt(key, value);
    }
  }

  private static BlockEntity At(BlockEntity entity, int x) {
    entity.Pos = new BlockPos(x, 5, 7);
    entity.Block = new Block { Code = new AssetLocation("iiex:part") };
    return entity;
  }

  private static BlockEntity Built(BlockEntity entity, int stage) {
    var part = new ExRightClickConstructable(entity);
    ReflectionHelpers.SetField(
      part,
      "rcc",
      new ExRightClickConstruction {
        Stages = [new(), new(), new()],
        CurrentCompletedStage = stage,
      }
    );
    entity.Behaviors.Add(part);
    return entity;
  }

  /// <summary>Fails when a machine's stage, wholeness or fire is not read, or an entity that is no machine
  /// gets a row.</summary>
  [Fact]
  public void A_machine_row_says_its_stage_wholeness_and_fire() {
    BlockEntity open = Built(At(new Furnace(), 1), 1);
    var burning = new Furnace();
    At(burning, 2);
    burning.Light();
    LoadWhole(burning);
    var tally = new WorldTally();

    tally.AddMachine(open);
    tally.AddMachine(burning);
    tally.AddMachine(Built(At(new Saved("lit", 1), 3), 2));
    tally.AddMachine(Built(At(new Saved("bfState", 2), 4), 2));
    tally.AddMachine(Built(At(new Saved("bfState", 0), 5), 2));
    tally.AddMachine(Built(At(new Saved("units", 3), 6), 0));
    tally.AddMachine(At(new Saved("lit", 1), 8));

    Assert.Equal(
      [
        "iiex:part 1,5,7=1/2 open out",
        "iiex:part 2,5,7=- whole lit",
        "iiex:part 3,5,7=2/2 - lit",
        "iiex:part 4,5,7=2/2 - lit",
        "iiex:part 5,5,7=2/2 - out",
        "iiex:part 6,5,7=0/2 - out",
      ],
      tally.Machines.Select(row => $"{row.Key}={row.Value}")
    );
  }

  /// <summary>Fails when a row is read before the wait is over, the wait is not ten seconds, a saved
  /// neighbour is not loaded with the machine's column, an unsaved one is, or a column stays
  /// loaded.</summary>
  [Fact]
  public void Machines_are_read_once_the_columns_around_them_have_stood_loaded() {
    var api = Substitute.For<ICoreServerAPI>();
    var loads = new List<((int, int) At, ChunkLoadOptions Options)>();
    api.WorldManager.When(w =>
        w.LoadChunkColumnPriority(
          Arg.Any<int>(),
          Arg.Any<int>(),
          Arg.Any<ChunkLoadOptions>()
        )
      )
      .Do(c =>
        loads.Add(
          ((c.ArgAt<int>(0), c.ArgAt<int>(1)), c.ArgAt<ChunkLoadOptions>(2))
        )
      );
    Action<float>? later = null;
    api.Event.RegisterCallback(
        Arg.Do<Action<float>>(a => later = a),
        MachineCensus.WaitMs
      )
      .Returns(1L);
    var furnace = new Furnace();
    At(furnace, 1);
    var chunk = Substitute.For<IServerChunk>();
    chunk.BlockEntities.Returns(
      new Dictionary<BlockPos, BlockEntity> { [furnace.Pos] = furnace }
    );
    api.WorldManager.MapSizeY.Returns(32);
    api.WorldManager.GetChunk(3, 0, 4).Returns(chunk);
    var tally = new WorldTally();
    int done = 0;

    _ = new MachineCensus(
      api,
      tally,
      [(3, 4)],
      new HashSet<(int, int)> { (3, 4), (2, 3), (4, 5), (9, 9) },
      () => done++,
      e => throw e
    );

    Assert.Equal([(2, 3), (3, 4), (4, 5)], loads.Select(l => l.At).Order());
    Assert.All(loads, l => Assert.True(l.Options.KeepLoaded));
    loads[0].Options.OnLoaded();
    loads[1].Options.OnLoaded();
    Assert.Null(later);
    loads[2].Options.OnLoaded();
    Assert.Equal(10_000, MachineCensus.WaitMs);
    Assert.Empty(tally.Machines);
    Assert.Equal(0, done);

    LoadWhole(furnace);
    later!(0);

    Assert.Equal("- whole out", tally.Machines["iiex:part 1,5,7"]);
    Assert.Equal(1, done);
    foreach ((int x, int z) in new[] { (2, 3), (3, 4), (4, 5) })
      api.WorldManager.Received().UnloadChunkColumn(x, z);
  }
}
