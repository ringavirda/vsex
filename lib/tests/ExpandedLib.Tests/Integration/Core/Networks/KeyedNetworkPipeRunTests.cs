using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>
/// What a physical pipe run holds through 200 seeded cuts, joins and declarations matches a recorded text:
/// the store's nodes, the built keys, pending damage, ports, couplings, medium and grade of every run.
/// A rebuild from the root keeps the same.
/// </summary>
public class KeyedNetworkPipeRunTests {
  private const int Cells = 8;
  private const int Operations = 200;
  private const double VolumeM3 = 0.05;

  private static readonly FlowBore Bore = new(
    0.25,
    5,
    FlowBore.BurstFor(5),
    4,
    0.03,
    BlockPipe.FlangedJoint
  );

  private sealed class Cell(BlockEntity be) : BEBehaviorPipeFlowCell(be) {
    public override FlowBore? Bore => KeyedNetworkPipeRunTests.Bore;
  }

  private sealed class CellEntity : BlockEntityNetworkNode {
    public override string NetworkType {
      get => "pipeflow";
      set { }
    }

    public CellEntity() => Behaviors.Add(new Cell(this));
  }

  private readonly TestWorld _world = new();
  private readonly bool[] _laid = new bool[Cells];
  private readonly Random _random = new(12);

  private static BlockPos Pos(int x) => new(x, 0, 0);

  private static NodeKey Key(int x) => NodeKey.Centre(Pos(x));

  private PipeFlowNetwork? RunAt(int x) =>
    _world.NetworkAt(Pos(x)) as PipeFlowNetwork;

  private List<PipeFlowNetwork> Runs() =>
    _world
      .Networks.AllNetworks.OfType<PipeFlowNetwork>()
      .OrderBy(r => r.Nodes.Min(p => p.X))
      .ToList();

  private TreeAttribute Entry() {
    var tree = new TreeAttribute();
    byte[] damage =
    [
      PipeFlowStore.WeepingBit,
      PipeFlowStore.CrackedBit,
      PipeFlowStore.IcedBit,
    ];
    PipeFlowSave.Codec.Write(
      tree,
      0,
      new PipeNodeSave(
        0.01 * _random.Next(1, 20),
        0,
        0,
        20 + _random.Next(100),
        20,
        0,
        damage[_random.Next(damage.Length)]
      )
    );
    return tree;
  }

  private void Lay(int x) {
    var be = new CellEntity();
    _world.Place(Pos(x), TestNetworkBlock.Create("pipeflow", "we", 1), be);
    if (_random.Next(2) == 0)
      be.GetBehavior<BEBehaviorPipeFlowCell>()
        .FromTreeAttributes(Entry(), _world.World);
    _world.Initialize(be);
    _laid[x] = true;
  }

  private void Cut(int x) {
    _world.Accessor.RemoveBlockEntity(Pos(x));
    _world.Place(Pos(x), _world.Air);
    _world.RemoveNode(Pos(x));
    _laid[x] = false;
  }

  private int Some(bool laid) {
    var xs = Enumerable.Range(0, Cells).Where(x => _laid[x] == laid).ToList();
    return xs.Count == 0 ? -1 : xs[_random.Next(xs.Count)];
  }

  private void Tick() {
    var runs = Runs();
    foreach (var run in runs)
      run.OnTick(_world.Accessor, 0.2f, _world.Networks);
    foreach (var run in runs)
      run.OnTickPublished(_world.Accessor, _world.Networks);
  }

  private string Operate() {
    switch (_random.Next(8)) {
      case 0:
        int cut = Some(true);
        if (cut >= 0)
          Cut(cut);
        return $"cut {cut}";
      case 1:
        int join = Some(false);
        if (join >= 0)
          Lay(join);
        return $"join {join}";
      case 2:
        int at = Some(true);
        if (at >= 0)
          new FlowPort(_world.Networks, Key(at)).SetSource(
            0.001 * _random.Next(1, 30),
            20 + _random.Next(200),
            _random.Next(3) == 0 ? FlowMedium.Air : FlowMedium.Fuel,
            0.1 * _random.Next(1, 11)
          );
        return $"source {at}";
      case 3:
        int heated = Some(true);
        if (heated >= 0)
          new FlowPort(_world.Networks, Key(heated)).SetHeatWatts(
            _random.Next(1000)
          );
        return $"heat {heated}";
      case 4:
        int from = Some(true);
        int to = Some(true);
        if (from >= 0 && from != to)
          new FlowPort(_world.Networks, Key(from))
            .CoupleTo(new FlowPort(_world.Networks, Key(to)), FlowGas.Air)
            ?.SetArea(0.001 * _random.Next(1, 5));
        return $"couple {from} {to}";
      case 5:
        int saved = Some(true);
        bool restored =
          saved >= 0
          && RunAt(saved)!.RestoreNode(Key(saved), Entry(), VolumeM3, saved);
        return $"restore {saved} {restored}";
      default:
        Tick();
        return "tick";
    }
  }

