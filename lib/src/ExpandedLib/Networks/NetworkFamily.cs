using System;

namespace ExpandedLib.Networks;

/// <summary>A network type as <see cref="BlockNetworkModSystem.Register"/> takes it.</summary>
/// <param name="Type">The network type key blocks name in their network behaviour.</param>
/// <param name="Create">Builds a fresh network of the type on the graph it is given.</param>
/// <param name="State">How the type holds its state. A description: the graph does not read it.</param>
/// <param name="WaitsForChunks">True when a run does not step while any of its nodes is in an unloaded chunk. A description: the network's own step holds it.</param>
/// <param name="StepMs">Milliseconds of server time between steps; a value below <see cref="BlockNetworkModSystem.ListenerIntervalMs"/> steps once per listener fire. Read in place of <see cref="BlockNetwork.StepIntervalMs"/>.</param>
/// <param name="Legacy">True for a type kept for what already uses it. A description: the graph does not read it.</param>
public sealed record NetworkFamily(
  string Type,
  Func<BlockNetworkModSystem, BlockNetwork> Create,
  NetworkState State,
  bool WaitsForChunks,
  int StepMs = 1000,
  bool Legacy = false
);
