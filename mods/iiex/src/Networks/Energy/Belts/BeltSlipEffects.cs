using System;
using System.Collections.Generic;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Motion;
using IronIndustryExpanded.Shared;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Energy.Belts;

/// <summary>Where a slipping belt rubs one pulley: the arc of rim the strap wraps.</summary>
/// <param name="Centre">The pulley's axis at its cell's centre, in world blocks.</param>
/// <param name="Axis">The shaft's axis.</param>
/// <param name="Rim">The drawn rim radius, in blocks.</param>
/// <param name="Facing">The middle of the wrap, in radians in the plane across the axis, laid out as
/// <c>BeltMesh</c> lays its in-plane coordinates.</param>
/// <param name="Wrap">The angle the strap wraps, in radians.</param>
internal readonly record struct BeltSlipRim(
  Vec3d Centre,
  EnumAxis Axis,
  float Rim,
  float Facing,
  float Wrap
);

/// <summary>
/// What a client shows of a slipping belt: grey smoke off the wrapped rim of each pulley it slips on and a looped
/// squeal there, both growing with the slip speed. Runs a 100 ms client tick only while shown; smoke is spawned only
/// for a rim within <see cref="Range"/> of the eye that <see cref="MotionView.Paused"/> does not stand still.
/// </summary>
internal sealed class BeltSlipEffects : IDisposable {
  /// <summary>The looped squeal of a slipping belt.</summary>
  public static readonly AssetLocation Squeal = IiexSounds.BeltSlip;

  /// <summary>Blocks from the eye within which smoke is spawned and the squeal carries.</summary>
  public const float Range = 24f;

  /// <summary>Slip speed, in metres per second of belt over rim, at which smoke and squeal are at their fullest.</summary>
  public const float FullSlipMs = 3f;

  private static readonly int SmokeColor = ColorUtil.ToRgba(100, 60, 60, 60);

  private const int TickMs = 100;
  private const int MaxRims = 2;

  private readonly ICoreClientAPI _capi;
  private readonly BeltSlipRim[] _rims = new BeltSlipRim[MaxRims];
  private readonly ExSoundLoop?[] _sounds = new ExSoundLoop?[MaxRims];
  private readonly float[] _carry = new float[MaxRims];
  private int _count;
  private float _puffsPerTick;
  private long _listener = -1;

  /// <summary>Builds the effects for one belt; shows nothing until <see cref="Show"/>.</summary>
  /// <param name="capi">The client the smoke and sound play on.</param>
  public BeltSlipEffects(ICoreClientAPI capi) {
    _capi = capi;
  }

  /// <summary>True while smoke and squeal are shown.</summary>
  public bool Shown => _count > 0;

  /// <summary>Shows the slip on <paramref name="rims"/>, or stops it: an empty list or a slip speed at or under 0
  /// stops the tick and fades the squeal. A changed set of rims restarts the squeal at the new ones.</summary>
  /// <param name="rims">The rims the belt slips on, at most two; any past the second are ignored.</param>
  /// <param name="slipMs">The belt's speed over the rim, in metres per second; scales the smoke and the squeal's
  /// volume up to <see cref="FullSlipMs"/>.</param>
  public void Show(IReadOnlyList<BeltSlipRim> rims, float slipMs) {
    if (rims.Count == 0 || slipMs <= 0f) {
      Stop();
      return;
    }
    int count = Math.Min(rims.Count, MaxRims);
    bool moved = count != _count;
    for (int i = 0; i < count && !moved; i++)
      moved = !rims[i].Centre.Equals(_rims[i].Centre);
    if (moved)
      StopSounds();
    float t = Math.Clamp(slipMs / FullSlipMs, 0f, 1f);
    _puffsPerTick = 0.5f + 2.5f * t;
    float volume = 0.3f + 0.7f * t;
    for (int i = 0; i < count; i++) {
      _rims[i] = rims[i];
      ExSoundLoop sound = _sounds[i] ??= new ExSoundLoop(Squeal, volume, Range);
      sound.Volume = volume;
      sound.Update(_capi, rims[i].Centre.AsBlockPos, true);
    }
    _count = count;
    if (_listener < 0)
      _listener = _capi.Event.RegisterGameTickListener(OnTick, TickMs);
  }

  /// <summary>Spawns this tick's smoke at each shown rim within <see cref="Range"/> of <paramref name="eye"/> and
  /// not past the player's <c>motionpause</c> distance, at points spread over the wrapped arc; does nothing while
  /// nothing is shown.</summary>
  /// <param name="eye">The player's eye, in world blocks.</param>
  public void Tick(Vec3d eye) {
    for (int i = 0; i < _count; i++) {
      BeltSlipRim rim = _rims[i];
      if (
        eye.SquareDistanceTo(rim.Centre.X, rim.Centre.Y, rim.Centre.Z)
          > Range * Range
        || Standing(rim)
      )
        continue;
      _carry[i] += _puffsPerTick;
      for (; _carry[i] >= 1f; _carry[i] -= 1f)
        Puff(rim);
    }
  }

  private bool Standing(in BeltSlipRim rim) =>
    MotionView
      .For(_capi)
      .Paused(
        new Cuboidd(
          rim.Centre.X - rim.Rim,
          rim.Centre.Y - rim.Rim,
          rim.Centre.Z - rim.Rim,
          rim.Centre.X + rim.Rim,
          rim.Centre.Y + rim.Rim,
          rim.Centre.Z + rim.Rim
        )
      );

  /// <summary>Stops the tick and fades the squeal out; <see cref="Show"/> starts them again.</summary>
  public void Stop() {
    if (_listener >= 0)
      _capi.Event.UnregisterGameTickListener(_listener);
    _listener = -1;
    _count = 0;
    StopSounds();
  }

  /// <summary>Stops everything and frees the sounds, for a pulley removed or unloaded.</summary>
  public void Dispose() => Stop();

  private void OnTick(float dt) {
    if (_capi.World.Player?.Entity?.CameraPos is { } eye)
      Tick(eye);
  }

  private void StopSounds() {
    for (int i = 0; i < MaxRims; i++) {
      _sounds[i]?.Dispose();
      _sounds[i] = null;
      _carry[i] = 0f;
    }
  }

  private void Puff(BeltSlipRim rim) {
    double angle =
      rim.Facing + (_capi.World.Rand.NextDouble() - 0.5) * rim.Wrap;
    double u = rim.Rim * Math.Cos(angle);
    double v = rim.Rim * Math.Sin(angle);
    double across = (_capi.World.Rand.NextDouble() - 0.5) * 0.15;
    Vec3d at = rim.Centre.Clone();
    switch (rim.Axis) {
      case EnumAxis.X:
        at.Add(across, u, v);
        break;
      case EnumAxis.Y:
        at.Add(u, across, v);
        break;
      default:
        at.Add(u, v, across);
        break;
    }
    ExParticles.Spawn(
      _capi.World,
      SmokeColor,
      at,
      new Vec3d(0.05, 0.05, 0.05),
      new Vec3f(-0.1f, 0.1f, -0.1f),
      new Vec3f(0.1f, 0.3f, 0.1f),
      1f,
      1f,
      1.5f,
      0f,
      0.3f,
      0.6f,
      EnumParticleModel.Quad,
      EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -60f),
      EvolvingNatFloat.create(EnumTransformFunction.LINEAR, 0.8f)
    );
  }
}