  private static string N(double value) =>
    value.ToString("G9", CultureInfo.InvariantCulture);

  private static string Couplings(IEnumerable<FlowCoupling> couplings) =>
    string.Join(
      ' ',
      couplings
        .OrderBy(c => c.From.Pos.X)
        .ThenBy(c => c.To.Pos.X)
        .Select(c =>
          $"{c.From.Pos.X}>{c.To.Pos.X}:{N(c.AreaM2)}:{N(c.PublishedKg)}"
        )
    );

  private void Write(StringBuilder text) {
    foreach (var run in Runs()) {
      var store = run.Store;
      text.Append("  run ")
        .Append(string.Join(',', run.Nodes.Select(p => p.X).Order()))
        .Append(' ')
        .Append(run.Medium)
        .Append(' ')
        .Append(N(run.Grade));
      text.Append(" | nodes");
      foreach (var (key, node) in store.Nodes.OrderBy(n => n.Key.Pos.X))
        text.Append(
          $" {key.Pos.X}:{N(store.GasKg(node))}:{N(store.AirKg(node))}:{N(store.LiquidKg(node))}:{N(store.TemperatureC(node))}:{store.DamageOf(node)}"
        );
      text.Append(" | built ")
        .Append(string.Join(',', run.BuiltKeys.Select(k => k.Pos.X).Order()));
      text.Append(" | pending");
      foreach (var (key, code) in run.PendingDamage.OrderBy(d => d.Key.Pos.X))
        text.Append($" {key.Pos.X}:{code}");
      text.Append(" | ports");
      foreach (var (key, port) in run.Ports.OrderBy(p => p.Key.Pos.X))
        text.Append(
          $" {key.Pos.X}:{N(port.HeatWatts)}:{N(port.SourceKgPerSecond)}:{N(port.SourceTemperatureC)}:{port.SourceMedium}:{N(port.SourceGrade)}:{port.SourceDirty}"
        );
      text.Append(" | out ").Append(Couplings(run.Couplings));
      text.Append(" | in ").Append(Couplings(run.Inbound)).Append('\n');
    }
  }

  // Fails when damage restored and not yet laid on the store stays behind at a merge or a split.
  [Fact]
  public void PipeRun_PendingDamageMovesWithItsNode() {
    var saved = new PipeFlowNetwork(null!);
    Assert.True(saved.RestoreNode(Key(1), Entry(), VolumeM3, 0));
    var joined = new PipeFlowNetwork(null!);

    joined.OnMerge(saved, null!);
    Assert.Equal([Key(1)], joined.PendingDamage.Keys);

    var fragment = new PipeFlowNetwork(null!);
    fragment.OnSplitFragment(joined, new HashSet<NodeKey> { Key(1) });
    Assert.Equal([Key(1)], fragment.PendingDamage.Keys);
    Assert.Empty(joined.PendingDamage);
  }

  // Fails when a rebuild from the root leaves the store, a table or the medium on the run it replaces.
  [Fact]
  public void PipeRun_RebuildFromRootKeepsWhatItHolds() {
    _world.RegisterNetwork("pipeflow", sys => new PipeFlowNetwork(sys));
    for (int x = 0; x < 3; x++)
      Lay(x);
    new FlowPort(_world.Networks, Key(1)).SetSource(
      0.01,
      150,
      FlowMedium.Fuel,
      0.5
    );
    Tick();
    var before = new StringBuilder();
    Write(before);
    var old = RunAt(0)!;
    Assert.True(old.Store.TotalGasKg() > 0);

    _world.Networks.RebuildFromRoot(_world.Accessor, Pos(0), "pipeflow");

    var after = new StringBuilder();
    Write(after);
    Assert.NotSame(old, RunAt(0));
    Assert.Equal(before.ToString(), after.ToString());
  }

  // Fails when a table of the run is not moved with its nodes, or the grade is mixed before the stores are.
  [Fact]
  public void PipeRun_CutsAndJoins_MatchRecorded() {
    _world.RegisterNetwork("pipeflow", sys => new PipeFlowNetwork(sys));
    for (int x = 0; x < Cells; x++)
      Lay(x);
    Tick();
    var text = new StringBuilder();
    for (int i = 0; i < Operations; i++) {
      text.Append(i).Append(' ').Append(Operate()).Append('\n');
      Write(text);
    }

    string path = Path.Combine(
      RepoPaths.Root,
      "lib",
      "tests",
      "ExpandedLib.Tests",
      "Data",
      "goldens",
      "networks",
      "pipe-run.txt"
    );
    Assert.Equal(File.ReadAllText(path), text.ToString());
  }
}
