using System;
using System.Collections.Generic;
using ExpandedLib.Blocks;
using Vintagestory.API.Client;

namespace ExpandedLib.Motion;

/// <summary>Builds queued meshes ahead of their use, a few a client tick.</summary>
internal sealed class MeshWarm : IDisposable {
  private const int IntervalMs = 40;

  private readonly ICoreClientAPI _capi;
  private long _listener;

  /// <param name="capi">The client whose ticks the builds run on.</param>
  /// <param name="builds">The builds in order; each returns false when it found its mesh already made, which
  /// does not count against the tick. Emptied as they run.</param>
  /// <param name="perTick">Meshes built at each tick, 40 ms apart; less than 1 is read as 1.</param>
  /// <param name="ready">A tick at which it answers false builds nothing; null is always ready.</param>
  internal MeshWarm(
    ICoreClientAPI capi,
    Queue<System.Func<bool>> builds,
    int perTick,
    System.Func<bool>? ready = null
  ) {
    _capi = capi;
    if (builds.Count == 0)
      return;
    int most = Math.Max(1, perTick);
    _listener = capi.Event.RegisterGameTickListener(
      _ => {
        if (ready?.Invoke() == false)
          return;
        for (int built = 0; built < most && builds.Count > 0;)
          if (builds.Dequeue()())
            built++;
        if (builds.Count == 0)
          Dispose();
      },
      IntervalMs
    );
  }

  /// <summary>Stops the warm; builds not yet run stay undone.</summary>
  public void Dispose() {
    if (_listener == 0)
      return;
    _capi.Event.UnregisterGameTickListener(_listener);
    _listener = 0;
  }

  /// <summary>What each construction stage draws, first to last, as <c>selectiveElements</c> reads it.</summary>
  /// <param name="stages">The stages of a construction.</param>
  /// <param name="compose">The machine's refinement of a stage's elements; null for none.</param>
  internal static IEnumerable<string[]?> StageElements(
    ExConstructionStage[] stages,
    System.Func<string[]?, string[]?>? compose,
    IEnumerable<ExConstructionStage[]>? refitted = null
  ) {
    for (int stage = 0; stage < stages.Length; stage++) {
      string[] elements = ExRightClickConstruction.ShapeElementsThrough(
        stages,
        stage
      );
      yield return compose == null ? elements : compose(elements);
    }
    foreach (ExConstructionStage[] built in refitted ?? []) {
      string[] elements = ExRightClickConstruction.ShapeElementsThrough(
        built,
        built.Length
      );
      yield return compose == null ? elements : compose(elements);
    }
  }
}
