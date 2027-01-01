using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using PipesAndPowerExpanded.BlockNetworkPipe.BlockEntities;
using PipesAndPowerExpanded.BlockNetworkPipe.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using BlockPipe = PipesAndPowerExpanded.BlockNetworkPipe.Blocks.BlockPipe;

namespace PipesAndPowerExpanded.Tests;

/// <summary>
/// The grid a seeded sequence works on, and the reload it can draw: every block entity saved to
/// bytes, created in a fresh world by its saved name, given its block's behaviours, loaded,
/// placed, then initialised in position order.
/// </summary>
internal static class SequenceGrid {
  /// <summary>Cells per side of the square grid at y 0.</summary>
  public const int Size = 4;

  /// <summary>Operations one sequence runs, each followed by one server second.</summary>
  public const int Steps = 60;

  public static IEnumerable<BlockPos> Cells() =>
    from x in Enumerable.Range(0, Size)
    from z in Enumerable.Range(0, Size)
    select new BlockPos(x, 0, z);

  public static (int, int, int) Key(BlockPos p) => (p.X, p.Y, p.Z);

  /// <summary>
  /// Moves every block of the grid from <paramref name="old"/> into <paramref name="fresh"/> the way
  /// a chunk reload does, and returns <paramref name="fresh"/>.
  /// </summary>
  public static TestWorld Reload(TestWorld old, TestWorld fresh) {
    var loaded = new List<BlockEntity>();
    foreach (BlockPos pos in Cells()) {
      Block block = old.GetBlock(pos);
      if (block.BlockId == 0)
        continue;
      if (old.GetBlockEntity(pos) is not { } be) {
        fresh.Place(pos, block);
        continue;
      }
      var tree = new TreeAttribute();
      be.ToTreeAttributes(tree);
      BlockEntity copy = SaveRegistry.Instance.CreateBlockEntity(
        SaveRegistry.Instance.SavedKey(be.GetType())!
      );
      copy.CreateBehaviors(block, fresh.World);
      copy.FromTreeAttributes(
        TreeAttribute.CreateFromBytes(tree.ToBytes()),
        fresh.World
      );
      fresh.Place(pos, block, copy);
      loaded.Add(copy);
    }
    foreach (BlockEntity be in loaded)
      fresh.Initialize(be);
    return fresh;
  }

  public static void Remove(TestWorld world, BlockPos pos) {
    world.GetBlockEntity(pos)?.OnBlockRemoved();
    world.Accessor.SetBlock(0, pos);
  }
}

/// <summary>
/// A seeded run of pipe operations over <see cref="SequenceGrid"/>: place a straight, a bend or a
/// cap, fill a run with a gas or water, draw from it, break a cell, reload the grid, or idle. Gas
/// is produced at 4 atm or less, under the iron pipes' 5 atm rating, so no pipe bursts and the
/// trace does not depend on which of several pipes the network would pick.
/// </summary>
internal sealed class PipeSequence {
  private static readonly string[] Kinds =
  [
    "straight-ns",
    "straight-we",
    "bend-nw",
    "bend-se",
    "bend-en",
    "bend-ws",
    "cap",
  ];

  private static readonly string[] Media = ["Steam", "Air", "Exhaust", "Water"];

  private readonly Random _rand;
  private readonly Dictionary<string, Block> _blocks = [];
  private readonly List<BlockPos> _pipes = [];
  private TestWorld _world = NewWorld();

  public PipeSequence(int seed) {
    _rand = new Random(seed);
    for (int i = 0; i < Kinds.Length; i++)
      _blocks[Kinds[i]] =
        Kinds[i] == "cap" ? PpexScenes.Cap(99) : Pipe(Kinds[i], i + 1);
  }

  /// <summary>Runs the sequence and returns its trace, named with the seed.</summary>
  public Trace Run(string name) {
    var trace = new Trace(name);
    for (int step = 1; step <= SequenceGrid.Steps; step++) {
      trace.Line(step, "op", Apply());
      _world.Tick(1);
      PipeTrace.Runs(trace, step, _world, _pipes.OrderBy(SequenceGrid.Key));
      Assert.All(
        _pipes,
        p => Assert.IsAssignableFrom<BlockPipe>(_world.GetBlock(p))
      );
    }
    return trace;
  }

  private string Apply() {
    int roll = _rand.Next(100);
    return roll switch {
      < 35 => Place(),
      < 55 => Fill(),
      < 70 => Draw(),
      < 80 => Break(),
      < 85 => Reload(),
      _ => "idle",
    };
  }

  private string Place() {
    var empty = SequenceGrid
      .Cells()
      .Where(p => _world.GetBlock(p).BlockId == 0)
      .ToList();
    if (empty.Count == 0)
      return "idle";
    BlockPos pos = empty[_rand.Next(empty.Count)];
    string kind = Kinds[_rand.Next(Kinds.Length)];
    if (kind == "cap")
      _world.Place(pos, _blocks[kind]);
    else {
      var be = new BlockEntityPipe();
      _world.Place(pos, _blocks[kind], be);
      _world.Initialize(be);
      _pipes.Add(pos);
    }
    return $"place {kind} {At(pos)}";
  }

  private string Fill() {
    if (Pick() is not { } pos)
      return "idle";
    string medium = Media[_rand.Next(Media.Length)];
    int litres = 10 + _rand.Next(190);
    int temp = 20 + _rand.Next(200);
    int atm = 1 + _rand.Next(4);
    if (medium == "Water")
      Net(pos).TryProduceLiquid(litres, temp, atm, _world.Accessor);
    else
      Node(pos).TryProduce(litres, temp, medium, maxOutputPressure: atm);
    return $"fill {medium} {litres}L {temp}C {atm}atm {At(pos)}";
  }

  private string Draw() {
    if (Pick() is not { } pos)
      return "idle";
    int litres = 10 + _rand.Next(190);
    if (Net(pos).State is { IsLiquid: true })
      Net(pos).TryConsumeLiquid(litres, _world.Accessor);
    else
      Node(pos).TryConsume(litres);
    return $"draw {litres}L {At(pos)}";
  }

  private string Break() {
    var cells = SequenceGrid
      .Cells()
      .Where(p => _world.GetBlock(p).BlockId != 0)
      .ToList();
    if (cells.Count == 0)
      return "idle";
    BlockPos pos = cells[_rand.Next(cells.Count)];
    SequenceGrid.Remove(_world, pos);
    _pipes.Remove(pos);
    return $"break {At(pos)}";
  }

  private string Reload() {
    _world = SequenceGrid.Reload(_world, NewWorld());
    return "reload";
  }

  private BlockPos? Pick() =>
    _pipes.Count == 0
      ? null
      : _pipes.OrderBy(SequenceGrid.Key).ElementAt(_rand.Next(_pipes.Count));

  private PipeNetwork Net(BlockPos pos) => (PipeNetwork)_world.NetworkAt(pos)!;

  private IPipeNode Node(BlockPos pos) =>
    (IPipeNode)_world.GetBlockEntity(pos)!;

  private static TestWorld NewWorld() =>
    new TestWorld().RegisterNetwork("pipe", s => new PipeNetwork(s));

  private static BlockPipe Pipe(string kind, int id) {
    string[] parts = kind.Split('-');
    var pipe = PipeTestWorld.MakePipe(orientation: parts[1], id: id);
    ReflectionHelpers.SetProperty(pipe, "Type", parts[0]);
    return pipe;
  }

  private static string At(BlockPos p) => $"{p.X},{p.Y},{p.Z}";
}
