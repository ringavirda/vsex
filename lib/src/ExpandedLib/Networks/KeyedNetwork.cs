using System;
using System.Collections.Generic;
using Vintagestory.API.Common;

namespace ExpandedLib.Networks;

/// <summary>
/// A network whose state is per <see cref="NodeKey"/>: a node store and any number of
/// <see cref="KeyedTable{T}"/>s move with the nodes when runs merge and split.
/// </summary>
/// <remarks>
/// A merge takes in the store, then the tables, then calls <see cref="OnJoined"/>. A split takes this
/// fragment's keys from the store, then the tables, then calls <see cref="OnShared"/>. A run rebuilt from its
/// root takes the old root run in as a merge does.
/// </remarks>
/// <typeparam name="TStore">The node store.</typeparam>
/// <param name="system">The owning graph.</param>
public abstract class KeyedNetwork<TStore>(BlockNetworkModSystem system)
  : BlockNetwork(system)
  where TStore : IKeyedStore<TStore> {
  private readonly List<IKeyedTable> _tables = [];

  /// <summary>The run's node store.</summary>
  public abstract TStore Store { get; }

  /// <summary>Has <paramref name="table"/> move with the run's nodes. Call from the constructor, the same tables in the same order for every run of a type.</summary>
  /// <param name="table">A table of this run.</param>
  protected void Register<T>(KeyedTable<T> table) => _tables.Add(table);

  /// <inheritdoc/>
  public sealed override bool SupportsPartialSplit => true;

  /// <inheritdoc/>
  public sealed override void OnMerge(
    BlockNetwork other,
    IBlockAccessor world
  ) => Join((KeyedNetwork<TStore>)other);

  /// <summary>Takes in <paramref name="source"/>'s store, then its tables, then calls <see cref="OnJoined"/>. An override that does not call this moves none of them.</summary>
  /// <param name="source">The run this one replaces, of the same type.</param>
  public override void InheritStateFrom(BlockNetwork source) =>
    Join((KeyedNetwork<TStore>)source);

  /// <inheritdoc/>
  /// <exception cref="NotSupportedException">Always: a keyed run splits by node keys.</exception>
  public sealed override void OnSplitFragment(
    BlockNetwork original,
    IBlockAccessor world
  ) =>
    throw new NotSupportedException(
      $"A {NetworkType} run splits by node keys."
    );

  /// <inheritdoc/>
  public sealed override void OnSplitFragment(
    BlockNetwork original,
    IReadOnlySet<NodeKey> fragmentKeys
  ) {
    var run = (KeyedNetwork<TStore>)original;
    Store.Take(run.Store, fragmentKeys);
    for (int i = 0; i < _tables.Count; i++)
      _tables[i].Take(run._tables[i], fragmentKeys);
    OnShared(run, fragmentKeys);
  }

  /// <summary>Merges what <paramref name="other"/> holds outside the store and the tables, which are already in this run.</summary>
  /// <param name="other">The run that joined, about to be discarded.</param>
  protected virtual void OnJoined(KeyedNetwork<TStore> other) { }

  /// <summary>Gives this fragment its share of what has no key, after the store and the tables have moved.</summary>
  /// <param name="original">The fractured run.</param>
  /// <param name="keys">The nodes of this fragment.</param>
  protected virtual void OnShared(
    KeyedNetwork<TStore> original,
    IReadOnlySet<NodeKey> keys
  ) { }

  private void Join(KeyedNetwork<TStore> other) {
    Store.Absorb(other.Store);
    for (int i = 0; i < _tables.Count; i++)
      _tables[i].Absorb(other._tables[i]);
    OnJoined(other);
  }
}
