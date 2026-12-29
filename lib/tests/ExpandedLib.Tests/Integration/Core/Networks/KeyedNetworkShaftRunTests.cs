using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>
/// What a shaft run holds through 200 seeded cuts, joins, rebuilds and restores matches a recorded text: the
/// store's nodes with their speeds and angles, the strain of each cell and the restores still waiting.
/// </summary>
public class KeyedNetworkShaftRunTests {
  private const int Cells = 8;
  private const int Operations = 200;

  private sealed class Shaft
    : BlockEntity,
      IMpEnergySegment,
      IMpEnergyStorage,
      IMpEnergyProducer,
      IMpEnergyConsumer {
    public float Drive { get; init; }

    public float Load { get; init; }

    public float Inertia { get; init; }

    public MpShaftSize Size => MpShaftSize.Line;

    public float RatingNm => 10f;

    public float StandingNm => 0.5f;

    public float StiffnessNmPerRad => 1f;

    public float Strain { get; set; }

    public float DriveTorque(float speed) => Drive;

    public float LoadTorque(float speed) => Load;
  }

  private readonly TestWorld _world = new();
  private readonly bool[] _laid = new bool[Cells];
  private readonly bool[] _along = new bool[Cells];
  private readonly Random _random = new(12);
  private int _blockId = 300;

  private static BlockPos Pos(int x) => new(x, 0, 0);

  private static NodeKey Key(int x) => NodeKey.Centre(Pos(x));

  private MpShaftNetwork RunAt(int x) =>
    (MpShaftNetwork)_world.NetworkAt(Pos(x))!;

  private List<MpShaftNetwork> Runs() =>
    _world
      .Networks.AllNetworks.OfType<MpShaftNetwork>()
      .OrderBy(r => r.Nodes.Min(p => p.X))
      .ToList();

  private MpShaftRunState Saved() =>
    new(_random.Next(-10, 40), 5 * _random.Next(4));

  private Block Laid(bool along) =>
    TestNetworkBlock.Create("mpshaft", along ? "we" : "ns", _blockId++);

  private void Lay(int x) {
    var be = new Shaft {
      Drive = _random.Next(3) == 0 ? _random.Next(10, 60) : 0f,
      Load = _random.Next(3) == 0 ? _random.Next(5, 30) : 0f,
      Inertia = _random.Next(1, 20),
    };
    _world.Place(Pos(x), Laid(true), be);
    _world.AddNode(Pos(x), "mpshaft");
    _laid[x] = _along[x] = true;
    if (_random.Next(2) == 0)
      RunAt(x).RestoreState(Key(x), Saved());
  }

  private void Cut(int x) {
    _world.Accessor.RemoveBlockEntity(Pos(x));
    _world.Place(Pos(x), _world.Air);
    _world.RemoveNode(Pos(x));
    _laid[x] = false;
  }

  private void Turn(int x) {
    _along[x] = !_along[x];
    _world.Place(Pos(x), Laid(_along[x]));
    _world.Networks.RebuildFromRoot(_world.Accessor, Pos(x), "mpshaft");
  }

  private int Some(bool laid) {
    var xs = Enumerable.Range(0, Cells).Where(x => _laid[x] == laid).ToList();
    return xs.Count == 0 ? -1 : xs[_random.Next(xs.Count)];
  }

  private void Tick() {
    _world.AdvanceHours(0.02);
    foreach (var run in Runs())
      run.OnTick(_world.Accessor, 0.2f, _world.Networks);
  }

  private string Operate() {
    int operation = _random.Next(10);
    if (operation >= 7) {
      Tick();
      return "tick";
    }
    bool joins = operation is 2 or 3;
    int x = Some(!joins);
    if (x < 0)
      return "none";
    switch (operation) {
      case 0 or 1:
        Cut(x);
        return $"cut {x}";
      case 2 or 3:
        Lay(x);
        return $"join {x}";
      case 4:
        RunAt(x).RestoreState(Key(x), Saved());
        return $"restore {x}";
      case 5:
        RunAt(x).RestoreState(Saved());
        return $"restore run {x}";
      default:
        Turn(x);
        return $"turn {x}";
    }
  }

  private static string N(double value) =>
    value.ToString("G9", CultureInfo.InvariantCulture);

  private void Write(StringBuilder text) {
    foreach (var run in Runs()) {
      var store = run.Store;
      text.Append("  run ")
        .Append(string.Join(',', run.Nodes.Select(p => p.X).Order()))
        .Append(' ')
        .Append(run.Speed.ToString("G6", CultureInfo.InvariantCulture))
        .Append(" | edges ")
        .Append(store.EdgeCount)
        .Append(" | nodes");
      foreach (var (key, node) in store.Nodes.OrderBy(n => n.Key.Pos.X))
        text.Append(
          $" {key.Pos.X}:{store.GroupOf(node)}:{N(store.NodeSpeed(node))}:{N(store.NodeAngle(node))}:{N(store.NodeTurned(node))}:{N(store.InertiaOf(node))}"
        );
      text.Append(" | strain");
      foreach (int x in run.Nodes.Select(p => p.X).Order())
        text.Append(
          $" {x}:{N(((Shaft)_world.Accessor.GetBlockEntity(Pos(x))).Strain)}"
        );
      text.Append(" | pending");
      foreach (var (key, saved) in run.Pending.OrderBy(p => p.Key.Pos.X))
        text.Append($" {key.Pos.X}:{N(saved.Speed)}:{N(saved.Inertia)}");
      text.Append(
        $" | run {N(run.PendingRun.Speed)}:{N(run.PendingRun.Inertia)}\n"
      );
    }
  }

