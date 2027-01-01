using System;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Machines;
using ExpandedLib.Networks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Benches;

/// <summary>
/// What every mechanical-energy bench has in common: a place on the mpshaft
/// run, a stroke counted in shaft angle, and reads that turn the live run into a speed and a torque. A stroke is
/// one bite: something goes under the tooling, the turning shaft runs it down, and the products leave.
/// </summary>
public abstract class BlockEntityMpBench
  : BlockEntityMachineStation,
    IMpEnergyConsumer,
    IProductionReadiness {
  private readonly BEBehaviorMpDrive _membership;

  protected BlockEntityMpBench() {
    // Added in the constructor: BlockEntity fans FromTreeAttributes and Initialize out over Behaviors.
    _membership = new BEBehaviorMpDrive(this, () => RunPos);
    Behaviors.Add(_membership);
    Behaviors.Add(new HostProcess(this));
  }

  /// <summary>The network manager this bench is registered with; the setter writes through for test injection.</summary>
  public BlockNetworkModSystem? NetworkSystem {
    get => _membership.NetworkSystem;
    protected set => _membership.NetworkSystem = value;
  }

  // The stroke advances on its own 250 ms clock, not the network's 1 s tick.
  private const int StrokeTickMs = 250;

  /// <summary>The stroke clock; advances the stroke by the shaft's angle each tick.</summary>
  // No away-catch-up: a stroke needs the run turning; nothing to replay after an absence.
  private sealed class HostProcess(BlockEntityMpBench owner)
    : BEBehaviorProductionMachine(owner) {
    protected override int ProductionTickMs => StrokeTickMs;

    protected override void OnProductionTick(float dt) =>
      owner.AdvanceStroke(dt);

    protected override void OnIdleProductionTick(float dt) =>
      owner.AdvanceStroke(dt);
  }

  #region Readiness

  /// <summary>Whether the bench has work this tick. A stroke is the only thing its clock advances.</summary>
  public bool IsReadyToProduce => IsStroking;

  /// <summary>Always <c>false</c>: an idle bench keeps its clock regardless.</summary>
  public bool StopsProductionWhenNotReady => false;

  #endregion

  #region The stroke

  // Radians of input shaft left in the stroke; 0 means idle, persisted across reload.
  // The legacy key is the shear's original field name, kept as a fallback.
  [Persist(RemainingKey, Legacy = LegacyShearKey)]
  private float _remaining;

  // The radians the bench's node had turned when _remaining was last set; unset after a reload, until the next stroke tick.
  private double? _remainingAt;

  /// <summary>Whether a stroke is under way.</summary>
  public bool IsStroking => _remaining > 0f;

  /// <summary>Radians of input shaft left in the stroke, zero or more.</summary>
  public float Remaining => _remaining;

  /// <summary>Seconds the stroke has left at the shaft's present speed; zero when the shaft is at rest.</summary>
  public float SecondsLeft => Speed > 0f ? _remaining / Speed : 0f;

  /// <summary>The whole stroke in radians of input shaft, above zero.</summary>
  protected abstract float StrokeRad { get; }

  /// <summary>Whether the stroke has moved at all since it began.</summary>
  protected bool StrokeMoved => IsStroking && _remaining < StrokeRad;

  /// <summary>How far through the stroke the work is, 0 to 1; 0 when no stroke runs.</summary>
  public float StrokeProgress =>
    IsStroking ? Math.Clamp(1f - _remaining / StrokeRad, 0f, 1f) : 0f;

  // Armed by BeginStroke(); the first advance with the run turning sets the radians left from the strike phase.
  private bool _alignToStrike;

  /// <summary>The radians of input shaft from the run's present phase to the strike its stroke ends on, in the
  /// sense the run turns; above 0 and at most twice <see cref="StrokeRad"/>, the second turn being a bench
  /// that waits a whole stroke for a cut it cannot enter part way. Null for a bench whose stroke is not phased to
  /// the drive.</summary>
  protected virtual float? StrikeDistanceRad => null;

  /// <summary>Starts a stroke of <see cref="StrokeRad"/> that ends on the next strike once the run turns; only arms
  /// the stroke.</summary>
  protected void BeginStroke() {
    SetRemaining(StrokeRad);
    _alignToStrike = true;
  }

  /// <summary>Starts a stroke that has <paramref name="rad"/> of input shaft left; only arms the stroke.</summary>
  /// <param name="rad">Radians of input shaft to the stroke's end, above zero. More than <see cref="StrokeRad"/> for a
  /// bench whose tooling waits for the drive before its stroke begins.</param>
  protected void BeginStroke(float rad) {
    SetRemaining(rad);
    _alignToStrike = false;
  }

  private void SetRemaining(float rad) {
    _remaining = rad;
    _remainingAt = TurnedRad;
  }

  // The radians left as the run stands now, which turns on with the network's steps between two stroke ticks; zero or
  // less once the run has passed the stroke's end and the stroke tick has not yet come.
  private float RemainingNow =>
    _remainingAt is { } at
      ? _remaining - (float)Math.Abs(TurnedRad - at)
      : _remaining;

  /// <summary>Called on every advance, stroke or not, with the radians of input shaft the run turned in it; zero
  /// when the run is at rest.</summary>
  /// <param name="rad">Radians turned, zero or more.</param>
  protected virtual void Turned(float rad) { }

  /// <summary>Whether the operator is working the bench. A bench that is not held keeps turning its drive clip but
  /// does not advance its stroke; true for a bench that runs on the drive alone.</summary>
  protected virtual bool Held => true;

  /// <summary>Abandons the stroke without completing it, leaving whatever is under the tooling to the
  /// caller.</summary>
  protected void AbandonStroke() => _remaining = 0f;

  /// <summary>Advances the stroke by the shaft's |speed| x <paramref name="dt"/> radians; a stopped run or a bench
  /// that is not <see cref="Held"/> holds the tooling in place. A run at rest advances it once more while
  /// <see cref="TurnedToRest"/>.</summary>
  /// <param name="dt">Seconds since the last advance, zero or more.</param>
  /// <returns>True when the stroke completed on this advance.</returns>
  public bool AdvanceStroke(float dt) {
    Turned(Speed * dt);
    if (Api?.Side == EnumAppSide.Server) {
      SyncStop();
      WatchRun();
    }
    if (!IsStroking || (Speed <= 0f && !TurnedToRest))
      return false;
    if (!Held) {
      SetRemaining(_remaining);
      return false;
    }

    AlignToStrike();
    SetRemaining(StrokeLeft(dt));
    if (_remaining > 0f) {
      MarkDirty();
      return false;
    }
    _remaining = 0f;
    CompleteStroke();
    return true;
  }

  /// <summary>Called on the server each stroke tick before the stroke advances, for what the bench reads off its run
  /// beside the speed.</summary>
  protected virtual void WatchRun() { }

  // Sets the radians left from the strike phase on the first read with the run turning.
  private void AlignToStrike() {
    if (!_alignToStrike || !IsStroking || Speed <= 0f)
      return;
    _alignToStrike = false;
    if (StrikeDistanceRad is { } toStrike)
      SetRemaining(toStrike);
  }

  /// <summary>Whether a run now at rest turned the node in the step it stopped in, by radians <see cref="StrokeLeft"/>
  /// has yet to count. Always false for a bench that counts speed by time.</summary>
  protected virtual bool TurnedToRest => false;

  /// <summary>The radians of input shaft left in the stroke after a tick of <paramref name="dt"/> seconds with the
  /// run turning; zero or less ends it. Called only while a stroke is under way and the run is turning or
  /// <see cref="TurnedToRest"/>.</summary>
  /// <param name="dt">Seconds since the last advance, above zero.</param>
  protected virtual float StrokeLeft(float dt) => _remaining - Speed * dt;

  /// <summary>The angle since the stroke began at which the cut ends; the cut spans the arc before it.</summary>
  protected virtual float CutEndRad => StrokeRad / 2f;

  /// <summary>The part of the run's next step that lies in a cut of <paramref name="arcRad"/>, 0 to 1, from where
  /// the run stands now; zero when no stroke runs. A stroke at rest, in the cut or not, holds the load it stopped
  /// under: 1 in the cut and 0 outside it.</summary>
  /// <param name="speed">Shaft speed in rad/s; its size is read, as the stroke advances on it.</param>
  /// <param name="arcRad">The cut's arc in radians, from <see cref="StrokeCut.Arc"/>.</param>
  protected float CutShareNow(float speed, float arcRad) {
    if (!IsStroking)
      return 0f;
    AlignToStrike();
    speed = MathF.Abs(speed);
    float angle = StrokeRad - RemainingNow;
    if (speed <= 0f)
      return StrokeCut.InCut(angle, 2f * CutEndRad, arcRad) ? 1f : 0f;
    return StrokeCut.CutShare(
      angle,
      speed * RunStepMs / 1000f,
      2f * CutEndRad,
      arcRad
    );
  }

  // Milliseconds between the steps of the run the bench loads.
  private int RunStepMs =>
    NetworkSystem?.GetNetworkAt(NodeKey.Centre(RunPos))?.StepIntervalMs
    ?? StrokeTickMs;

  /// <summary>What the bench does when the clock runs out. Called with the stroke already cleared.</summary>
  protected abstract void CompleteStroke();

  #endregion

  #region Handing things back

  /// <summary>The stack a job's output code names, or null when it names nothing.</summary>
  protected ItemStack? Resolve(string code, int quantity) {
    var location = new AssetLocation(code);
    Item? item = Api!.World.GetItem(location);
    if (item != null)
      return new ItemStack(item, quantity);

    Block? block = Api.World.GetBlock(location);
    if (block != null)
      return new ItemStack(block, quantity);

    Api.Logger.Warning(
      "[{0}] {1} job output '{2}' names no item or block; the stroke produced nothing.",
      Block?.Code?.Domain ?? "exlib",
      Block?.Code?.Path ?? "bench",
      code
    );
    return null;
  }

  /// <summary>Where a stack the bench hands out spawns, in world coordinates: the place the bench works at, on the
  /// surface the piece lies on. The top of the principal cell unless the bench names a place of its own.</summary>
  protected virtual Vec3d DropAt => Pos.ToVec3d().Add(0.5, 1.0, 0.5);

  /// <summary>Drops <paramref name="stack"/> at <see cref="DropAt"/>.</summary>
  protected void Eject(ItemStack? stack) {
    if (stack == null || Api?.World == null || Pos == null)
      return;
    Api.World.SpawnItemEntity(stack, DropAt);
  }

  #endregion

  #region Network

  /// <summary>The cell whose node on the run the bench reads: its own, unless the run meets it at a port on
  /// another cell of its footprint.</summary>
  protected virtual BlockPos RunPos => Pos;

  /// <summary>The run at the bench's node, as of the last network step.</summary>
  protected MpRunReading Run => _membership.Read();

  /// <summary>Angle of the bench's node on the run in rad as its turning parts are drawn, signed and unwrapped; 0 on no run.</summary>
  protected double DrawnAngleRad => Run.DrawnAngleRad;

  /// <summary>Radians the bench's node on the run has turned, signed; unlike <see cref="DrawnAngleRad"/> it does not
  /// change when a slipping coupling locks. 0 on no run.</summary>
  protected double TurnedRad => Run.TurnedRad;

  /// <summary>Shaft speed of the run (rad/s) this tick as the bench's turning parts are drawn, signed; 0 on no run.</summary>
  protected float DrawnSpeedRadS => Run.DrawnSpeedRadS;

  // The run's speed in rad/s, zero or more, as of the last sync or save; a client holds no runs.
  [Persist(RunSpeedKey)]
  private float _runSpeed;

  /// <summary>Shaft speed of the run (rad/s), whichever way it turns; zero means at rest. This tick's on the server,
  /// the last sync's on a client.</summary>
  protected float Speed =>
    Api?.Side == EnumAppSide.Client ? _runSpeed : MathF.Abs(Run.SpeedRadS);

  // Whether the stop of the run under the present stroke has been sent; a turning run clears it.
  private bool _stopSent;

  // A turning stroke syncs on every advance; one that stops advances no more, so its stop is sent here.
  private void SyncStop() {
    if (Speed > 0f) {
      _stopSent = false;
      return;
    }
    if (!IsStroking || _stopSent)
      return;
    _stopSent = true;
    MarkDirty();
  }

  /// <summary>Standing torque (N*m) of the bench's input shaft and fast pulley on the run.</summary>
  public abstract float StandingNm { get; }

  /// <summary>What the bench draws off the run: its stroke's demand while working, nothing while idle.</summary>
  public abstract float LoadTorque(float speed);

  #endregion

  #region Persistence

  private const string RemainingKey = "benchRemaining";
  private const string LegacyShearKey = "shearRemaining";
  private const string RunSpeedKey = "benchRunSpeed";

  public override void ToTreeAttributes(ITreeAttribute tree) {
    _runSpeed = Speed;
    base.ToTreeAttributes(tree);
  }

  #endregion
}
