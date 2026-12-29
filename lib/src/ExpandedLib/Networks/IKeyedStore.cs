using System.Collections.Generic;

namespace ExpandedLib.Networks;

/// <summary>The node store of a <see cref="KeyedNetwork{TStore}"/>: what it holds is per <see cref="NodeKey"/> and moves with the nodes.</summary>
/// <typeparam name="TStore">The implementing store itself.</typeparam>
public interface IKeyedStore<TStore>
  where TStore : IKeyedStore<TStore> {
  /// <summary>Every node held, with its index in the store.</summary>
  IReadOnlyDictionary<NodeKey, int> Nodes { get; }

  /// <summary>Takes in every node of <paramref name="other"/> with what it holds, when its run merges into this store's run. <paramref name="other"/> must be left as it was: <see cref="KeyedNetwork{TStore}.OnJoined"/> may still read it.</summary>
  /// <param name="other">The store of the run that joins.</param>
  void Absorb(TStore other);

  /// <summary>Takes the nodes keyed in <paramref name="keys"/> out of <paramref name="source"/>'s holdings into this store, when this store's run is split off that run.</summary>
  /// <param name="source">The store of the fractured run, which is discarded after every fragment has taken its share.</param>
  /// <param name="keys">The nodes of this fragment; keys <paramref name="source"/> does not hold are ignored.</param>
  void Take(TStore source, IReadOnlySet<NodeKey> keys);
}
