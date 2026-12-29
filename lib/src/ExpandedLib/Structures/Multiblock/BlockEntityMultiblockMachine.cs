using System;
using ExpandedLib.FastForwarding;
using ExpandedLib.Machines;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Structures;

/// <summary>
/// A <see cref="BlockEntityMultiblockStructure"/> that also runs a server-side production tick, hosted
/// via a <see cref="BEBehaviorProductionMachine"/>.
/// </summary>
public abstract class BlockEntityMultiblockMachine
  : BlockEntityMultiblockStructure,
    IProductionHostOwner {
  private readonly ProductionHost _process;

  protected BlockEntityMultiblockMachine() {
    // Must run before FromTreeAttributes and Initialize read it.
    _process = new ProductionHost(this, this);
    Behaviors.Add(_process);
  }

  int IProductionHostOwner.ProductionTickMs => ProductionTickMs;

  bool IProductionHostOwner.AutoStartProduction => AutoStartProduction;

#pragma warning disable CS0618
  int IProductionHostOwner.MaxAwayCatchupSteps => MaxAwayCatchupSteps;

  float IProductionHostOwner.AwayCatchupStepSeconds => AwayCatchupStepSeconds;
#pragma warning restore CS0618

  FastForwardMode IProductionHostOwner.FastForwardMode => FastForwardMode;

  double IProductionHostOwner.GameStepHours => GameStepHours;

  double IProductionHostOwner.MaxGameHoursPerTick => MaxGameHoursPerTick;

  bool IProductionHostOwner.StandsStill => StandsStill;

  void IProductionHostOwner.OnProductionTick(float dt) => OnProductionTick(dt);

  void IProductionHostOwner.OnIdleProductionTick(float dt) =>
    OnIdleProductionTick(dt);

  /// <summary>Interval (ms) of the production tick.</summary>
  protected virtual int ProductionTickMs => 1000;

  /// <summary>Whether the production tick registers as soon as the machine loads.</summary>
  protected virtual bool AutoStartProduction => StructureComplete;

  #region Away catch-up (game time)

  /// <summary>Longest slice, in game hours, one <see cref="OnProductionTick"/> call is handed on an Off machine; a longer
  /// span runs as several calls, only the first with the real <c>dt</c>. <c>0</c>, the default, hands the whole span to
  /// one call. Not read on a Replay machine.</summary>
  protected virtual double GameStepHours => 0;

  /// <summary>Most game hours one tick hands on an Off machine, default <c>24</c>; the rest of a longer span is
  /// dropped. Not read on a Replay machine.</summary>
  protected virtual double MaxGameHoursPerTick => 24;

  /// <summary>Whether the machine stands as in an unloaded chunk, for one whose parts reach into a chunk that is not
  /// loaded. Default <c>false</c>. While true neither <see cref="OnProductionTick"/> nor
  /// <see cref="OnIdleProductionTick"/> runs, the time stamp stays and the fast-forward group is frozen; the first tick
  /// after it catches up as after a load. Read on the server on every tick, so it must be cheap.</summary>
  protected virtual bool StandsStill => false;

  /// <summary>Whether the machine is a member of its fast-forward group, default the block's <c>fastForward</c>
  /// attribute (<c>"replay"</c>, <c>"off"</c> or <c>"loaded"</c>). A Replay machine's tick stands aside while its group
  /// replays the game time its real ticks did not cover; an Off machine keeps the span of calendar time since its
  /// previous tick; a Loaded machine counts only the seconds its ticks cover. With no attribute the machine is Replay,
  /// or Loaded when its assembly was compiled against an exlib older than 0.9.0.</summary>
  protected virtual FastForwardMode FastForwardMode =>
    FastForwardModes.Of(Block, FastForwardModes.PredatesReplay(GetType()));

  /// <summary>Calendar time, in game hours, the running <see cref="OnProductionTick"/> call covers: the call's
  /// <c>dt</c> over 120 on a Replay machine, the hours since the previous tick on an Off machine (<c>0</c> on its first
  /// tick, when the calendar moved back, and outside a tick), the <c>dt</c> at the calendar's speed on a Loaded
  /// machine.</summary>
  protected double TickGameHours => _process.TickGameHours;

  /// <summary>Bounded sub-ticks replayed to catch up game time spent unloaded. Read by nothing: the group's
  /// fast-forward replays that time.</summary>
  [Obsolete(
    "Away catch-up is replaced by the fast-forward replay; this is never read."
  )]
  protected virtual int MaxAwayCatchupSteps => 0;

  /// <summary>Sub-tick length (seconds) used while catching up. Read by nothing: the group's fast-forward replays
  /// that time.</summary>
  [Obsolete(
    "Away catch-up is replaced by the fast-forward replay; this is never read."
  )]
  protected virtual float AwayCatchupStepSeconds => ProductionTickMs / 1000f;

  // Persisted here, not by the behavior, to avoid a key collision in the flat tree.
  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    if (!_process.RunsOnlyWhileLoaded)
      tree.SetDouble("pm_lastHours", _process.LastTickHours);
    _process.SaveFastForward(tree);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    _process.RestoreLastTickHours(tree.GetDouble("pm_lastHours", -1));
    _process.RestoreFastForward(tree);
  }

  #endregion

  /// <summary>Per-tick production logic; runs server-side only while
  /// <see cref="BlockEntityMultiblockStructure.CanRunProduction"/>.</summary>
  protected abstract void OnProductionTick(float dt);

  /// <summary>Runs in place of <see cref="OnProductionTick"/> while the machine is not operational. Default: no-op.</summary>
  protected virtual void OnIdleProductionTick(float dt) { }

  /// <summary>Test seam: runs one production tick as the registered listener does, gate included.</summary>
  internal void DriveProductionTick(float dt) =>
    _process.DriveProductionTick(dt);
}
