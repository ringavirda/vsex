using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>
/// <see cref="KeyedTable{T}"/> moves entries by key, and a <see cref="KeyedNetwork{TStore}"/> moves its
/// store and tables before it calls its hooks.
/// </summary>
public class KeyedNetworkTests {
  private sealed class Store : IKeyedStore<Store> {
    private readonly Dictionary<NodeKey, int> _nodes = [];

    public IReadOnlyDictionary<NodeKey, int> Nodes => _nodes;

    public void Add(NodeKey key, int value) => _nodes[key] = value;

    public void Absorb(Store other) {
      foreach (var (key, value) in other._nodes)
        _nodes[key] = value;
    }

    public void Take(Store source, IReadOnlySet<NodeKey> keys) {
      foreach (var key in keys)
        if (source._nodes.TryGetValue(key, out int value))
          _nodes[key] = value;
    }
  }

  private sealed class Run : KeyedNetwork<Store> {
    public override string NetworkType => "keyed";

    public override Store Store { get; } = new();

    public KeyedTable<string> Names { get; } = new();

    public KeyedTable<int> Sums { get; } =
      new((held, incoming) => held + incoming);

    public List<string> Calls { get; } = [];

    public Run()
      : base(null!) {
      Register(Names);
      Register(Sums);
    }

    public override void OnTick(
      IBlockAccessor world,
      float dt,
      BlockNetworkModSystem manager
    ) { }

    protected override void OnJoined(KeyedNetwork<Store> other) =>
      Calls.Add($"joined {Store.Nodes.Count} {Names.Count} {Sums.Count}");

    protected override void OnShared(
      KeyedNetwork<Store> original,
      IReadOnlySet<NodeKey> keys
    ) => Calls.Add($"shared {Store.Nodes.Count} {Names.Count} {Sums.Count}");
  }

  private static NodeKey Key(int x) => NodeKey.Centre(new BlockPos(x, 0, 0));

  private static Run Filled(params int[] xs) {
    var run = new Run();
    foreach (int x in xs) {
      run.Store.Add(Key(x), x);
      run.Names[Key(x)] = $"n{x}";
      run.Sums[Key(x)] = x;
    }
    return run;
  }

  // Fails when Take copies an entry and leaves it in the table it came from.
  [Fact]
  public void Table_TakeMovesOnlyTheKeysAsked() {
    var from = new KeyedTable<int>();
    from[Key(1)] = 1;
    from[Key(2)] = 2;
    var to = new KeyedTable<int>();

    to.Take(from, new HashSet<NodeKey> { Key(2), Key(3) });

    Assert.Equal([Key(2)], to.Keys);
    Assert.Equal([Key(1)], from.Keys);
  }

  // Fails when Retain keeps the keys it was not given or drops those it was.
  [Fact]
  public void Table_RetainKeepsOnlyTheKeysGiven() {
    var table = new KeyedTable<int>();
    for (int x = 1; x <= 3; x++)
      table[Key(x)] = x;

    table.Retain(new HashSet<NodeKey> { Key(2), Key(4) });

    Assert.Equal([Key(2)], table.Keys);
  }

  // Fails when a key held on both sides ignores the rule, or the rule gets the two values swapped.
  [Fact]
  public void Table_TwoValuesAtOneKeyFollowTheRule() {
    var held = new KeyedTable<string>((a, b) => a + b);
    var incoming = new KeyedTable<string>();
    held[Key(1)] = "held";
    incoming[Key(1)] = "in";
    held.Absorb(incoming);
    Assert.Equal("heldin", held[Key(1)]);

    held.Take(incoming, new HashSet<NodeKey> { Key(1) });
    Assert.Equal("heldinin", held[Key(1)]);

    var plain = new KeyedTable<string>();
    plain[Key(1)] = "old";
    incoming[Key(1)] = "new";
    plain.Absorb(incoming);
    Assert.Equal("new", plain[Key(1)]);
  }

  // Fails when OnJoined runs before the store or a table has taken the other run in, or a table is not registered.
  [Fact]
  public void Merge_MovesStoreAndTablesBeforeOnJoined() {
    var run = Filled(0);
    run.OnMerge(Filled(1, 2), null!);

    Assert.Equal(["joined 3 3 3"], run.Calls);
    Assert.Equal("n2", run.Names[Key(2)]);
    Assert.Equal(2, run.Sums[Key(2)]);
  }

  // Fails when OnShared runs before the store and tables have moved, or the split leaves entries behind.
  [Fact]
  public void Split_TakesTheFragmentBeforeOnShared() {
    var original = Filled(0, 1, 2);
    var fragment = new Run();

    fragment.OnSplitFragment(original, new HashSet<NodeKey> { Key(1), Key(2) });

    Assert.Equal(["shared 2 2 2"], fragment.Calls);
    Assert.Equal([Key(0)], original.Names.Keys);
    Assert.Equal([Key(0)], original.Sums.Keys);
  }

  // Fails when a keyed run accepts a split by proportion, or stops asking for one by keys.
  [Fact]
  public void Split_IsByKeysOnly() {
    var run = new Run();
    Assert.True(run.SupportsPartialSplit);
    Assert.Throws<System.NotSupportedException>(() =>
      run.OnSplitFragment(new Run(), (IBlockAccessor)null!)
    );
  }
}
