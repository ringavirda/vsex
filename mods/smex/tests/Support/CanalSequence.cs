using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using PipesAndPowerExpanded.BlockNetworkPipe.BlockEntities;
using PipesAndPowerExpanded.BlockNetworkPipe.Blocks;
using SteelmakingExpanded.BlockNetworkMolten.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using BlockPipe = PipesAndPowerExpanded.BlockNetworkPipe.Blocks.BlockPipe;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// A seeded run of canal operations over <see cref="SequenceGrid"/>: place a straight, a bend or a
/// start, pour iron or copper into a cell, drain one, break one, reload the grid, or idle. The
/// calendar advances <see cref="MoltenClock.HoursPerTick"/> each second. After every step the metal
/// standing in the grid equals what was poured less what was drained and what left with a broken
/// cell.
/// </summary>
internal sealed class CanalSequence {
  private static readonly string[] Kinds =
  [
    "straight-ns",
    "straight-we",
    "bend-nw",
    "bend-se",
    "bend-en",
    "bend-ws",
    "start-n",
    "start-s",
    "start-e",
    "start-w",
  ];

  private readonly Random _rand;
  private readonly List<BlockPos> _cells = [];
  private TestWorld _world;
  private int _tick;
  private int _ledger;

  public CanalSequence(int seed) {
    _rand = new Random(seed);
    _world = NewWorld(0);
  }

  /// <summary>Runs the sequence and returns its trace, named with the seed.</summary>
  public Trace Run(string name) {
    var trace = new Trace(name);
    for (int step = 1; step <= SequenceGrid.Steps; step++) {
      trace.Line(step, "op", Apply());
      _tick++;
      MoltenClock.SetTick(_world, _tick);
      _world.Tick(1);
      MoltenTrace.Cells(trace, step, Cells());
      Assert.Equal(_ledger, Cells().Sum(c => c.CellAmount));
    }
    return trace;
  }

  private IEnumerable<BlockEntityMoltenCanal> Cells() =>
    _cells.Select(p => (BlockEntityMoltenCanal)_world.GetBlockEntity(p)!);

  private string Apply() {
    int roll = _rand.Next(100);
    return roll switch {
      < 35 => Place(),
      < 60 => Pour(),
      < 72 => Drain(),
      < 82 => Break(),
      < 87 => Reload(),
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
    int kind = _rand.Next(Kinds.Length);
    var (block, be) = MoltenClock.Cell(Kinds[kind], kind + 1);
    _world.Place(pos, block, be);
    _world.Initialize(be);
    _cells.Add(pos);
    return $"place {Kinds[kind]} {At(pos)}";
  }

  private string Pour() {
    if (Pick() is not { } pos)
      return "idle";
    bool iron = _rand.Next(2) == 0;
    int units = 10 + _rand.Next(140);
    int temp = iron ? 1550 + _rand.Next(200) : 1150 + _rand.Next(150);
    string metal = iron ? MoltenClock.Iron : MoltenClock.Copper;
    int took = MoltenClock.Pour(_world, Cell(pos), metal, units, temp);
    _ledger += took;
    return $"pour {metal} {units} {temp}C took={took} {At(pos)}";
  }

  private string Drain() {
    if (Pick() is not { } pos)
      return "idle";
    int units = 10 + _rand.Next(90);
    int drained = Cell(pos).DrainMetal(units);
    _ledger -= drained;
    return $"drain {units} got={drained} {At(pos)}";
  }

  private string Break() {
    if (Pick() is not { } pos)
      return "idle";
    _ledger -= Cell(pos).CellAmount;
    SequenceGrid.Remove(_world, pos);
    _cells.Remove(pos);
    return $"break {At(pos)}";
  }

  private string Reload() {
    _world = SequenceGrid.Reload(_world, NewWorld(_tick));
    return "reload";
  }

  private BlockPos? Pick() =>
    _cells.Count == 0
      ? null
      : _cells.OrderBy(SequenceGrid.Key).ElementAt(_rand.Next(_cells.Count));

  private BlockEntityMoltenCanal Cell(BlockPos pos) =>
    (BlockEntityMoltenCanal)_world.GetBlockEntity(pos)!;

  private static TestWorld NewWorld(int tick) {
    var world = new TestWorld().RegisterNetwork(
      "molten",
      s => new MoltenNetwork(s)
    );
    MoltenClock.RegisterMetals(world);
    MoltenClock.SetTick(world, tick);
    return world;
  }

  private static string At(BlockPos p) => $"{p.X},{p.Y},{p.Z}";
}
