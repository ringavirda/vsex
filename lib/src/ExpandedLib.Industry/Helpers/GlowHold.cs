using System;
using ExpandedLib.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Industry.Helpers;

/// <summary>Holds a falling glow step of one block entity for <see cref="Hours"/> game hours, so a block whose
/// light falls and rises inside a few ticks relights once. Server only; the client takes the held level the
/// server saved in the entity's tree, which the entity reads with <see cref="Load"/>.</summary>
public sealed class GlowHold {
  /// <summary>Game hours a lower glow step must have lasted before the block steps down to it, empty (0)
  /// included; a rise is taken at once.</summary>
  public const double Hours = 0.1;

  private const double NotLower = -1;
  private const string GlowKey = "glow";
  private const string LowerSinceKey = "glowLowerSince";

  private double _lowerSince = NotLower;
  private long _tick;

  /// <summary>The glow level to publish for a live reading.</summary>
  /// <param name="be">The block entity; its tick listener re-checks a pending fall each second.</param>
  /// <param name="live">The level the block's state gives now, 0-24.</param>
  /// <param name="lit">The level last published, 0-24.</param>
  /// <param name="recheck">Called each second while a fall is pending; reads the live level again and calls
  /// <see cref="Held"/>.</param>
  /// <returns>A rise or an unchanged level at once; a fall once <paramref name="live"/> has stood for
  /// <see cref="Hours"/>, otherwise <paramref name="lit"/>. Off the server, <paramref name="live"/>.</returns>
  public byte Held(BlockEntity be, byte live, byte lit, Action recheck) {
    if (be.Api?.Side != EnumAppSide.Server)
      return live;
    if (live >= lit) {
      End(be);
      return live;
    }
    double now = GameTime.NowHours(be.Api.World);
    if (_lowerSince < 0) {
      _lowerSince = now;
      Listen(be, recheck);
    }
    if (now - _lowerSince < Hours)
      return lit;
    End(be);
    return live;
  }

  /// <summary>Starts the re-check tick of a fall saved pending; call from Initialize.</summary>
  public void Resume(BlockEntity be, Action recheck) {
    if (be.Api?.Side == EnumAppSide.Server && _lowerSince >= 0)
      Listen(be, recheck);
  }

  /// <summary>Ends a pending fall and its tick.</summary>
  public void End(BlockEntity be) {
    _lowerSince = NotLower;
    if (_tick != 0) {
      be.UnregisterGameTickListener(_tick);
      _tick = 0;
    }
  }

  /// <summary>Writes the published level and the pending fall.</summary>
  public void Save(ITreeAttribute tree, byte lit) {
    tree.SetInt(GlowKey, lit);
    tree.SetDouble(LowerSinceKey, _lowerSince);
  }

  /// <summary>Reads what <see cref="Save"/> wrote.</summary>
  /// <returns>False, with <paramref name="lit"/> 0, when the tree holds none.</returns>
  public bool Load(ITreeAttribute tree, out byte lit) {
    lit = 0;
    if (!tree.HasAttribute(GlowKey))
      return false;
    lit = (byte)tree.GetInt(GlowKey);
    _lowerSince = tree.GetDouble(LowerSinceKey, NotLower);
    return true;
  }

  private void Listen(BlockEntity be, Action recheck) {
    if (_tick == 0)
      _tick = be.RegisterGameTickListener(_ => recheck(), 1000);
  }
}
