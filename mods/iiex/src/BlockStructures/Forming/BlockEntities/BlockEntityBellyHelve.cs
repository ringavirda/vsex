using System;
using System.Collections.Generic;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Machines;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Forming.BlockEntities;

/// <summary>
/// Block entity for <see cref="BlockBellyHelve"/>: the ring cell's load on the "mpshaft" run, the stroke clock that
/// lands a blow per cam drop, the prop and the work on the pad. On a client it draws the cam ring and the helve at the
/// stroke's angle.
/// </summary>
[BlockEntityRegister]
public class BlockEntityBellyHelve
  : BlockEntity,
    IMpEnergyMeanLoad,
    IMpEnergyReadingLoad,
    IMpEnergyStorage,
    IMpDriveHost,
    IControlStates,
    IRenderer {
  /// <summary>The synced key of the prop's bit, which the post's clips follow.</summary>
  public const string PropKey = "helveProp";

  // Radians by which two sums of the same steps may part by rounding.
  private const double OffsetTolerance = 1e-3;

  /// <summary>Milliseconds between the stroke clock's ticks.</summary>
  public const int StrokeTickMs = 250;

  /// <summary>Energy of one blow (J): the lift of the helve's moving mass through its 0.125 rad swing.</summary>
  public const float BlowEnergyJ = 3210f;

  /// <summary>Cams on the ring, so blows in one turn of the shaft.</summary>
  public const int Cams = 3;

  /// <summary>The angle one lift is drawn over (rad): 60 degrees of the 120 between cams.</summary>
  public const float LiftArc = MathF.PI / 3f;

  /// <summary>Shaft speed above which the cams meet a helve still falling and no blow lands (rad/s): 40 rpm.</summary>
  public const float RidingRadS = 40f * MathF.Tau / 60f;

  /// <summary>Seconds one step of the "mpshaft" network turns the run, which the load is averaged over.</summary>
  public const float NetworkStepS = 0.2f;

  /// <summary>Standing torque (N*m) the ring's cell adds to the run: the main cell's friction and the ring's
  /// journals.</summary>
  public const float StandingTorqueNm = 70f;

  /// <summary>The angle of a full lift (rad): the helve's swing about its gudgeons.</summary>
  public const float SwingRad = 0.125f;

  /// <summary>How far past a full lift the prop holds the helve, in lifts: one voxel over the lifter's two.</summary>
  public const float PropLift = 1.5f;

  /// <summary>Seconds the helve takes to fall to the pad after a cam lets go.</summary>
  public const float FallS = 0.25f;

  /// <summary>Change in shaft speed (rad/s) that is sent to the clients at once; a turning run is sent again every
  /// <see cref="SyncTicks"/> ticks.</summary>
  public const float SpeedSyncRadS = 0.05f;

  /// <summary>Stroke ticks between two syncs of a steadily turning run.</summary>
  public const int SyncTicks = 20;

  /// <summary>Work temperature above which a blow throws sparks (C), as vanilla's anvil does.</summary>
  public const float SparkTempC = 800f;

  // Height above the anvil cell's floor of the work's top: the pad's 10 voxels and a half of the 6 high grid.
  private const float SparkHeight = 13f / 16f;

  // bellyhelve.json's numbers, in shape voxels: the pad's top, the beam's pivot (y, z) and the head face's bottom edge.
  private const float PadTop = 26f;
  private const float PivotY = 33.6f;
  private const float PivotZ = -40f;
  private const float FaceBottomY = 28f;
  private const float FaceNearZ = 5.373f;
  private const float FaceFarZ = 10.573f;

  // The work grid's columns under the head face, inclusive.
  private const int FaceMinX = 4;
  private const int FaceMaxX = 11;
  private const int FaceMinZ = 5;
  private const int FaceMaxZ = 10;

  private const float PropEaseS = 0.8f;

  // The beam rises in PropRiseS so it is clear before the post stands under it, and holds PropHoldS after a knock-out
  // while the post lays back.
  private const float PropRiseS = 0.3f;
  private const float PropHoldS = 0.3f;

  // The post's clips at 30 frames a second, first frame to last.
  private const float PropSeconds = 30f / 30f;
  private const float UnpropSeconds = 20f / 30f;

  // Mid-way through the free arc between a drop and the next lift, where a helve at rest lies on the work or its pad.
  private const float RestPhase = MathF.PI / 2f;

  private static readonly MpCamLoad CamLoad = new(BlowEnergyJ, Cams, LiftArc);

  private const string SpeedKey = "helveSpeed";
  private const string SettleKey = "helveSettle";
  private const string PadKey = "helvePad";
  private const string StalledKey = "helveStalled";
  private const string LoadPhaseKey = "helveLoadPhase";
  private const string RunAngleKey = "helveRunAngle";

  private readonly MpDriveJoin _join;
  private bool _propped = true;
  private float _loadPhase = RestPhase;
  private float _loadFrom = RestPhase;
  private long _loadStep = -1;
  private BellyHelvePad? _pad;

  private readonly BEBehaviorTurningParts _turning;
  private readonly BEBehaviorMotion _motion;
  private IReadOnlyList<MotionAttachment> _carried = [];
  private string _meshedWork = "";
  private byte[] _meshedVoxels = [];
  private float _beamDeg = BlockBellyHelve.RestBeamDeg;
  private float _speed;
  private float _settle = float.NaN;
  private bool _stalled;
  private int _ticksSinceSync;
  private bool _drawn;
  private bool _padStale = true;
  private float? _stepPhase;

  // The run's angle less the radians it has turned (rad) at the last stroke tick.
  private double _stepOffset;
  private int _drawnSense = 1;
  private float _drawPhase = BlockBellyHelve.RestRingDeg * GameMath.DEG2RAD;
  private float _propMix = 1f;
  private float _landingDeg;
  private float _propHoldLeft;
  private float _lastTarget = 1f;
  private float _heldCycle;
  private float _liftLandingDeg;
  private bool _stood;

  // The ring node's angle (rad), saved because the run does not keep it; due until the run has taken it back.
  private double _runAngle;
  private bool _runAngleDue;

  /// <summary>True once the player has paid the last construction stage.</summary>
  public bool IsConstructed => StructureStanding.Of(this).IsBuilt;

  /// <summary>True once the ring stage is paid, which is when the ring cell joins the main's two halves into one
  /// run.</summary>
  public bool RingFitted =>
    StructureStanding.Of(this).Reached(BellyhelveLayout.Stages.Ring);

  bool IMpDriveHost.DriveOpen => RingFitted;

  /// <summary>Whether the prop holds the helve clear of the cams.</summary>
  public bool IsPropped => _propped;

  /// <summary>Whether the helve takes its load and strikes: built through its last stage and not propped.</summary>
  public bool IsWorking => IsConstructed && !_propped;

  /// <summary>The cam ring's angle (rad), in [0, 2 pi): the phase of the run's absolute angle at the ring as the ring is
  /// drawn turning, past any junction that reverses the run's sense, 0 while the ring is on no run.</summary>
  public float Phase => PhaseAt(Run.DrawnAngleRad, Sense);

  /// <summary>The cam phase a run angle stands for: phase 0 is the shaft at angle 0, where the ring's port lips meet
  /// their neighbours' lips.</summary>
  /// <param name="angleRad">The ring node's signed, unwrapped angle, radians.</param>
  /// <param name="sense">+1 where the ring turns with the shaft, -1 against it, as <see cref="BlockBellyHelve.WorkingSense"/>.</param>
  /// <returns>The phase, 0 up to 2 pi.</returns>
  public static float PhaseAt(double angleRad, int sense) {
    double turns = sense * angleRad / MathF.Tau;
    return (float)(MathF.Tau * (turns - Math.Floor(turns)));
  }

  /// <summary>The work on the anvil's pad.</summary>
  public BellyHelvePad Pad => _pad ??= new BellyHelvePad(Api!.World);

  /// <inheritdoc/>
  public double RenderOrder => 0.0;

  /// <inheritdoc/>
  public int RenderRange => 48;

  /// <summary>The helve and its cam ring, with the ring's run angle read from the turning behavior.</summary>
  public BlockEntityBellyHelve() {
    _turning = new BEBehaviorTurningParts(this);
    _turning.UseParts([]);
    Behaviors.Add(_turning);
    Behaviors.Add(new StrokeProcess(this));
    _motion = new BEBehaviorMotion(this);
    Behaviors.Add(_motion);
    _join = new MpDriveJoin(
      this,
      () => (Block as BlockBellyHelve)?.RingCell(Pos)
    );
  }

  /// <summary>The stroke clock; turns the stroke by its own seconds while the helve is loaded.</summary>
  private sealed class StrokeProcess(BlockEntityBellyHelve owner)
    : BEBehaviorProductionMachine(owner) {
    protected override int ProductionTickMs => StrokeTickMs;

    protected override FastForwardMode FastForwardMode =>
      FastForwardMode.Loaded;

    protected override void OnProductionTick(float dt) =>
      owner.AdvanceStroke(dt);
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (api is ICoreClientAPI capi && !this.IsOverAir()) {
      _motion.Drive(
        new MotionSetup { Values = DrawnValue, Attachments = () => _carried }
      );
      _motion.WarmStages();
      PlayProp(0f);
      capi.Event.RegisterRenderer(this, EnumRenderStage.Before, "bellyhelve");
      _padStale = true;
    }
    _join.Sync();
  }

  /// <summary>Knocks the prop out, or sets it again. A prop set or knocked out takes effect at the next stroke tick
  /// and the next step of the run. Refused, returning false, while the prop is in and the main turns against the
  /// working sense.</summary>
  /// <returns>False when the toggle was refused and nothing changed.</returns>
  public bool TogglePropped() {
    if (_propped && WorkingSpeedRadS < 0f)
      return false;
    _propped = !_propped;
    MarkDirty(true);
    SoundProp();
    return true;
  }

  private void HoldProp(float speed) {
    if (speed < 0f && IsConstructed && !_propped) {
      _propped = true;
      MarkDirty(true);
      SoundProp();
    }
  }

  // The coke oven door's close for the prop set, its open for the prop knocked out.
  private void SoundProp() {
    if (Api is { Side: EnumAppSide.Server } api)
      ExSounds.PlayAt(
        api.World,
        Pos,
        _propped ? ExSounds.CokeOvenDoorClose : ExSounds.CokeOvenDoorOpen,
        null,
        false,
        LineSounds.OneShotRange,
        LineSounds.HelvePropVolume
      );
  }

  /// <inheritdoc/>
  public ControlState? StateOf(string controlId) =>
    controlId switch {
      BlockBellyHelve.PropOutControl => _propped ? ControlState.Hidden : null,
      BlockBellyHelve.ProppedControl => _propped ? null : ControlState.Hidden,
      _ => null,
    };

  #region The run

  /// <summary>The run at the ring cell's node; <see cref="MpRunReading.None"/> while the cell is not on a run.</summary>
  protected virtual MpRunReading Run =>
    Api!
      .World.BlockAccessor.GetBlockEntity(
        ((BlockBellyHelve)Block).RingCell(Pos)
      )
      ?.GetBehavior<BEBehaviorBellyHelveRing>()
      ?.ReadRun()
    ?? MpRunReading.None;

  /// <summary>The main's speed at the ring (rad/s) as the ring is drawn turning, past any junction that reverses the
  /// run's sense, signed so that positive turns the cam ring in its working sense, its top toward the head, on every
  /// facing; 0 while the ring is on no run.</summary>
  public float WorkingSpeedRadS => Run.DrawnSpeedRadS * Sense;

  private int Sense => ((BlockBellyHelve)Block).WorkingSense;

  // -1 where the run reaches the ring past a junction that reverses its drawn sense, else 1.
  private int DrawnSense => Run.DrawnSense;

  /// <summary>What the helve draws off the run (N*m): the cam profile averaged over the angle the coming network step
  /// turns, so each lift costs its <see cref="BlowEnergyJ"/> at any step length; 0 propped, short of its last stage or
  /// turned against the working sense. The load's phase moves on by the signed speed x <see cref="NetworkStepS"/> once
  /// each step of the run. Held at speed 0 it rolls back to its cam cycle's start and asks the cam mean, so a restart
  /// begins against the mean.</summary>
  /// <param name="speed">Shaft speed at the ring's node (rad/s), signed as the run turns.</param>
  public float LoadTorque(float speed) {
    long step = Run.Step;
    if (step == 0 || step != _loadStep) {
      _loadFrom = _loadPhase;
      _loadStep = step;
    }
    speed *= Sense * DrawnSense;
    float torque;
    if (!IsWorking || speed < 0f)
      torque = 0f;
    else if (speed == 0f) {
      _loadFrom = CycleStart(_loadFrom);
      torque = CamLoad.MeanTorque();
    } else
      torque = CamLoad.StepTorque(_loadFrom, speed, NetworkStepS);
    _loadPhase = Wrap(_loadFrom + speed * NetworkStepS);
    return torque;
  }

  /// <summary>What the helve draws off the run averaged over a turn of the cam ring (N*m): the cam profile's mean,
  /// whatever the phase; 0 propped, short of its last stage, or turned against the working sense.</summary>
  /// <param name="speed">Shaft speed at the ring's node (rad/s), signed as the run turns.</param>
  public float MeanLoadTorque(float speed) =>
    IsWorking && speed * Sense * DrawnSense >= 0f ? CamLoad.MeanTorque() : 0f;

  /// <summary>What the helve demands of the run at its steadiest (N*m): one lift, <see cref="BlowEnergyJ"/> over
  /// <see cref="LiftArc"/>, the same at every speed, while it works, and <see cref="StandingNm"/> beside it.</summary>
  public float ReadingTorqueNm =>
    (IsWorking ? CamLoad.LiftTorque : 0f) + StandingNm;

  /// <summary>Standing torque (N*m) of the ring's cell on the run: <see cref="StandingTorqueNm"/> once the ring is
  /// fitted, else 0.</summary>
  public float StandingNm => RingFitted ? StandingTorqueNm : 0f;

  /// <summary>Inertia (kg*m^2) of the ring's cell on the run: a main shaft cell's <see cref="IiexConfig.ShaftInertia"/>
  /// once the ring is fitted, else 0.</summary>
  public float Inertia => RingFitted ? IiexValues.ShaftInertia : 0f;

  #endregion

  #region The stroke clock

  private static float Wrap(float phase) =>
    (phase % MathF.Tau + MathF.Tau) % MathF.Tau;

  private static float CycleStart(float phase) {
    float spacing = MathF.Tau / Cams;
    return MathF.Floor(phase / spacing) * spacing;
  }

  /// <summary>Lands a blow of <see cref="Shingling.StepsPerBlow"/> steps on the pad for every cam drop the ring's
  /// <see cref="Phase"/> crossed since the last tick; the first tick after a load, or after the run turns in another
  /// drawn sense, only notes it. The ring turns whether or not the helve works; no blow lands propped, short of the
  /// last stage, or above <see cref="RidingRadS"/>. A run turning against the working sense turns the ring back and
  /// props the helve; no blow lands.</summary>
  /// <param name="dt">Seconds since the last tick, 0 or more.</param>
  /// <returns>The blows landed.</returns>
  public int AdvanceStroke(float dt) {
    if (Api!.Side == EnumAppSide.Server && _pad is { Orphaned: true }) {
      SpillPad();
      MarkDirty(true);
    }
    if (DrawnSense != _drawnSense) {
      _drawnSense = DrawnSense;
      _stepPhase = null;
    }
    KeepRunAngle();
    float speed = WorkingSpeedRadS;
    HoldProp(speed);
    int blows = Advance(dt, speed);
    SyncRun(speed, MathF.Abs(Run.SettlingSpeedRadS));
    return blows;
  }

  private void KeepRunAngle() {
    if (Api!.Side != EnumAppSide.Server)
      return;
    if (!_runAngleDue)
      _runAngle = Run.AngleRad;
    else if (
      MpRun.TryRestoreAngle(
        Api.ModLoader.GetModSystem<BlockNetworkModSystem>(),
        NodeKey.Centre(((BlockBellyHelve)Block).RingCell(Pos)),
        _runAngle
      )
    )
      _runAngleDue = false;
  }

  private int Advance(float dt, float speed) {
    // An angle the run takes without turning to it, restored or from a run it joins, lands no blow.
    double offset = Run.DrawnAngleRad - Run.DrawnSense * Run.TurnedRad;
    if (Math.Abs(offset - _stepOffset) > OffsetTolerance)
      _stepPhase = null;
    _stepOffset = offset;
    float now = Phase;
    float prev = _stepPhase ?? now;
    _stepPhase = now;
    if (dt <= 0f)
      return 0;
    float turned = GameMath.AngleRadDistance(prev, now);
    int drops =
      turned > 0f && speed > 0f ? CamLoad.DropsCrossed(prev, turned) : 0;
    if (drops == 0 || !IsWorking || speed > RidingRadS)
      return 0;
    bool worked = false;
    for (int blow = 0; blow < drops; blow++)
      worked |= Pad.Strike(Shingling.StepsPerBlow) > 0;
    if (worked)
      ShedPad();
    return drops;
  }

  // Sends the clients the speed their drawing is locked to when it has moved, at once when it has stopped or the
  // stall has changed (a drive short of the cam mean and the standing torque), and now and then while it holds.
  private void SyncRun(float speed, float settle) {
    float available = Run.AvailableTorqueNm;
    bool stalled =
      IsWorking
      && speed == 0f
      && available > 0f
      && available < CamLoad.MeanTorque() + StandingNm;
    bool moved = MathF.Abs(speed - _speed) > SpeedSyncRadS;
    bool stopped = speed == 0f && _speed != 0f;
    bool settleMoved =
      float.IsNaN(settle) != float.IsNaN(_settle)
      || MathF.Abs(settle - _settle) > SpeedSyncRadS;
    if (
      !moved
      && !stopped
      && !settleMoved
      && stalled == _stalled
      && (speed == 0f || ++_ticksSinceSync < SyncTicks)
    )
      return;
    _speed = speed;
    _settle = settle;
    _stalled = stalled;
    _ticksSinceSync = 0;
    MarkDirty();
  }

  private void ShedPad() {
    foreach ((string code, int count) in Pad.TakeDrops())
      if (Api!.World.GetItem(new AssetLocation(code)) is { } item)
        Spill(Pad.DropStack(item, count));
    if (Pad.Finished && Pad.PileOutput != null)
      foreach (ItemStack stack in Pad.TakeOff())
        Spill(stack);
    else if (Pad.Finished)
      Pad.Clear();
    MarkDirty();
  }

  private void Spill(ItemStack stack) =>
    Api!.World.SpawnItemEntity(stack, Pos.ToVec3d().Add(0.5, 1.0, 0.5));

  #endregion

  #region The pad

  /// <summary>Answers a right click on the anvil's pad: an empty hand takes the work off, a hammer does nothing, and any
  /// other stack is laid on it, one of it.</summary>
  /// <param name="player">The clicking player.</param>
  /// <returns>True when the click did something or was a hammer's; false, with the refusal sent to the player, when
  /// the pad refused what was held, a lone bloom among it.</returns>
  public bool OnPadInteract(IPlayer player) {
    ClickAnswer answer = PadClick(player);
    if (answer.Code is { } code)
      (player as IServerPlayer)?.SendIngameError(code, null, answer.Args);
    return answer.Code == null;
  }

  // OnPadInteract as a click answer, the refusal's line not yet sent.
  internal ClickAnswer PadClick(IPlayer player) {
    ItemSlot slot = player.InventoryManager.ActiveHotbarSlot;
    if (slot.Empty) {
      TakeFromPad(player);
      return ClickAnswer.Taken;
    }
    if (slot.Itemstack.Collectible is ItemHammer)
      return ClickAnswer.Taken;
    if (slot.Itemstack.Collectible.Code?.ToString() == Shingling.BloomCode)
      return ClickAnswer.Refused(Shingling.LoneBloomCode);
    if (!Pad.TryLay(slot.Itemstack, out PadRefusal refusal))
      return Refusal(slot.Itemstack, refusal);
    slot.TakeOut(1);
    slot.MarkDirty();
    MarkDirty(true);
    return ClickAnswer.Taken;
  }

  private ClickAnswer Refusal(ItemStack held, PadRefusal why) =>
    why switch {
      PadRefusal.Cold => ClickAnswer.Refused(
        Shingling.ColdCode,
        Pad.ColdArgs(held)
      ),
      PadRefusal.Full => ClickAnswer.Refused(Shingling.PadFullCode),
      _ => ClickAnswer.Refused("iiex-bellyhelve-padrefuse", held.GetName()),
    };

  private void TakeFromPad(IPlayer player) {
    if (Pad.Kind == PadWork.None)
      return;
    foreach ((string code, int count) in Pad.Salvage())
      if (Api!.World.GetItem(new AssetLocation(code)) is { } item)
        Give(player, Pad.DropStack(item, count));
    foreach (ItemStack stack in Pad.TakeOff())
      Give(player, stack);
    MarkDirty(true);
  }

  private void Give(IPlayer player, ItemStack stack) {
    if (!player.InventoryManager.Give(stack, true))
      Spill(stack);
  }

  #endregion

  #region The client's drawing

  /// <summary>How far the helve is lifted at a cam phase, as a fraction of a full lift: a lift face raises it over the
  /// <see cref="LiftArc"/> after each cam comes under the lifter, and it falls free for <see cref="FallS"/> seconds from
  /// the drop, which is <c>speed x FallS</c> of cam phase, and rests until the next cam, at 0 on the work under the head's
  /// face or on the bare pad.</summary>
  /// <param name="phase">The cam phase (rad), 0 or more.</param>
  /// <param name="speed">Shaft speed (rad/s); a speed near 0 falls at once.</param>
  /// <returns>0 at rest to 1 at the drop.</returns>
  public static float LiftAt(float phase, float speed) {
    float spacing = MathF.Tau / Cams;
    float u = phase % spacing;
    if (u < LiftArc)
      return u / LiftArc;
    float fallArc = MathF.Max(speed, 1e-3f) * FallS;
    float fell = (u - LiftArc) / fallArc;
    return fell >= 1f ? 0f : 1f - fell * fell;
  }

  /// <summary>How far the beam is turned off the drawn pose when the head's face lies on a top <paramref name="layers"/>
  /// voxels above the pad: the angle that sets the face's lowest edge on that top.</summary>
  /// <param name="layers">Voxels of work above the pad's face under the head, 0 to 6.</param>
  /// <returns>Degrees, positive with the head down; 2.27 on the bare pad, 0 at 2 layers.</returns>
  public static float LandingDeg(int layers) {
    float top = PadTop + layers - PivotY;
    float deg = float.MaxValue;
    foreach (float z in new[] { FaceNearZ, FaceFarZ }) {
      float y = FaceBottomY - PivotY;
      float dz = z - PivotZ;
      float r = MathF.Sqrt(y * y + dz * dz);
      float psi = MathF.Atan2(dz, y);
      deg = MathF.Min(deg, (MathF.Acos(top / r) - psi) * GameMath.RAD2DEG);
    }
    return deg;
  }

  /// <summary>The beam's turn off the drawn pose at a lift: the landing at 0, the fixed full lift at 1 and the prop's
  /// pose past it, whatever the landing.</summary>
  /// <param name="lift">The lift in full lifts, 0 or more; <see cref="PropLift"/> is the prop's.</param>
  /// <param name="landingDeg">The landing from <see cref="LandingDeg"/> (degrees).</param>
  /// <returns>Degrees, positive with the head down.</returns>
  public static float HelveDeg(float lift, float landingDeg) {
    float swingDeg = SwingRad * GameMath.RAD2DEG;
    return lift <= 1f
      ? landingDeg + (-swingDeg - landingDeg) * lift
      : -lift * swingDeg;
  }

  /// <summary>The height of the work under the head's face: the highest voxel of metal or slag in the grid's columns
  /// x 4 to 11, z 5 to 10, so a lump beside the face counts for nothing.</summary>
  /// <param name="pad">The anvil's pad, as the client holds it.</param>
  /// <returns>Voxel layers, 0 to 6; 0 when nothing lies under the face.</returns>
  public static int WorkLayersUnderFace(BellyHelvePad pad) {
    int layers = 0;
    for (int x = FaceMinX; x <= FaceMaxX; x++)
      for (int y = 0; y < pad.Voxels.GetLength(1); y++)
        for (int z = FaceMinZ; z <= FaceMaxZ; z++)
          if (pad.Voxels[x, y, z] != 0)
            layers = Math.Max(layers, y + 1);
    return layers;
  }

  /// <summary>Whether a drawn hammer's fall ended between two drawn phases: the fall ends <c>LiftArc + speed x FallS</c>
  /// into each blow spacing, where <see cref="LiftAt"/> reaches 0.</summary>
  /// <param name="prevPhase">The cam phase (rad) drawn the frame before.</param>
  /// <param name="phase">The cam phase (rad) drawn now, read as the shorter way round from <paramref name="prevPhase"/>,
  /// so a phase just behind it is a backward step and one far behind it a wrap past 2 pi.</param>
  /// <param name="speed">Shaft speed (rad/s).</param>
  /// <returns>True when the forward step from <paramref name="prevPhase"/> to <paramref name="phase"/> crosses a
  /// landing; false on a backward or zero step, and when the fall outlasts the spacing, so the cams lift it again before
  /// it lands.</returns>
  public static bool Landed(float prevPhase, float phase, float speed) {
    float spacing = MathF.Tau / Cams;
    float landing = LiftArc + MathF.Max(speed, 1e-3f) * FallS;
    if (landing >= spacing)
      return false;
    float step = phase - prevPhase;
    if (step < 0f)
      step += MathF.Tau;
    if (step == 0f || step > MathF.PI)
      return false;
    return MathF.Floor((prevPhase + step - landing) / spacing)
      > MathF.Floor((prevPhase - landing) / spacing);
  }

  /// <summary>Whether a cam came under the lifter between two drawn phases: the phase crossed a multiple of the blow
  /// spacing, where <see cref="LiftAt"/> starts to rise.</summary>
  /// <param name="prevPhase">The cam phase (rad) drawn the frame before.</param>
  /// <param name="phase">The cam phase (rad) drawn now, read as the shorter way round from <paramref name="prevPhase"/>.</param>
  /// <returns>True on a forward step across a contact; false on a backward or zero step.</returns>
  public static bool Contacted(float prevPhase, float phase) {
    float spacing = MathF.Tau / Cams;
    float step = phase - prevPhase;
    if (step < 0f)
      step += MathF.Tau;
    if (step == 0f || step > MathF.PI)
      return false;
    return MathF.Floor((prevPhase + step) / spacing)
      > MathF.Floor(prevPhase / spacing);
  }

  /// <summary>Sounds one lift of the cam from the helve's cell, as long as the lift takes at the shaft's speed: the clip
  /// is played faster the faster the shaft turns.</summary>
  /// <param name="capi">The client.</param>
  /// <param name="at">The helve's cell.</param>
  /// <param name="speed">Shaft speed (rad/s), above 0.</param>
  public static void PlayLift(ICoreClientAPI capi, BlockPos at, float speed) {
    if (ExSounds.MachineVolume <= 0f)
      return;
    float clipS = IiexSounds.ClipLengthMs(IiexSounds.HelveLift) / 1000f;
    ILoadedSound? sound = ExSounds.CreateLoop(
      capi,
      at,
      IiexSounds.HelveLift,
      LineSounds.HelveLiftVolume,
      LineSounds.OneShotRange,
      ExSoundLoop.PitchForSpeed(speed, LiftArc / clipS, 1f)
    );
    if (sound == null)
      return;
    sound.SetLooping(false);
    sound.Params.DisposeOnFinish = true;
    sound.Start();
  }

  /// <summary>Whether the drawn step from <paramref name="prevPhase"/> to <paramref name="phase"/> lands a blow: the
  /// helve is working, the shaft speed last synced turns it forward, and a fall ends in the step.</summary>
  public bool LandsBlow(float prevPhase, float phase) =>
    IsWorking && _speed > 0f && Landed(prevPhase, phase, _speed);

  /// <summary>The temperature of the work on <paramref name="pad"/>.</summary>
  /// <param name="world">The world the work's temperature is read in.</param>
  /// <param name="pad">The anvil's pad.</param>
  /// <returns>The work's temperature (C), or null when the pad is bare.</returns>
  public static float? WorkTempC(IWorldAccessor world, BellyHelvePad pad) =>
    pad.Kind == PadWork.None || pad.Work is not { } work
      ? null
      : work.Collectible.GetTemperature(world, work);

  /// <summary>Sounds a landed blow at the anvil and throws sparks off work over <see cref="SparkTempC"/>.</summary>
  /// <param name="world">The client's world.</param>
  /// <param name="anvil">The anvil's cell.</param>
  /// <param name="workTempC">The work's temperature (C), or null for a bare anvil.</param>
  public static void PlayBlow(
    IWorldAccessor world,
    BlockPos anvil,
    float? workTempC
  ) {
    ExSounds.PlayLocal(world, anvil, ExSounds.AnvilHitShort, 0.4f, 12f);
    if (workTempC is { } temp && temp > SparkTempC)
      ExParticles.MetalSparks(
        world,
        new Vec3d(anvil.X + 0.5, anvil.Y + SparkHeight, anvil.Z + 0.5),
        temp
      );
  }

  // Past motionpause the helve is drawn standing, so its blow throws no sparks.
  private bool Standing(BlockPos anvil) =>
    Api is ICoreClientAPI capi
    && MotionView
      .For(capi)
      .Paused(
        new Cuboidd(
          anvil.X,
          anvil.InternalY,
          anvil.Z,
          anvil.X + 1,
          anvil.InternalY + 1,
          anvil.Z + 1
        )
      );

  // On a cam's lift the drawn ring alone gives the lift, turning or stopped. Off it the fall follows the ring's phase
  // while it turns, and time once it has stood, after which the helve only comes down until the next cam.
  private float CycleLift(float dt) {
    if (CamUnder(_drawPhase)) {
      _stood = false;
      return _drawPhase % (MathF.Tau / Cams) / LiftArc;
    }
    if (_speed > 0f) {
      float turned = LiftAt(_drawPhase, _speed);
      return _stood ? MathF.Min(_heldCycle, turned) : turned;
    }
    _stood = true;
    float fell = MathF.Sqrt(1f - _heldCycle) + dt / FallS;
    return fell >= 1f ? 0f : 1f - fell * fell;
  }

  private bool CamUnder(float phase) =>
    RingFitted && phase % (MathF.Tau / Cams) < LiftArc;

  /// <summary>Poses the cam ring at the stroke's phase and the helve and the hammer at the lift it gives, from the angle of
  /// the run the ring's node is on; a stopped ring holds the helve on its cam, and the head's lowest pose is the top of
  /// the work under its face.</summary>
  public void OnRenderFrame(float deltaTime, EnumRenderStage stage) {
    if (Api is not ICoreClientAPI capi)
      return;
    if (_padStale) {
      _padStale = false;
      _landingDeg = LandingDeg(WorkLayersUnderFace(Pad));
      CarryPad(capi);
    }
    float prevPhase = _drawPhase;
    bool stepped = _drawn;
    _drawPhase = PhaseAt(_turning.NodeAngleRad(0), Sense);
    _drawn = true;
    if (stepped && IsWorking && _speed > 0f && Contacted(prevPhase, _drawPhase))
      PlayLift(capi, Pos, _speed);

    float frameDt = ClientFrame.Dt(Api, deltaTime);
    float target = _propped || _speed < 0f ? 1f : 0f;
    if (target != _lastTarget) {
      _propHoldLeft = target == 0f ? PropHoldS : 0f;
      _lastTarget = target;
    }
    if (target > _propMix)
      _propMix = MathF.Min(target, _propMix + frameDt / PropRiseS);
    else if (_propHoldLeft > 0f)
      _propHoldLeft -= frameDt;
    else
      _propMix = MathF.Max(target, _propMix - frameDt / PropEaseS);
    // Under the prop the cycle does not show, so it is set to what the ring would hold.
    if (_propMix >= 1f)
      _heldCycle = CamUnder(_drawPhase) ? LiftAt(_drawPhase, 0f) : 0f;
    else if (target == 0f) {
      float was = _heldCycle;
      _heldCycle = CycleLift(frameDt);
      bool landed =
        _speed > 0f
          ? LandsBlow(prevPhase, _drawPhase)
          : IsWorking && _heldCycle <= 0f && !CamUnder(_drawPhase);
      if (stepped && was > 0f && landed)
        PlayBlow(
          Api.World,
          Pos.UpCopy(),
          Standing(Pos.UpCopy()) ? null : WorkTempC(Api.World, Pad)
        );
    }
    float cycle = _heldCycle;
    float lift = cycle + (PropLift - cycle) * _propMix;
    // A held beam keeps its angle when work is laid under it, unless the work reaches the head.
    if (_propMix >= 1f || !CamUnder(_drawPhase) || cycle <= 0f)
      _liftLandingDeg = _landingDeg;
    _beamDeg = MathF.Min(HelveDeg(lift, _liftLandingDeg), _landingDeg);
  }

  private float? DrawnValue(string name) =>
    name switch {
      BlockBellyHelve.BeamValue => _beamDeg,
      BlockBellyHelve.RingValue => _drawPhase * GameMath.RAD2DEG,
      _ => null,
    };

  // The mesh is made again only when the work or a voxel of it changed: every sync marks the pad stale.
  private void CarryPad(ICoreClientAPI capi) {
    ItemStack? work = Pad.Kind == PadWork.None ? null : Pad.Work;
    string code = work?.Collectible.Code.ToString() ?? "";
    byte[] voxels = work == null ? [] : new byte[Pad.Voxels.Length];
    if (work != null)
      Buffer.BlockCopy(Pad.Voxels, 0, voxels, 0, voxels.Length);
    if (code == _meshedWork && voxels.AsSpan().SequenceEqual(_meshedVoxels))
      return;
    _meshedWork = code;
    _meshedVoxels = voxels;
    List<MotionAttachment> carried = [];
    if (
      work != null
      && ItemWorkItem.GenMesh(capi, work, Pad.Voxels)
        is { VerticesCount: > 0 } mesh
    )
      carried.Add(
        new MotionAttachment(mesh.Translate(0f, 1f, 0f)) {
          WorkItem = true,
          Glow = PadGlow,
        }
      );
    _carried = carried;
    _motion.Refresh();
  }

  private MotionGlow? PadGlow() =>
    new MotionGlow(0) { WorkTempC = WorkTempC(Api!.World, Pad) };

  private void PlayProp(float seconds) {
    (string clip, string other) = _propped
      ? (BlockBellyHelve.PropClip, "unprop")
      : ("unprop", BlockBellyHelve.PropClip);
    _motion.Throw(clip, other, seconds, "Prop/Post");
  }

  /// <inheritdoc/>
  public void Dispose() { }

  private void DropRenderers() =>
    (Api as ICoreClientAPI)?.Event.UnregisterRenderer(
      this,
      EnumRenderStage.Before
    );

  #endregion

  #region Block info

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (!IsConstructed)
      return;
    if (_speed < 0f)
      dsc.AppendLine(Lang.Get("iiex:bellyhelve-info-backward"));
    else if (_propped)
      dsc.AppendLine(Lang.Get("iiex:bellyhelve-info-propped"));
    else if (_stalled)
      dsc.AppendLine(Lang.Get("iiex:bellyhelve-info-stalled"));
    else if (_speed == 0f)
      dsc.AppendLine(Lang.Get("iiex:bellyhelve-info-still"));
    else if (_speed > RidingRadS)
      dsc.AppendLine(Lang.Get("iiex:bellyhelve-info-riding"));
    else
      dsc.AppendLine(
        Lang.Get(
          "iiex:bellyhelve-info-working",
          MathF.Round(_speed / MathF.Tau * 60f * Cams),
          (CamLoad.MeanTorque() / 1000f).ToString("0.00")
        )
      );
    if (!_stalled && RunSettling.Shows(_speed, _settle))
      dsc.AppendLine(
        Lang.Get("iiex:bellyhelve-info-settling", ExMeasure.Speed(_settle))
      );
    if (_pad is { Kind: not PadWork.None } pad) {
      dsc.AppendLine(PadInfo(pad));
      if (pad.Work != null) {
        float temperature = pad.WorkTemperature;
        dsc.AppendLine(
          temperature < 25f
            ? Lang.Get("iiex:bellyhelve-info-pad-tempcold")
            : Lang.Get(
              "iiex:bellyhelve-info-pad-temp",
              ExMeasure.Temperature(temperature)
            )
        );
      }
      if (pad.Progress > 0)
        dsc.AppendLine(
          Lang.Get("iiex:bellyhelve-info-pad-progress", pad.Progress)
        );
      if (pad.TooCold)
        dsc.AppendLine(Lang.Get("iiex:bellyhelve-info-pad-cold"));
    }
  }

  private string PadInfo(BellyHelvePad pad) {
    if (pad.Finished)
      return Lang.Get("iiex:bellyhelve-info-pad-done");
    if (pad.Balls + pad.Blooms > 0)
      return Lang.Get("iiex:bellyhelve-info-pad-pile", pad.Balls, pad.Blooms);
    if (pad.Laid == $"iiex:{ItemPig.Code}")
      return Lang.Get("iiex:bellyhelve-info-pad-pig");
    if (pad.Laid == BlisterBreaking.IngotCode)
      return Lang.Get("iiex:bellyhelve-info-pad-blister");
    return Lang.Get(
      pad.Kind == PadWork.Break
        ? "iiex:bellyhelve-info-pad-break"
        : "iiex:bellyhelve-info-pad-other",
      Api!.World.GetItem(new AssetLocation(pad.Laid!)) is { } item
        ? new ItemStack(item).GetName()
        : pad.Laid
    );
  }

  #endregion

  #region Serialization

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    tree.SetBool(PropKey, _propped);
    tree.SetFloat(SpeedKey, _speed);
    tree.SetFloat(SettleKey, _settle);
    tree.SetBool(StalledKey, _stalled);
    tree.SetFloat(LoadPhaseKey, _loadPhase);
    tree.SetDouble(RunAngleKey, _runAngle);
    (_pad ?? new BellyHelvePad(Api!.World)).Save(
      tree.GetOrAddTreeAttribute(PadKey)
    );
  }

  public override void OnStoreCollectibleMappings(
    Dictionary<int, AssetLocation> blockIdMapping,
    Dictionary<int, AssetLocation> itemIdMapping
  ) {
    base.OnStoreCollectibleMappings(blockIdMapping, itemIdMapping);
    _pad?.StoreMapping(blockIdMapping, itemIdMapping);
  }

  public override void OnLoadCollectibleMappings(
    IWorldAccessor worldForResolve,
    Dictionary<int, AssetLocation> oldBlockIdMapping,
    Dictionary<int, AssetLocation> oldItemIdMapping,
    int schematicSeed,
    bool resolveImports
  ) {
    base.OnLoadCollectibleMappings(
      worldForResolve,
      oldBlockIdMapping,
      oldItemIdMapping,
      schematicSeed,
      resolveImports
    );
    _pad?.LoadMapping(oldBlockIdMapping, oldItemIdMapping, resolveImports);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    bool was = _propped;
    _propped = tree.GetBool(PropKey, true);
    if (Api?.Side == EnumAppSide.Client && was != _propped)
      PlayProp(_propped ? PropSeconds : UnpropSeconds);
    _speed = tree.GetFloat(SpeedKey);
    _settle = tree.GetFloat(SettleKey, float.NaN);
    _stalled = tree.GetBool(StalledKey);
    _loadPhase = tree.GetFloat(LoadPhaseKey, RestPhase);
    if (Api?.Side != EnumAppSide.Client && tree.HasAttribute(RunAngleKey)) {
      _runAngle = tree.GetDouble(RunAngleKey);
      _runAngleDue = true;
    }
    _padStale = true;
    if (tree.GetTreeAttribute(PadKey) is { } padTree) {
      _pad = new BellyHelvePad(worldForResolving);
      _pad.Load(padTree);
    } else
      _pad?.Clear();
  }

  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    base.OnBlockBroken(byPlayer);
    if (Api?.Side != EnumAppSide.Server || _pad == null)
      return;
    SpillPad();
  }

  private void SpillPad() {
    foreach ((string code, int count) in Pad.Salvage())
      if (Api!.World.GetItem(new AssetLocation(code)) is { } item)
        Spill(Pad.DropStack(item, count));
    foreach (ItemStack stack in Pad.TakeOff())
      Spill(stack);
  }

  #endregion

  public override void MarkDirty(
    bool redrawOnClient = false,
    IPlayer? skipPlayer = null
  ) {
    base.MarkDirty(redrawOnClient, skipPlayer);
    _join.Sync();
  }

  /// <summary>Redraws the built parts for the exchanged block's facing. The parts are redrawn only when the block at
  /// this position changes; a same-block exchange keeps the running clips.</summary>
  /// <param name="block">The block now at this position.</param>
  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    _motion.Refresh();
  }

  public override void OnBlockRemoved() {
    DropRenderers();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    DropRenderers();
    base.OnBlockUnloaded();
  }
}
