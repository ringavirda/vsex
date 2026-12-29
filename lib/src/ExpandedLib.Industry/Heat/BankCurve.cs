using System;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Industry.Heat;

/// <summary>
/// The fall of a banked or out hearth by the calendar: Newton's law from the temperature at the cut toward
/// ambient plus the lift of the fire still in it, at a time constant. Once the hearth is under the out
/// temperature the fire is out, the lift is gone and it falls toward ambient alone.
/// </summary>
public sealed class BankCurve {
  private float _from;
  private float _lift;
  private float _reading;
  private double _hours;
  private double _seen = -1;
  private float _gap;

  /// <summary>Degrees C over ambient the curve rests at, as of the last <see cref="Read"/>. Before any, the lift
  /// loaded from the tree, or 0 with none.</summary>
  public float Lift => _lift;

  /// <summary>Game hours the last <see cref="Read"/> covered; 0 before any and once taken by
  /// <see cref="TakeGap"/>. Not saved.</summary>
  public float Gap => _gap;

  /// <summary>Returns <see cref="Gap"/> and sets it to 0.</summary>
  public float TakeGap() {
    float gap = _gap;
    _gap = 0f;
    return gap;
  }

  /// <summary>The hearth's temperature on the curve at the calendar's now, anchored at the first read after a
  /// cut.</summary>
  /// <remarks>Each read adds the calendar hours since the last (<paramref name="tickHours"/> at the least) to the hours since
  /// the cut, so a gap of any length lands on the curve. A hearth moved off its last reading is anchored anew; a
  /// lift that differs from the curve's re-anchors it at its last reading, the hours since that read going to
  /// the new lift.</remarks>
  /// <param name="body">The hearth; its temperature and ambient are read and not changed. The caller puts the
  /// result on it, else the next read anchors anew.</param>
  /// <param name="nowHours">The game hours the machine reads as now, <see cref="GameTime.NowHours"/>; 0 or
  /// more.</param>
  /// <param name="tickHours">Game hours this call's tick covers.</param>
  /// <param name="liftC">Degrees over ambient the curve rests at now; 0 for an out hearth.</param>
  /// <param name="tauHours">Time constant (game hours), above 0.</param>
  /// <param name="outTemp">Temperature (C) under which the fire is out, above ambient.</param>
  /// <returns>The temperature in C.</returns>
  public float Read(
    HeatBody body,
    double nowHours,
    float tickHours,
    float liftC,
    float tauHours,
    float outTemp
  ) {
    if (_seen < 0 || body.Temperature != _reading) {
      _from = body.Temperature;
      _lift = liftC;
      _hours = 0;
      _seen = nowHours;
    }
    double gap = Math.Max(tickHours, nowHours - _seen);
    if (liftC != _lift) {
      _from = At(_from, _lift, body.Ambient, _hours, tauHours, outTemp);
      _lift = liftC;
      _hours = 0;
    }
    _hours += gap;
    _seen = nowHours;
    _gap = (float)gap;
    _reading = At(_from, _lift, body.Ambient, _hours, tauHours, outTemp);
    return _reading;
  }

  /// <summary>Takes <paramref name="temperature"/> (C) as the last reading, for a host that settles the hearth
  /// there instead of on the curve's value.</summary>
  public void Rest(float temperature) => _reading = temperature;

  /// <summary>Game hours the curve takes to fall from <paramref name="from"/> to <paramref name="outTemp"/>
  /// while resting at <paramref name="resting"/>.</summary>
  /// <param name="from">Starting temperature (C).</param>
  /// <param name="resting">Temperature the curve falls toward (C), under <paramref name="outTemp"/>; at or
  /// above it the result is not a time.</param>
  /// <param name="tauHours">Time constant (game hours).</param>
  /// <param name="outTemp">Temperature (C) under which the fire is out.</param>
  /// <returns>The hours; 0 from or under <paramref name="outTemp"/>.</returns>
  public static double OutHoursFrom(
    double from,
    double resting,
    float tauHours,
    float outTemp
  ) =>
    from <= outTemp
      ? 0.0
      : tauHours * Math.Log((from - resting) / (outTemp - resting));

  /// <summary>Declares the curve's anchor as a subtree under <paramref name="key"/>: <c>from</c>, <c>lift</c>
  /// and <c>reading</c> as floats, <c>hours</c> and <c>seen</c> as doubles. A tree without it holds no
  /// anchor.</summary>
  /// <param name="state">The host's declared state.</param>
  /// <param name="key">Tree key of the subtree.</param>
  public void Declare(ExBlockState state, string key) =>
    state.Tree(
      key,
      tree => {
        var sub = new TreeAttribute();
        sub.SetFloat("from", _from);
        sub.SetFloat("lift", _lift);
        sub.SetFloat("reading", _reading);
        sub.SetDouble("hours", _hours);
        sub.SetDouble("seen", _seen);
        tree[key] = sub;
      },
      (tree, _) => {
        ITreeAttribute? sub = tree.GetTreeAttribute(key);
        _from = sub?.GetFloat("from") ?? 0f;
        _lift = sub?.GetFloat("lift") ?? 0f;
        _reading = sub?.GetFloat("reading") ?? 0f;
        _hours = sub?.GetDouble("hours") ?? 0.0;
        _seen = sub?.GetDouble("seen", -1.0) ?? -1.0;
      }
    );

  private static float At(
    float from,
    float liftC,
    float ambient,
    double hours,
    float tauHours,
    float outTemp
  ) {
    double resting = ambient + liftC;
    double start = from;
    if (liftC > 0f && from > outTemp && resting < outTemp) {
      double crossing = OutHoursFrom(from, resting, tauHours, outTemp);
      if (hours > crossing) {
        start = outTemp;
        resting = ambient;
        hours -= crossing;
      }
    }
    return (float)HeatFlow.Approach(start, resting, tauHours, 1.0, hours);
  }
}
