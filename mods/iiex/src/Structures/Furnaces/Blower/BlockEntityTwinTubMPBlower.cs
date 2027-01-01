using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Machines;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Networks.Energy;
using IronIndustryExpanded.Structures.Machines.StrokeCounter;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Blower;

/// <summary>
/// Mechanically driven pair of bellows that pushes cold ambient air into the blast main. A pipe
/// node that produces into its own network, driven by a <see cref="BEBehaviorMPFillerPort"/>.
/// </summary>
[BlockEntityRegister]
public class BlockEntityTwinTubMPBlower : BlockEntityPipe, IMotionSource {
  /// <summary>
  /// Structure-local cell hosting the mechanical-power port: the axle cell of the 2x6x4 footprint, on
  /// the west face in the block's north frame.
  /// </summary>
  private static readonly Vec3i MpPortCell = new(0, 1, 0);

  /// <summary>Structure-local cell hosting the blast connector, on the north face in the block's north frame.</summary>
  private static readonly Vec3i BlastPortCell = new(0, 1, -2);

  // Axle speed sampled on the last blow tick; written server-side, serialized for the client HUD.
  [Persist("blowerSpeed")]
  private float _lastSpeed;

  private const float RadPerSecondPerSpeed = NetworkUnit.RadPerSecond;

  // The drawn tubs turn at 10 rpm when they deliver TwinTubBlowerOutputPerSecond.
  private const float DrawnRadPerSecond = 10f * GameMath.TWOPI / 60f;

  // Each tub strokes once an axle turn.
  private const float StrokesPerTurn = 2f;

  // Frames of the shape's cycle clip, one axle turn.
  internal const int CycleFrames = 60;

  private const float LidSeconds = 29f / 30f;

  // Frames of the 60-frame cycle clip where the puffs sound, half a turn apart: PistonB's lowest key (13) and the
  // frame half a cycle on (43), which is not PistonA's drawn lowest key (39).
  internal static readonly float[] DeliveryFrames = [13f, 43f];

  private const float BeatVolume = 0.4f;
  private const float BeatRange = 16f;

  // Real milliseconds the crank's angle is left to turn before its mean is read.
  internal const long MeanWindowMs = 1000;

  // Real milliseconds over which the crank's running mean follows its window reads, the speed a replay blows.
  internal const long RunningMeanMs = 60000;

  // A window read this many times the running mean or more is a wheel still spinning up, and restarts the running mean.
  internal const float RunningRestartRatio = 1.25f;

  // Window reads in a full running mean.
  internal const int RunningFullReads = (int)(RunningMeanMs / MeanWindowMs);

  // Seconds over which the load of a drive that hunts follows the main's gauge.
  internal const float LoadFollowSeconds = 15f;

  // A blow at under this share of the last one's speed is a drive its load stalls.
  internal const float StallShare = 0.5f;

  // Whether the drive has been stalled by its load: loaded at the last stroke's gauge it stands on a full main and races
  // on an empty one. Never cleared.
  [Persist("blowerHunts")]
  private bool _hunts;

  // The gauge in kPa the axle is loaded at; null before the first blow and on an open connector.
  private float? _loadKPa;
  private float _loadSpeed;

  private float? _lastAngle;
  private float? _meanAngle;
  private float? _meanSpeed;
  private float? _runningSpeed;
  private int _runningReads;
  private long? _warmMs;
  private long _meanMs;
  private long _meanNetworkId;
  private float? _lastBeatFrame;
  private long _beatNetworkId;
  private long _lastNetworkId;
  private float _strokeRemainder;
  private BlockPos? _portCell;

  // What DrawnMotion answers, filled in place so a frame allocates nothing: main thread, read before the next call.
  private readonly MotionClip[] _cycle = new MotionClip[1];
  private MotionState? _atRest;
  private MotionState? _cycling;
  private bool _turned;

  private static readonly MotionState Rest = new([]);

  /// <summary>The placed rotation, read from the block; shared by the port lookup and the footprint.</summary>
  private int Angle =>
    (Block as Structures.Furnaces.Blower.BlockTwinTubMPBlower)?.StructureAngle
    ?? 0;

  /// <summary>True once the player has paid every construction stage; the bellows blow only then.</summary>
  public bool IsConstructed =>
    GetBehavior<ExRightClickConstructable>()?.IsComplete ?? false;

