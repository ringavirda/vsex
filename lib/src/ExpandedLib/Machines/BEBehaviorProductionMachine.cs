using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ExpandedLib.Machines;

/// <summary>The periodic work a machine does: a server-side tick on a fixed interval, gated each time by <see cref="CanRunProduction"/>.</summary>
public abstract class BEBehaviorProductionMachine(BlockEntity blockentity)
  : BlockEntityBehavior(blockentity) {
  // Tick listener handle; 0 means no tick is registered.
  private long _productionTickId;

  /// <summary>Interval, in milliseconds, of the production tick.</summary>
  protected virtual int ProductionTickMs => 1000;

  /// <summary>Whether the machine is in an operational state this tick; false routes the tick to <see cref="OnIdleProductionTick"/>.</summary>
  protected virtual bool CanRunProduction =>
    ProductionReadiness.IsReady(Blockentity);

  /// <summary>Whether <see cref="Initialize"/> should register the production tick immediately; default true.</summary>
  protected virtual bool AutoStartProduction => true;

  public override void Initialize(ICoreAPI api, JsonObject properties) {
    base.Initialize(api, properties);
    if (api.Side == EnumAppSide.Server) {
      JoinGroup();
      StartIfAutomatic();
    }
  }

  internal void StartIfAutomatic() {
    if (AutoStartProduction)
      StartProductionTick();
  }

  internal bool IsTicking => _productionTickId != 0;

  /// <summary>Registers the production tick (idempotent, server-side only).</summary>
  public void StartProductionTick() {
    if (_productionTickId == 0 && Blockentity.Api?.Side == EnumAppSide.Server) {
      _productionTickId = Blockentity.RegisterGameTickListener(
        RunProductionTick,
        ProductionTickMs
      );
      if (!_stampRestored && _member == null)
        StampNow();
    }
  }

  /// <summary>Unregisters the production tick.</summary>
  public void StopProductionTick() {
    if (_productionTickId != 0) {
      Blockentity.UnregisterGameTickListener(_productionTickId);
      _productionTickId = 0;
    }
  }

  // Upper bound on a single production dt, as a multiple of the tick interval.
  private const float MaxCatchupTickMultiple = 2f;

  #region Game time

  // Calendar time (game hours) of the last simulated tick; -1 on a fresh machine. A Replay machine's cursor lives in its fast-forward member once registered.
  private double _lastTickHours = -1;
  private bool _stampRestored;
  private FastForwardMember? _member;
  private FastForwardDriver? _driver;
  private readonly FastForwardRecord _record = new();

  /// <summary>Calendar time, in game hours, the machine is simulated up to: its group's replay cursor on a <see cref="FastForwardMode.Replay"/> machine, the time of its last tick on an Off machine, or -1 before the first and always on a <see cref="FastForwardMode.Loaded"/> machine.</summary>
  public double LastTickHours =>
    RunsOnlyWhileLoaded ? -1 : _member?.CursorHours ?? _lastTickHours;

  /// <summary>Whether <see cref="FastForwardMode"/> is <see cref="FastForwardMode.Loaded"/>: the block entity's tree then takes no stamp and no fast-forward key.</summary>
  internal bool RunsOnlyWhileLoaded =>
    FastForwardMode == FastForwardMode.Loaded;

  /// <summary>Whether the machine takes the calendar time since its last stamp on its own tick listener: registered, server-side, not in a fast-forward group and not <see cref="FastForwardMode.Loaded"/>.</summary>
  internal bool TicksOnCalendar =>
    !RunsOnlyWhileLoaded && _member == null && _productionTickId != 0;

  /// <summary>Sets <paramref name="hours"/> as the calendar time the machine was simulated up to, as read back from a save; a Replay machine starts its cursor there when it initialises. Negative means none.</summary>
  public void RestoreLastTickHours(double hours) {
    _lastTickHours = hours;
    _stampRestored = hours >= 0;
  }

  /// <summary>How many bounded sub-ticks a machine replays to catch up the game time it spent unloaded. Read by nothing: the group's fast-forward replays that time.</summary>
  [Obsolete(
    "Away catch-up is replaced by the fast-forward replay; this is never read."
  )]
  protected virtual int MaxAwayCatchupSteps => 0;

  /// <summary>Sub-tick length, in seconds, used while catching up. Read by nothing: the group's fast-forward replays that time.</summary>
  [Obsolete(
    "Away catch-up is replaced by the fast-forward replay; this is never read."
  )]
  protected virtual float AwayCatchupStepSeconds => ProductionTickMs / 1000f;

  /// <summary>Whether the machine is a member of its fast-forward group, default the block's <c>fastForward</c> attribute (<c>"replay"</c>, <c>"off"</c> or <c>"loaded"</c>). A Replay machine's live tick stands aside while its group replays; an Off machine keeps the span of calendar time since its previous tick; a Loaded machine counts only the seconds its ticks cover. With no attribute the machine is Replay, or Loaded when its assembly or its block entity's was compiled against an exlib older than 0.9.0.</summary>
  protected virtual FastForwardMode FastForwardMode =>
    FastForwardModes.Of(Blockentity.Block, PredatesReplay);

  private bool PredatesReplay =>
    FastForwardModes.PredatesReplay(GetType())
    || FastForwardModes.PredatesReplay(Blockentity.GetType());

  /// <summary>Calendar time, in game hours, the tick now running covers. On a Replay machine the call's <c>dt</c> over 120, live and in a replay. On an Off machine the hours since the previous tick, at most <see cref="MaxGameHoursPerTick"/>; a tick split by <see cref="GameStepHours"/> shows each call's share. 0 on an Off machine's first tick, when the calendar moved back, and outside a tick. On a Loaded machine the call's <c>dt</c>, clamped only for an assembly compiled against an exlib older than 0.9.0, times the calendar's <c>SpeedOfTime * CalendarSpeedMul</c>, over 3600.</summary>
  public double TickGameHours { get; private set; }

  /// <summary>Longest slice, in game hours, one <see cref="OnProductionTick"/> call is handed on an Off machine; a longer span runs as several calls. 0, the default, hands the whole span to one call. Read on an Off machine only.</summary>
  protected virtual double GameStepHours => 0;

  /// <summary>Most game hours one tick hands on an Off machine, default 24; the rest of a longer span is dropped and the stamp moves to now. Read on an Off machine only.</summary>
  protected virtual double MaxGameHoursPerTick => 24;

  /// <summary>Whether the machine stands as in an unloaded chunk: its listener runs no tick, its stamp and cursor stay, and its fast-forward group is frozen. Default false.</summary>
  internal virtual bool StandsStill => false;

  private void StampNow() {
    if (Blockentity.Api?.World != null)
      _lastTickHours = GameTime.NowHours(Blockentity.Api.World);
  }

  private void JoinGroup() {
    if (
      FastForwardMode != FastForwardMode.Replay
      || Blockentity.Api?.ModLoader?.GetModSystem<BlockNetworkModSystem>()
        is not { } networks
    )
      return;
    _driver = networks.FastForward;
    _member = _driver.Register(
      Blockentity.Pos,
      _lastTickHours >= 0 ? _lastTickHours : null,
      step: RunMemberTick,
      intervalMs: ProductionTickMs,
      ticking: () => _productionTickId != 0,
      couplings: _record.Ports,
      peers: _record.Peers,
      declared: LayoutCouplings,
      away: () => StandsStill
    );
  }

  // A multiblock's layout cells couple with no code: whatever stands in one shares the machine's group.
  private IEnumerable<BlockPos> LayoutCouplings() =>
    Blockentity
      .GetBehavior<BEBehaviorMultiblockLayout>()
      ?.LayoutCells.Select(c => c.At)
    ?? [];

  /// <summary>Writes the machine's coupling positions and group peers into <paramref name="tree"/> as <c>ff_portsOff</c> and <c>ff_peersOff</c>, offsets from the machine's cell; a machine outside a group writes what it last held, and a Loaded machine writes nothing.</summary>
  internal void SaveFastForward(ITreeAttribute tree) {
    if (RunsOnlyWhileLoaded)
      return;
    if (_driver != null && _member != null)
      _record.Capture(_driver, _member);
    _record.Write(tree, Blockentity.Pos);
  }

  /// <summary>Takes <c>ff_portsOff</c> and <c>ff_peersOff</c>, or an older save's <c>ff_ports</c> and <c>ff_peers</c>, from <paramref name="tree"/> for the machine to join its group with when it initialises; a Loaded machine takes nothing.</summary>
  internal void RestoreFastForward(ITreeAttribute tree) {
    if (!RunsOnlyWhileLoaded)
      _record.Read(tree, Blockentity.Pos);
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    if (!SavesItsOwnFastForward)
      SaveFastForward(tree);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    if (!SavesItsOwnFastForward)
      RestoreFastForward(tree);
  }

  /// <summary>Gives a pasted machine the record its tree named: it joined its group before the tree was read.</summary>
  public override void OnPlacementBySchematic(
    ICoreServerAPI api,
    IBlockAccessor blockAccessor,
    BlockPos pos,
    Dictionary<int, Dictionary<int, int>> replaceBlocks,
    int centerrockblockid,
    Block layerBlock,
    bool resolveImports
  ) {
    base.OnPlacementBySchematic(
      api,
      blockAccessor,
      pos,
      replaceBlocks,
      centerrockblockid,
      layerBlock,
      resolveImports
    );
    _record.ForgetAbsolute();
    if (_driver != null && _member != null)
      _driver.Restore(_member, _record.Ports, _record.Peers);
  }

  // The two machine hosts write the keys beside pm_lastHours; one writer per tree.
  private bool SavesItsOwnFastForward =>
    Blockentity is BlockEntityProductionMachine or BlockEntityMultiblockMachine;

  private void LeaveGroup(bool removed) {
    if (_member == null || _driver == null)
      return;
    if (removed)
      _driver.Remove(Blockentity.Pos);
    else {
      _record.Capture(_driver, _member);
      _lastTickHours = _member.CursorHours;
      _driver.SetPresent(Blockentity.Pos, false);
    }
    _member = null;
    _driver = null;
  }

  private void RunProductionTick(float dt) {
    if (StandsStill)
      return;
    _stampRestored = false;
    if (_member == null || _driver == null) {
      RunAlone(dt);
      return;
    }
    if (_driver.IsHeld(Blockentity.Pos))
      return;
    using (FastForward.Step(_driver, Blockentity.Pos))
      RunMemberTick(dt);
  }

  private void RunAlone(float dt) {
    if (RunsOnlyWhileLoaded)
      RunLoadedTick(dt);
    else
      RunSpan(dt, SpanSinceStamp());
  }

  private void RunLoadedTick(float dt) {
    if (PredatesReplay)
      dt = ClampTick(dt);
    IGameCalendar? calendar = Blockentity.Api?.World?.Calendar;
    TickGameHours =
      calendar == null
        ? 0
        : dt * (double)calendar.SpeedOfTime * calendar.CalendarSpeedMul / 3600;
    try {
      RunGated(dt);
    } finally {
      TickGameHours = 0;
    }
  }

  private double SpanSinceStamp() =>
    _lastTickHours < 0 || Blockentity.Api?.World == null
      ? 0
      : Math.Max(0, GameTime.NowHours(Blockentity.Api.World) - _lastTickHours);

  private void RunSpan(float dt, double span) {
    span = Math.Min(span, MaxGameHoursPerTick);
    double step = GameStepHours;
    try {
      if (span > 0 && step > 0) {
        bool first = true;
        GameTime.CatchUp(
          span,
          (float)step,
          (int)Math.Min(Math.Ceiling(span / step) + 1, int.MaxValue),
          hours => {
            TickGameHours = hours;
            RunOneTick(first ? dt : 0f);
            first = false;
          }
        );
      } else {
        TickGameHours = span;
        RunOneTick(dt);
      }
    } finally {
      TickGameHours = 0;
    }
    StampNow();
  }

  private void RunMemberTick(float dt) {
    dt = ClampTick(dt);
    TickGameHours = dt / GameTime.MachineSecondsPerHour;
    try {
      RunGated(dt);
    } finally {
      TickGameHours = 0;
    }
  }

  private float ClampTick(float dt) =>
    GameMath.Min(dt, ProductionTickMs / 1000f * MaxCatchupTickMultiple);

  private void RunOneTick(float dt) => RunGated(ClampTick(dt));

  private void RunGated(float dt) {
    if (CanRunProduction)
      OnProductionTick(dt);
    else
      OnIdleProductionTick(dt);
  }

  #endregion

  /// <summary>Per-tick production logic; runs server-side only while <see cref="CanRunProduction"/>.</summary>
  protected abstract void OnProductionTick(float dt);

  /// <summary>Runs in place of <see cref="OnProductionTick"/> while the machine is not operational. Default: no-op.</summary>
  protected virtual void OnIdleProductionTick(float dt) { }

  /// <summary>Runs one production tick as the registered listener would, including the game-hour span or the Replay or Loaded machine's <c>dt</c> hours, the stamp, the <see cref="CanRunProduction"/> gate and the catch-up <c>dt</c> clamp. Never moves the calendar, checks no hold and runs no replay.</summary>
  internal void DriveProductionTick(float dt) {
    if (StandsStill)
      return;
    if (_member != null)
      RunMemberTick(dt);
    else
      RunAlone(dt);
  }

  /// <summary>Runs <see cref="OnIdleProductionTick"/> directly, bypassing <see cref="CanRunProduction"/>.</summary>
  internal void DriveIdleTick(float dt) => OnIdleProductionTick(dt);

  /// <summary>Forgets the tick handle so a later start registers a fresh listener.</summary>
  public override void OnBlockRemoved() {
    base.OnBlockRemoved();
    StopProductionTick();
    LeaveGroup(removed: true);
  }

  public override void OnBlockUnloaded() {
    base.OnBlockUnloaded();
    StopProductionTick();
    LeaveGroup(removed: false);
  }
}