  // Fails when the later of two restores waiting for one node wins, or the earlier.
  [Fact]
  public void ShaftRun_TwoRestoresAtOneNodeMeetAtTheMomentumMean() {
    var run = new MpShaftNetwork(null!);
    run.RestoreState(Key(1), new MpShaftRunState(2f, 10f));
    var other = new MpShaftNetwork(null!);
    other.RestoreState(Key(1), new MpShaftRunState(6f, 30f));
    other.RestoreState(Key(2), new MpShaftRunState(3f, 5f));

    run.OnMerge(other, null!);

    Assert.Equal(2, run.Pending.Count);
    Assert.Equal(new MpShaftRunState(5f, 40f), run.Pending[Key(1)]);
    Assert.Equal(new MpShaftRunState(3f, 5f), run.Pending[Key(2)]);
  }

  // Fails when a merge drops the restore that belongs to no node, or replaces the one already waiting.
  [Fact]
  public void ShaftRun_UnkeyedRestoresMeetAtTheMomentumMean() {
    var run = new MpShaftNetwork(null!);
    run.RestoreState(new MpShaftRunState(2f, 10f));
    var other = new MpShaftNetwork(null!);
    other.RestoreState(new MpShaftRunState(6f, 30f));

    run.OnMerge(other, null!);

    Assert.Equal(new MpShaftRunState(5f, 40f), run.PendingRun);
  }

  // Fails when a restore of no inertia waits in the run, where it would have its node enter as one with a saved speed.
  [Theory]
  [InlineData(0f)]
  [InlineData(-1f)]
  public void ShaftRun_RestoreWithoutInertiaIsIgnored(float inertia) {
    var run = new MpShaftNetwork(null!);

    run.RestoreState(Key(1), new MpShaftRunState(4f, inertia));
    run.RestoreState(new MpShaftRunState(4f, inertia));

    Assert.Empty(run.Pending);
    Assert.Equal(new MpShaftRunState(0f, 0f), run.PendingRun);
  }

  // Fails when the restore that belongs to no node is left behind by the first fragment, or handed to the second as well.
  [Fact]
  public void ShaftRun_FirstFragmentTakesTheUnkeyedRestoreWhole() {
    var original = new MpShaftNetwork(null!);
    original.RestoreState(new MpShaftRunState(4f, 10f));
    original.RestoreState(Key(1), new MpShaftRunState(2f, 5f));
    original.RestoreState(Key(3), new MpShaftRunState(6f, 5f));
    var first = new MpShaftNetwork(null!);
    var second = new MpShaftNetwork(null!);

    first.OnSplitFragment(original, new HashSet<NodeKey> { Key(0), Key(1) });
    second.OnSplitFragment(original, new HashSet<NodeKey> { Key(3) });

    Assert.Equal(new MpShaftRunState(4f, 10f), first.PendingRun);
    Assert.Equal([Key(1)], first.Pending.Keys);
    Assert.Equal(new MpShaftRunState(0f, 0f), second.PendingRun);
    Assert.Equal([Key(3)], second.Pending.Keys);
  }

  // Fails when a rebuild copies the store of the run it replaces, or drops a restore waiting in it.
  [Fact]
  public void ShaftRun_RebuildSharesTheStoreAndKeepsTheRestores() {
    var old = new MpShaftNetwork(null!);
    old.Store.AddNode(Key(0), old.Store.AddGroup(3f), 10f, 0f);
    old.RestoreState(Key(1), new MpShaftRunState(2f, 5f));
    old.RestoreState(new MpShaftRunState(4f, 10f));
    var fresh = new MpShaftNetwork(null!);

    fresh.InheritStateFrom(old);

    Assert.Same(old.Store, fresh.Store);
    Assert.Equal(new MpShaftRunState(2f, 5f), fresh.Pending[Key(1)]);
    Assert.Equal(new MpShaftRunState(4f, 10f), fresh.PendingRun);
  }

  // Fails when a cut, a join or a rebuild moves a node, a speed or a restore otherwise than recorded.
  [Fact]
  public void ShaftRun_CutsAndJoins_MatchRecorded() {
    _world.RegisterNetwork(
      "mpshaft",
      sys => new MpShaftNetwork(sys) { FailureOverride = false }
    );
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
      "shaft-run.txt"
    );
    Assert.Equal(File.ReadAllText(path), text.ToString());
  }
}