  public BlockEntityTwinTubMPBlower() {
    Behaviors.Add(new BEBehaviorFastForward(this, OnBlowTick, 1000));
  }

  private BEBehaviorMotion? Layer => GetBehavior<BEBehaviorMotion>();

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (api.Side == EnumAppSide.Client)
      RegisterGameTickListener(OnClientTick, 33);
    if (this.IsOverAir() || Layer is not { } motion)
      return;
    motion.Drive(
      new MotionSetup {
        State = DrawnMotion,
        Compose = ComposeCounter,
        Sourced = Counter?.NeedlePaths() ?? [],
      }
    );
    motion.WarmStages();
    // A shut lid is the shape's rest pose.
    if (Counter?.LidOpen == true)
      motion.Play(LidClip, 0f);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    bool wasFitted = Counter?.Fitted ?? false;
    bool wasOpen = Counter?.LidOpen ?? false;
    base.FromTreeAttributes(tree, worldForResolving);
    if (Api?.Side != EnumAppSide.Client || Layer is not { } motion)
      return;
    if ((Counter?.Fitted ?? false) != wasFitted)
      motion.Refresh();
    if ((Counter?.LidOpen ?? false) != wasOpen) {
      motion.Throw(
        LidClip,
        wasOpen ? CounterLidClips.Open : CounterLidClips.Shut,
        LidSeconds
      );
    }
  }

  private BEBehaviorStrokeCounter? Counter =>
    GetBehavior<BEBehaviorStrokeCounter>();

  private string LidClip =>
    Counter?.LidOpen == true ? CounterLidClips.Open : CounterLidClips.Shut;

  private string[]? ComposeCounter(string[]? built) {
    if (
      Counter is not { } counter
      || Api is not ICoreClientAPI capi
      || !counter.ReadsShape(built)
      || ExMeshCache.SharedShape(capi, ExMeshCache.ShapePathOf(Block))
        is not { } shape
    )
      return built;
    return counter.ComposeElements(built, shape);
  }

  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    _portCell = null;
    Layer?.Refresh();
  }

  /// <summary>Rest, so the box lookups do not ask <see cref="DrawnMotion"/>: the layout has no moving
  /// part.</summary>
  public MotionState? Motion => Rest;

  // The cycle holds the frame the axle last turned it to; before the first turn no clip plays.
  private MotionState DrawnMotion() {
    if (Port() is { IsTurning: true } port) {
      _cycle[0] = new MotionClip("cycle", CycleFrame(port));
      _turned = true;
    }
    IReadOnlyList<MotionOffset>? needles = Counter?.NeedleOffsets();
    return _turned
      ? _cycling ??= new MotionState(_cycle, needles)
      : _atRest ??= new MotionState([], needles);
  }

  /// <summary>The cycle clip's frame at the angle of the axle the <paramref name="port"/> couples, one clip per
  /// axle turn, in the sense the shape's +X turns.</summary>
  internal float CycleFrame(BEBehaviorMPFillerPort port) =>
    MPAnim.FrameFromAngle(
      // The mirrored hand's port is on the far face while its shape still turns about +X.
      Mirrored ? -port.DrivenAngleRad : port.DrivenAngleRad,
      CycleFrames
    );

  private bool Mirrored =>
    Block?.GetBehavior<BlockBehaviorExSideChoice>() is { IsMirrored: true };

  private void OnClientTick(float dt) {
    BEBehaviorMPFillerPort? port = Port();
    if (port == null) {
      _lastBeatFrame = null;
      return;
    }
    bool turning = port.IsTurning;
    long networkId = port.Network?.networkId ?? 0;
    if (!turning || networkId != _beatNetworkId)
      _lastBeatFrame = null;
    _beatNetworkId = networkId;
    if (turning)
      Beat(CycleFrame(port), CycleFrames);
  }

  private void Beat(float frame, int totalFrames) {
    if (
      _lastBeatFrame is { } last
      && CrossedDelivery(last, frame, totalFrames, DeliveryFrames)
    )
      ExSounds.PlayLocal(
        Api.World,
        Pos,
        ExSounds.Bellows,
        BeatVolume,
        BeatRange,
        false
      );
    _lastBeatFrame = frame;
  }

  /// <summary>True when the cycle swept across any of <paramref name="deliveryFrames"/> between
  /// <paramref name="last"/> and <paramref name="cur"/>, forward or backward on the loop of
  /// <paramref name="totalFrames"/>; the step taken is the shorter way round the loop. Two crossings in one step still answer true once.</summary>
  internal static bool CrossedDelivery(
    float last,
    float cur,
    int totalFrames,
    float[] deliveryFrames
  ) {
    if (totalFrames <= 1)
      return false;
    float step = cur - last;
    step -= totalFrames * MathF.Round(step / totalFrames);
    if (step == 0f)
      return false;
    foreach (float frame in deliveryFrames) {
      float ahead = step > 0f ? frame - last : last - frame;
      ahead -= totalFrames * MathF.Floor(ahead / totalFrames);
      if (ahead > 0f && ahead <= MathF.Abs(step))
        return true;
    }
    return false;
  }

  /// <summary>Loads the axle with the back-pressure of the main at the blast connector, read before the tubs
  /// blow, then samples the axle and pushes air into the network. One blower a main: a second producer tops
  /// the pool to the ceiling and loads the blower that ticks after it at the ceiling.</summary>
  private void OnBlowTick(float dt) {
    if (FastForward.Replaying && IsWarming()) {
      WarmStep(dt);
      return;
    }
    long nowMs = Api.World.ElapsedMilliseconds;
    if (_warmMs != null) {
      _meanMs = nowMs;
      _warmMs = null;
    }
    BlowTick(dt, nowMs, Port()?.Network?.AngleRad, FastForward.Replaying);
  }

  /// <summary>Whether a replay second should still read the wheel as it turns: the crank has a turning read and the
  /// running mean is not yet full.</summary>
  private bool IsWarming() =>
    Api.Side == EnumAppSide.Server
    && _meanSpeed is > 0f
    && _runningReads < RunningFullReads
    && Port()?.Network != null;

  /// <summary>A replay second blown at the wheel's own read: the vanilla network takes a second of its own ticks, which
  /// a replay does not run and all machines on the line share (<see cref="ReplayedLine"/>), and the crank is read on a clock
  /// that runs a second a call, as the replay's real time stands still. The furnace's draw in the same second loads the
  /// wheel as it does live.</summary>
  private void WarmStep(float dt) {
    long startMs = _warmMs ?? Api.World.ElapsedMilliseconds;
    _warmMs = startMs + 1000;
    float? angle = Port()?.Network is { } network
      ? ReplayedLine.AngleAfterStep(network, startMs)
      : null;
    BlowTick(dt, _warmMs.Value, angle, false);
  }

  private void BlowTick(float dt, long nowMs, float? angle, bool replaying) {
    BEBehaviorMPFillerPort? port = Port();
    long networkId = port?.Network?.networkId ?? 0;
    float ratio = port?.GearedRatio ?? 1f;
    LoadAndBlow(
      CrankSpeed(angle, networkId, ratio, nowMs, PortSpeed(), replaying),
      dt
    );
    if (Api.Side != EnumAppSide.Server)
      return;
    FeedStrokes(angle, networkId, ratio);
  }

  private void LoadAndBlow(float speed, float dt) {
    if (Port() is { } axle)
      axle.Resistance = PortLoad(LoadGaugeKPa(MainGaugeKPa(dt), speed, dt));
    Blow(speed, dt);
  }

  // The main's gauge as it stands; on a drive that hunts, the last load's gauge moved toward it for dt seconds.
  private float LoadGaugeKPa(float gaugeKPa, float speed, float dt) {
    if (speed < _loadSpeed * StallShare && _loadKPa is > 0f)
      _hunts = true;
    _loadSpeed = speed;
    if (gaugeKPa < 0f) {
      _loadKPa = null;
      return 0f;
    }
    if (_hunts && _loadKPa is { } held)
      gaugeKPa =
        held + (gaugeKPa - held) * (1f - MathF.Exp(-dt / LoadFollowSeconds));
    _loadKPa = gaugeKPa;
    return gaugeKPa;
  }

  /// <summary>Strokes the pistons make in a minute at axle speed <paramref name="speed"/>.</summary>
  public static float StrokesPerMinute(float speed) =>
    speed * RadPerSecondPerSpeed * StrokesPerTurn * 60f / GameMath.TWOPI;

  /// <summary>The axle speed the tubs blow at: the crank's mean speed over the real time since the angle was last
  /// read, once <see cref="MeanWindowMs"/> has passed. Each read also moves a running mean over
  /// <see cref="RunningMeanMs"/>, restarted at a read of <see cref="RunningRestartRatio"/> times the mean or more; a
  /// replay blows that running mean.</summary>
  /// <param name="angleRad">The network's unwrapped angle in radians, or null when no axle is coupled.</param>
  /// <param name="networkId">The id of the network the angle belongs to.</param>
  /// <param name="gearedRatio">The port's gearing: the axle turns this many times the network's angle.</param>
  /// <param name="nowMs">The world's elapsed real milliseconds; it stands still across a fast-forward replay.</param>
  /// <param name="portSpeed">The port's speed now, in network speed units.</param>
  /// <param name="replaying">True inside a fast-forward replay step, where the network does not turn.</param>
  /// <returns>The crank's mean speed in network speed units; the running mean while replaying, the last mean before
  /// the first read, and <paramref name="portSpeed"/> on the first call, with no angle, after a change of network and
  /// while the port is not turning (<paramref name="portSpeed"/> of 0 or under), each of which restarts the mean.</returns>
  public float CrankSpeed(
    float? angleRad,
    long networkId,
    float gearedRatio,
    long nowMs,
    float portSpeed,
    bool replaying
  ) {
    if (
      replaying
      && _meanSpeed is { } held
      && networkId == _meanNetworkId
      && portSpeed > 0f
    )
      return _runningSpeed ?? held;
    if (
      angleRad is not { } angle
      || _meanAngle is not { } last
      || networkId != _meanNetworkId
      || portSpeed <= 0f
    ) {
      _meanAngle = angleRad;
      _meanMs = nowMs;
      _meanNetworkId = networkId;
      _meanSpeed = portSpeed;
      _runningSpeed = null;
      _runningReads = 0;
      return portSpeed;
    }
    long elapsedMs = nowMs - _meanMs;
    if (elapsedMs < MeanWindowMs)
      return _meanSpeed ?? portSpeed;
    _meanSpeed =
      System.Math.Abs(angle - last)
      * System.Math.Abs(gearedRatio)
      / RadPerSecondPerSpeed
      / (elapsedMs / 1000f);
    if (
      _runningSpeed is { } running
      && _meanSpeed.Value < running * RunningRestartRatio
    ) {
      _runningReads++;
      float weight = MathF.Max(
        1f / _runningReads,
        1f - MathF.Exp(-elapsedMs / (float)RunningMeanMs)
      );
      _runningSpeed = running + (_meanSpeed.Value - running) * weight;
    } else {
      _runningSpeed = _meanSpeed;
      _runningReads = 1;
    }
    _meanAngle = angle;
    _meanMs = nowMs;
    return _meanSpeed.Value;
  }

  /// <summary>Counts the strokes of the turns the port's axle has completed since the last call; the part of a
  /// stroke left over carries to the next call. The first call, a null angle and a change of network only record
  /// the angle.</summary>
  /// <param name="angleRad">The network's unwrapped angle in radians, or null when no axle is coupled.</param>
  /// <param name="networkId">The id of the network the angle belongs to.</param>
  /// <param name="gearedRatio">The port's gearing: the axle turns this many times the network's angle.</param>
  public void FeedStrokes(float? angleRad, long networkId, float gearedRatio) {
    if (angleRad is not { } angle) {
      _lastAngle = null;
      return;
    }
    if (_lastAngle is { } last && networkId == _lastNetworkId) {
      _strokeRemainder +=
        System.Math.Abs(angle - last)
        * System.Math.Abs(gearedRatio)
        / GameMath.TWOPI
        * StrokesPerTurn;
      int whole = (int)_strokeRemainder;
      _strokeRemainder -= whole;
      if (whole > 0)
        GetBehavior<BEBehaviorStrokeCounter>()?.CountStrokes(whole);
    }
    _lastAngle = angle;
    _lastNetworkId = networkId;
  }

  /// <summary>Records <paramref name="speed"/> for the readout and blows for <paramref name="dt"/> seconds,
  /// recording the offer on its main in <see cref="BlastMain"/>; does nothing before the last construction
  /// stage is paid.</summary>
  private void Blow(float speed, float dt) {
    if (!IsConstructed)
      return;
    if (speed != _lastSpeed) {
      _lastSpeed = speed;
      MarkDirty();
    }
    ProduceAir(speed, dt);
    PipeNetwork? net = BlastNetwork();
    // The blower's own node joins no main, so its pipe readout shows the main's state it blows into; a connector with no
    // pipe on it shows none.
    if (net?.State != null && Api.Side == EnumAppSide.Server)
      OnNetworkUpdate(net.Nodes.Count < 2 ? null : net.State);
  }

  /// <summary>
  /// Blows <paramref name="dt"/> seconds of air into this blower's main at axle speed
  /// <paramref name="speed"/> and records the offer on it (<see cref="BlastMain.Blow"/>); a speed of 0 or under
  /// records a stopped blower.
  /// </summary>
  /// <returns>
  /// Litres landed; 0 at a speed of 0 or under, at the pressure ceiling, and on a client. A
  /// <see cref="CeilingPressure"/> of 1 atm or under fills the main to 1 atm and records a stopped blower.
  /// </returns>
  public float ProduceAir(float speed, float dt) {
    if (BlastNetwork() is not { } net)
      return 0f;

    // Cold blast: air enters at ambient temperature; preheating is the cowper's job.
    return BlastMain.Blow(
      net,
      Pos,
      BlastInlet(net),
      DeliveredPerSecond(speed) * dt,
      dt,
      AmbientTemperature,
      MathF.Max(1f, CeilingPressure)
    );
  }

  /// <summary>The gauge in kPa the tubs blow against for a tick of <paramref name="dt"/> seconds: the run's at the
  /// blast connector's cell, as the furnace on it last settled it within two ticks (<see cref="BlastMain.GaugeKPa"/>)
  /// or else as its pool stands; -1 where no network stands there or the run holds the connector's own cell
  /// alone, an open connector that blows into the air.</summary>
  private float MainGaugeKPa(float dt) {
    BlockPos cell = ExOrientation.GlobalPos(
      Pos,
      BlastPortCell.X,
      BlastPortCell.Y,
      BlastPortCell.Z,
      Angle
    );
    if (
      NetworkSystem?.GetNetworkAt(cell)
      is not PipeNetwork { State: not null } net
    )
      return -1f;
    if (net.Nodes.Count < 2)
      return -1f;
    return BlastMain.GaugeKPa(net, 2f * dt);
  }

  /// <summary>The node of <paramref name="net"/> the tubs blow into: the blast connector's cell where it is one of
  /// its nodes, else this block's own.</summary>
  private BlockPos BlastInlet(PipeNetwork net) {
    BlockPos cell = ExOrientation.GlobalPos(
      Pos,
      BlastPortCell.X,
      BlastPortCell.Y,
      BlastPortCell.Z,
      Angle
    );
    return net.Nodes.Contains(cell) ? cell : Pos;
  }

  /// <summary>The pipe network the blast connector joins, or this block's own network where no connector
  /// stands in its cell.</summary>
  private PipeNetwork? BlastNetwork() {
    BlockPos cell = ExOrientation.GlobalPos(
      Pos,
      BlastPortCell.X,
      BlastPortCell.Y,
      BlastPortCell.Z,
      Angle
    );
    return (
        NetworkSystem?.GetNetworkAt(cell) ?? NetworkSystem?.GetNetworkAt(Pos)
      ) as PipeNetwork;
  }

  /// <summary>The network's absolute pressure in atm at which the blower stops: ambient plus
  /// <see cref="IiexValues.TwinTubBlowerCeilingKPa"/>.</summary>
  public static float CeilingPressure =>
    1f + IiexValues.TwinTubBlowerCeilingKPa / BlastOperatingPoint.AtmosphereKPa;

  /// <summary>Air in m3 the tubs deliver per radian of crank: the output at the drawn 10 rpm over that angular
  /// speed.</summary>
  public static float VolumePerRadian =>
    IiexValues.TwinTubBlowerOutputPerSecond / 1000f / DrawnRadPerSecond;

  /// <summary>The load in network units the tubs put on their axle against a main at
  /// <paramref name="gaugeKPa"/>: the gauge up to <see cref="IiexValues.TwinTubBlowerCeilingKPa"/> times the
  /// air a radian, over <see cref="IiexValues.TwinTubBlowerShaftEfficiency"/> and
  /// <see cref="NetworkUnit.TorqueNm"/>. 0 at or under 0 kPa.</summary>
  /// <param name="gaugeKPa">Pressure over ambient in kPa; negative reads as 0.</param>
  public static float PortLoad(float gaugeKPa) =>
    GameMath.Clamp(gaugeKPa, 0f, IiexValues.TwinTubBlowerCeilingKPa)
    * 1000f
    * VolumePerRadian
    / IiexValues.TwinTubBlowerShaftEfficiency
    / NetworkUnit.TorqueNm;

  /// <summary>Litres of air a second the blower delivers into its network at axle speed
  /// <paramref name="speed"/>: the air a crank radian times the crank's angular speed, with no cap; 0 at a
  /// speed of 0 or under.</summary>
  public static float DeliveredPerSecond(float speed) =>
    GameMath.Max(speed, 0f) * RadPerSecondPerSpeed * VolumePerRadian * 1000f;

  /// <summary>Ambient air temperature at the bellows in degrees Celsius, falling back to the configured
  /// world ambient where no climate is available.</summary>
  private float AmbientTemperature =>
    HeatBody.AmbientAt(Api?.World, Pos, ExlibValues.AmbientTemperature);

  /// <summary>The axle speed of the drawn 10 rpm, at which the tubs deliver
  /// <see cref="IiexValues.TwinTubBlowerOutputPerSecond"/>.</summary>
  public const float RatedSpeed = DrawnRadPerSecond / RadPerSecondPerSpeed;

  /// <summary>Axle speed as a fraction of <see cref="RatedSpeed"/>; above 1 over the drawn 10 rpm.</summary>
  public static float SpeedFraction(float speed) => speed / RatedSpeed;

  /// <summary>The driving axle's speed, or 0 when no axle is coupled to the port cell.</summary>
  private float PortSpeed() {
    var port = Port();
    return port is { IsTurning: true } ? port.Speed : 0f;
  }

  private BEBehaviorMPFillerPort? Port() {
    _portCell ??= ExOrientation.GlobalPos(
      Pos,
      MpPortCell.X,
      MpPortCell.Y,
      MpPortCell.Z,
      Angle
    );
    return this.BlockEntityAt<BlockEntity>(_portCell)
      ?.GetBehavior<BEBehaviorMPFillerPort>();
  }

  /// <summary>The block info of the box <paramref name="forPlayer"/> looks at. Every box of a finished machine gives
  /// its readings, the pipe readout and the bellows' state; the counter's seat also gives the counter's strokes with
  /// the pipe readout and its rate and air after it.</summary>
  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    string? looked = ControlHit.LookedAt(Block, Api.World, Pos, forPlayer).Id;
    // Pipe readout first (the counter's strokes from the behaviour loop, medium, throughput, pressure), then the
    // counter's rate and air, then the bellows' own state.
    base.GetBlockInfo(forPlayer, dsc);
    if (
      IsConstructed
      && looked
        == Structures.Furnaces.Blower.BlockTwinTubMPBlower.CounterControl
      && GetBehavior<BEBehaviorStrokeCounter>()
        is { Fitted: true, LidOpen: true }
    ) {
      dsc.AppendLine(
        Lang.Get(
          "iiex:strokecounter-rate",
          (int)System.Math.Round(StrokesPerMinute(_lastSpeed))
        )
      );
      dsc.AppendLine(
        Lang.Get(
          "iiex:strokecounter-air",
          ExMeasure.FlowRate(DeliveredPerSecond(_lastSpeed))
        )
      );
    }
    if (!IsConstructed)
      return;

    BlowerReadout.Append(
      dsc,
      "iiex",
      ShownRun,
      DeliveredPerSecond(_lastSpeed),
      SpeedFraction(_lastSpeed),
      CeilingPressure
    );
  }

  /// <summary>A click on the counter's seat: the counter in hand fits it, a wrench takes the fitted one off and an
  /// empty hand opens or shuts its lid. Runs the verb on the server only.</summary>
  /// <returns>True when the click was a counter verb; false on an unfinished machine or a held item with no verb.</returns>
  public bool UseCounter(IPlayer byPlayer) {
    if (
      !IsConstructed
      || GetBehavior<BEBehaviorStrokeCounter>()
        ?.Verb(byPlayer, byPlayer.InventoryManager?.ActiveHotbarSlot)
        is not { } verb
    )
      return false;
    ControlPress.Take(byPlayer, Pos);
    if (Api.Side == EnumAppSide.Server)
      verb();
    return true;
  }
}
