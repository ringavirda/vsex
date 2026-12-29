using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace ExpandedLib.Networks;

/// <summary>One value per <see cref="NodeKey"/> of a network, moved with the nodes when a run merges or splits.</summary>
/// <typeparam name="T">The value held at a node.</typeparam>
/// <param name="combine">Called by <see cref="Absorb"/> and <see cref="Take"/> for a key held on both sides, with the value held here and the one coming in; what it returns is kept. The incoming value is kept when null.</param>
public sealed class KeyedTable<T>(Func<T, T, T>? combine = null)
  : IReadOnlyDictionary<NodeKey, T>,
    IKeyedTable {
  private readonly Dictionary<NodeKey, T> _values = [];

  /// <summary>The value at <paramref name="key"/>. Setting it replaces what is held, without the combining rule.</summary>
  /// <exception cref="KeyNotFoundException">Read of a key the table does not hold.</exception>
  public T this[NodeKey key] {
    get => _values[key];
    set => _values[key] = value;
  }

  /// <inheritdoc/>
  public int Count => _values.Count;

  /// <inheritdoc/>
  public IEnumerable<NodeKey> Keys => _values.Keys;

  /// <inheritdoc/>
  public IEnumerable<T> Values => _values.Values;

  /// <inheritdoc/>
  public bool ContainsKey(NodeKey key) => _values.ContainsKey(key);

  /// <inheritdoc/>
  public bool TryGetValue(NodeKey key, [MaybeNullWhen(false)] out T value) =>
    _values.TryGetValue(key, out value);

  /// <summary>Removes every entry.</summary>
  public void Clear() => _values.Clear();

  /// <summary>Moves every entry of <paramref name="other"/> into this table. <paramref name="other"/> keeps its entries and is meant to be discarded.</summary>
  /// <param name="other">The table of the run that joins.</param>
  public void Absorb(KeyedTable<T> other) {
    foreach (var (key, value) in other._values)
      Put(key, value);
  }

  /// <summary>Moves the entries of <paramref name="other"/> at <paramref name="keys"/> into this table, removing them from <paramref name="other"/>.</summary>
  /// <param name="other">The table to take from.</param>
  /// <param name="keys">The nodes to take; keys <paramref name="other"/> does not hold are ignored.</param>
  public void Take(KeyedTable<T> other, IReadOnlySet<NodeKey> keys) {
    foreach (var key in keys)
      if (other._values.Remove(key, out var value))
        Put(key, value);
  }

  /// <summary>Removes every entry whose key is not in <paramref name="keys"/>.</summary>
  /// <param name="keys">The nodes to keep; a key the table does not hold adds nothing.</param>
  public void Retain(IReadOnlySet<NodeKey> keys) {
    foreach (var key in _values.Keys)
      if (!keys.Contains(key))
        _values.Remove(key);
  }

  /// <inheritdoc/>
  public IEnumerator<KeyValuePair<NodeKey, T>> GetEnumerator() =>
    _values.GetEnumerator();

  IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

  private void Put(NodeKey key, T value) =>
    _values[key] =
      combine != null && _values.TryGetValue(key, out var held)
        ? combine(held, value)
        : value;

  void IKeyedTable.Absorb(IKeyedTable other) => Absorb((KeyedTable<T>)other);

  void IKeyedTable.Take(IKeyedTable other, IReadOnlySet<NodeKey> keys) =>
    Take((KeyedTable<T>)other, keys);
}
