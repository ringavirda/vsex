using System;

namespace IronIndustryExpanded.BlockStructures.Forming.BlockEntities;

/// <summary>
/// The progress a client draws between two syncs of a cut: the last synced progress carried forward at the synced rate,
/// never running back and never more than <see cref="DrawAheadSeconds"/> of travel ahead of the last sync. The server
/// ticks the cut four times a second, so a clip set from the synced progress alone steps at that rate.
/// </summary>
internal sealed class FeedCarry {
  /// <summary>Seconds of a cut's travel the drawing may run ahead of the last synced progress: two cut ticks.</summary>
  public const float DrawAheadSeconds = 0.5f;

  private float _clock;
  private float _pSync;
  private float _rateSync;
  private float _tSync;
  private float _pLast;

  /// <summary>Takes a sync. A progress under what was last drawn does not pull the drawing back.</summary>
  /// <param name="progress">The synced progress, 0 to 1.</param>
  /// <param name="rate">The synced progress gained per real second, 0 or more.</param>
  public void Synced(float progress, float rate) {
    _pSync = progress;
    _rateSync = rate;
    _tSync = _clock;
  }

  /// <summary>Moves the clock on; called once each frame.</summary>
  /// <param name="dt">Seconds elapsed since the last call, 0 or more.</param>
  public void Tick(float dt) => _clock += dt;

  /// <summary>Carries the progress forward to the clock.</summary>
  /// <returns>The progress to draw, 0 to 1; never under the previous return until a sync restarts it.</returns>
  public float Advance() {
    _pLast = Math.Max(
      _pLast,
      Math.Min(
        _pSync + _rateSync * (_clock - _tSync),
        Math.Min(1f, _pSync + _rateSync * DrawAheadSeconds)
      )
    );
    return _pLast;
  }

  /// <summary>Runs the drawn progress down to 0 at a full cut's pace over <paramref name="seconds"/>.</summary>
  /// <param name="dt">Seconds elapsed since the last call, 0 or more.</param>
  /// <param name="seconds">Seconds a full cut takes to run back, above 0.</param>
  /// <returns>The progress to draw, 0 to 1; never over the previous return.</returns>
  public float Lower(float dt, float seconds) {
    _pLast = Math.Max(0f, _pLast - dt / seconds);
    return _pLast;
  }

  /// <summary>Forgets what was drawn, as when the piece changes or no pass runs.</summary>
  public void Reset() => _pLast = 0f;

  /// <summary>Puts the synced and drawn progress at <paramref name="progress"/> with no rate.</summary>
  /// <param name="progress">0 to 1.</param>
  internal void Set(float progress) {
    _pSync = progress;
    _pLast = progress;
    _rateSync = 0f;
  }
}
