using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace ExpandedLib.DevTools;

/// <summary>The machine rows of a count. Loads the machines' chunk columns and the saved columns around them
/// together, keeps them for <see cref="WaitMs"/> so every layout check has run, writes the rows and unloads
/// them.</summary>
internal sealed class MachineCensus {
  /// <summary>Real milliseconds from the last column's load to the reading.</summary>
  public const int WaitMs = 10_000;

  private readonly ICoreServerAPI _api;
  private readonly WorldTally _tally;
  private readonly IReadOnlyCollection<(int X, int Z)> _machines;
  private readonly HashSet<(int X, int Z)> _loaded = [];
  private readonly Action _done;
  private readonly Action<Exception> _failed;
  private int _pending;

  /// <summary>Starts loading. Call on the main thread.</summary>
  /// <param name="api">The server that holds the save.</param>
  /// <param name="tally">Takes the rows.</param>
  /// <param name="machines">The chunk columns that hold a machine; at least one.</param>
  /// <param name="saved">Every column that may be loaded; a neighbour outside it is left alone, or the load
  /// would generate it.</param>
  /// <param name="done">Called once the rows are written.</param>
  /// <param name="failed">Called in place of <paramref name="done"/> when the reading throws.</param>
  public MachineCensus(
    ICoreServerAPI api,
    WorldTally tally,
    IReadOnlyCollection<(int X, int Z)> machines,
    IReadOnlySet<(int X, int Z)> saved,
    Action done,
    Action<Exception> failed
  ) {
    _api = api;
    _tally = tally;
    _machines = machines;
    _done = done;
    _failed = failed;
    foreach ((int x, int z) in machines)
      for (int dx = -1; dx <= 1; dx++)
        for (int dz = -1; dz <= 1; dz++)
          if (saved.Contains((x + dx, z + dz)))
            _loaded.Add((x + dx, z + dz));
    _pending = _loaded.Count;
    foreach ((int x, int z) in _loaded)
      api.WorldManager.LoadChunkColumnPriority(
        x,
        z,
        new ChunkLoadOptions { KeepLoaded = true, OnLoaded = Arrived }
      );
  }

  private void Arrived() {
    if (--_pending == 0)
      _api.Event.RegisterCallback(_ => Read(), WaitMs);
  }

  private void Read() {
    try {
      int layers = _api.WorldManager.MapSizeY / GlobalConstants.ChunkSize;
      foreach ((int x, int z) in _machines)
        for (int y = 0; y < layers; y++) {
          IServerChunk chunk =
            _api.WorldManager.GetChunk(x, y, z)
            ?? throw new InvalidOperationException(
              $"column {x} {z} did not load"
            );
          foreach (BlockEntity entity in chunk.BlockEntities.Values)
            _tally.AddMachine(entity);
        }
      foreach ((int x, int z) in _loaded)
        _api.WorldManager.UnloadChunkColumn(x, z);
      _done();
    } catch (Exception e) {
      _failed(e);
    }
  }
}
