namespace ExpandedLib.Networks;

/// <summary>How a network type holds its state.</summary>
public enum NetworkState {
  /// <summary>One state for the whole run.</summary>
  Pool,

  /// <summary>Each member holds its own.</summary>
  Cell,

  /// <summary>Stored by node key, and split by key on a fracture (<see cref="BlockNetwork.SupportsPartialSplit"/>).</summary>
  Keyed,
}
