using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Machines;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Networks.Energy;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.Stock;
using IronIndustryExpanded.Text.Sources;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Structures.Machines.RollingMill;

/// <summary>
/// Block entity for the rolling mill, a mechanical-energy consumer that draws stock through at
/// roll surface speed and imposes <see cref="LoadTorque"/> while a piece is under the rolls.
/// </summary>
[BlockEntityRegister]
public class BlockEntityRollingMill
  : BlockEntityMachineStation,
    IMpEnergyConsumer,
    IProductionReadiness,
    IControlStates,
    IMotionSource,
    IRenderer {
  private readonly BEBehaviorMpDrive _membership;
  private readonly BEBehaviorTurningParts _turning;
  private readonly BEBehaviorMotion _motion;

  public BlockEntityRollingMill() {
    _motion = new BEBehaviorMotion(this);
    Behaviors.Add(_motion);
    _turning = new BEBehaviorTurningParts(this);
    _turning.UseParts([]);
    Behaviors.Add(_turning);
    // Added here: BlockEntity dispatches FromTreeAttributes and Initialize to behaviors present at construction.
    _membership = new BEBehaviorMpDrive(this);
    Behaviors.Add(_membership);
    Behaviors.Add(new HostProcess(this));
  }

  /// <summary>The network manager the mill is registered with. Settable to let tests inject a graph.</summary>
  public BlockNetworkModSystem? NetworkSystem {
    get => _membership.NetworkSystem;
    protected set => _membership.NetworkSystem = value;
  }

  #region Inventory

  /// <summary>The fitted roll set - the tooling that decides what this mill makes.</summary>
  public const int RollSetSlot = 0;

  /// <summary>The piece under the rolls, held only for the duration of a pass.</summary>
  public const int PieceSlot = 1;

  public override string InventoryClassName => "rollingmill";

  protected override MachineSlotSpec[] SlotSpecs =>
    [MachineSlotSpec.Input(IsRollSet, "#6A5A3A"), MachineSlotSpec.AnyInput()];

  /// <summary>Whether the stack is a roll set, i.e. carries a parseable set spec.</summary>
  public static bool IsRollSet(ItemStack? stack) => SpecOf(stack) != null;

  private static readonly ConditionalWeakTable<
    JsonObject,
    StrongBox<RollSetSpec?>
  > _specs = new();

  // Parsed once per attributes object: the render frame asks, and a parse allocates.
  private static RollSetSpec? SpecOf(ItemStack? stack) =>
    stack?.Collectible?.Attributes is { } attributes
      ? _specs
        .GetValue(
          attributes,
          static a =>
            new(
              RollSetSpec.TryParse(
                a[RollSetSpec.AttributeKey],
                out RollSetSpec? spec,
                out _
              )
                ? spec
                : null
            )
        )
        .Value
      : null;

  // Slot-backed for persistence and id mapping. Setters do not dirty the slot; callers already
  // dirty the whole block entity.
  private ItemStack? _piece {
    get => Inventory[PieceSlot].Itemstack;
    set => Inventory[PieceSlot].Itemstack = value;
  }

  private ItemStack? _rollSet {
    get => Inventory[RollSetSlot].Itemstack;
    set => Inventory[RollSetSlot].Itemstack = value;
  }

  #endregion

  #region Construction

  private ExRightClickConstructable? _construction;

  /// <summary>True once the player has paid the last construction stage, or when the block declares no
  /// construction; a mill short of it takes no roll set, no stock and no gap change, and adds no standing load to the
  /// run.</summary>
  public bool IsConstructed => StructureStanding.Of(this).IsBuilt;

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    _construction = GetBehavior<ExRightClickConstructable>();
    _drawnFamily = RollSet?.Family;
    _drawnFar = _fitFar;
    SnapDrawnGap();
    _motion.Drive(
      new MotionSetup {
        State = DrawnMotion,
        Compose = Compose,
        Attachments = PieceAttachments,
      }
    );
    _motion.WarmStages();
    if (api is ICoreClientAPI capi && !this.IsOverAir()) {
      capi.Event.RegisterRenderer(
        this,
        EnumRenderStage.Before,
        "rollingmill-pose"
      );
      _drawnRemaining = _remaining;
    }
  }

  private readonly ExSoundLoop _rollsEmpty = LineSounds.MillEmpty();
  private readonly ExSoundLoop _rollsLoaded = LineSounds.MillLoaded();

  /// <summary>Drive speed in rad/s at which the rumble plays as recorded: the bare wheel's speed under a round, which
  /// the pass time assumes.</summary>
  public const float NominalRunRadS = 2.33f;

  /// <summary>Drive speed in rad/s at and under which the rolls count as standing.</summary>
  public const float StandingRadS = 0.05f;

  /// <summary>Whether the empty rolls sound: they turn with no stock under them. Never together with
  /// <see cref="RumbleOn"/>.</summary>
  /// <param name="rolling">Whether stock is under the rolls.</param>
  /// <param name="driveRadS">The drive speed in rad/s, sign ignored.</param>
  public static bool EmptyOn(bool rolling, float driveRadS) =>
    !rolling && Math.Abs(driveRadS) > StandingRadS;

  /// <summary>Plays the mill's loops for a drive speed of <paramref name="driveRadS"/> rad/s: the empty rolls while
  /// they turn bare, the loaded ones in their place during a pass. Client only; does nothing on the server.</summary>
  internal void UpdateSounds(ICoreAPI? api, float driveRadS) {
    float pitch = RumblePitch(driveRadS);
    _rollsEmpty.Pitch = _rollsEmpty.BasePitch * pitch;
    _rollsLoaded.Pitch = _rollsLoaded.BasePitch * pitch;
    _rollsEmpty.Update(api, Pos, EmptyOn(IsRolling, driveRadS));
    _rollsLoaded.Update(api, Pos, RumbleOn);
  }

  /// <summary>The rumble's playback pitch at a drive speed of <paramref name="speedRadS"/> rad/s; the sign is ignored.</summary>
  public static float RumblePitch(float speedRadS) =>
    ExSoundLoop.PitchForSpeed(speedRadS, NominalRunRadS, 1f);

  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    SnapDrawnGap();
    _motion.Refresh();
  }

  public override void OnBlockRemoved() {
    Unregister();
    _rollsEmpty.Dispose();
    _rollsLoaded.Dispose();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    Unregister();
    _rollsEmpty.Dispose();
    _rollsLoaded.Dispose();
    base.OnBlockUnloaded();
  }

  private void Unregister() =>
    (Api as ICoreClientAPI)?.Event.UnregisterRenderer(
      this,
      EnumRenderStage.Before
    );

  #endregion

  // Advances on a 250 ms clock, independent of the network's 1 s tick.
  private const int PassTickMs = 250;

  /// <summary>The pass clock; reads the mill's state fresh each tick, keeping none of its own.</summary>
  private sealed class HostProcess(BlockEntityRollingMill owner)
    : BEBehaviorProductionMachine(owner) {
    protected override int ProductionTickMs => PassTickMs;

    protected override void OnProductionTick(float dt) => owner.OnPassTick(dt);

    protected override void OnIdleProductionTick(float dt) => owner.SyncDrive();
  }

  #region Readiness

  /// <summary>Whether the mill has work this tick: whether a pass is under way.</summary>
  public bool IsReadyToProduce => IsRolling;

  /// <summary>Always <c>false</c>: an idle mill keeps its clock running.</summary>
  public bool StopsProductionWhenNotReady => false;

  #endregion

  // _remaining == 0 means idle; persisted across reloads.
  [Persist("rmTemp")]
  private float _tempC; // degrees Celsius

  // The heat the clients were last sent; they word the load and draw the glow from it.
  private float _sentTempC;

  // Change of heat in C that is sent to the clients.
  private const float HeatSyncC = 10f;

  [Persist("rmRemaining")]
  private float _remaining; // stock still to draw through, in block-space units

  [Persist("rmDraft")]
  private float _draft; // draft the round loads the rolls by, voxels; a welding pass takes nothing off

  [Persist("rmWidth")]
  private float _width; // width under the rolls before the round, voxels

  [Persist("rmRollRadius")]
  private float _rollRadius; // radius of the set's rolls this round bites on, voxels

  [Persist("rmLength")]
  private float _length; // the pass's length, in block-space units

  [Persist("rmGroove")]
  private float _grooveX = MillPieceLayout.BarrelCentreX; // middle of the fed groove, voxels across the barrel

  [Persist("rmFeedFar")]
  private bool _feedFar; // fed from the far deck

  [Persist("rmDriveRev")]
  private bool _driveReversed; // the run turns against the shape's own +x; the server's value, read on the client

  [Persist("rmFitFar")]
  private bool _fitFar; // the roll set's fittings are drawn for a feed from the far deck; follows the drive between passes

  [Persist("rmDriveRadS")]
  private float _driveRadS; // the run's speed magnitude in rad/s the client plays the rumble at

  [Persist("rmStalled")]
  private bool _stalled;

  // Whether anything drove the run when the stand stalled, so the jam is the load and not a missing drive.
  [Persist("rmStallDriven")]
  private bool _stallDriven;

  // Held until the piece clears the rolls; nothing commits mid-pass.
  [Persist("rmPendingGap")]
  private float _pendingGap;

  [Persist("rmRollGap")]
  private float _rollGap = RollingMillLayout.MaxGap; // voxels

  [Persist("rmRollsRaised")]
  private bool _rollsRaised;

  // dt is bounded at twice the pass interval.
  private void OnPassTick(float dt) {
    SyncDrive();
    MpRunReading run = _membership.ReadRun();
    AdvancePass(dt, MathF.Abs(run.SpeedRadS), run.DriveNm);
  }

  /// <summary>The display names of the stock forms the fitted roll set bites and a route is loaded for, comma
  /// separated; empty with no set fitted.</summary>
  public string TakenNames() =>
    RollSet == null
      ? ""
      : string.Join(
        ", ",
        RollSet
          .Accepts.Where(a => MillSchedule.For(RollSet, a, Routes) != null)
          .Select(a => a.StartsWith("pile") ? "pile" : a)
          .Distinct()
          .Select(a => Lang.Get($"iiex:rollingmill-form-{a}"))
      );

  /// <summary>Whether stock is under the rolls right now.</summary>
  public bool IsRolling => _remaining > 0f;

  /// <summary>Whether the pass is jammed: the run could not carry the load and stopped.</summary>
  public bool IsStalled => _stalled;

  /// <summary>The refusal code for a click the piece under the rolls stands in the way of: the pass is turning, jammed by
  /// its load, or stopped with no drive.</summary>
  public string BusyCode =>
    !_stalled ? "iiex-rollingmill-busy"
    : _stallDriven ? "iiex-rollingmill-jammed"
    : "iiex-rollingmill-jammed-nodrive";

  /// <summary>Whether the rolls rumble: stock is under them and the run carries it.</summary>
  public bool RumbleOn => IsRolling && !_stalled;

  /// <summary>Stock still to draw through, in block-space units. Zero when idle.</summary>
  public float Remaining => _remaining;

  /// <summary>The pass's length in block-space units, set at the bite; zero before the first pass.</summary>
  public float PassLength => _length;

  /// <summary>The middle of the groove the piece was fed at, in voxels across the barrel of the mill's authored frame.</summary>
  public float GrooveX => _grooveX;

  /// <summary>Whether the piece was fed from the far deck, set at the bite.</summary>
  public bool FedFar => _feedFar;

  /// <summary>
  /// Puts a piece under the rolls, in block-space units and degrees Celsius. Refused when the
  /// rolls cannot bite the draft.
  /// </summary>
  /// <param name="draft">Draft in voxels the round loads the rolls by, read once at the bite test: what the gap removes, or <see cref="MillFeed.WeldDraft"/>.</param>
  /// <param name="width">Width of one side under the rolls, in voxels; with the draft it sets the load.</param>
  /// <param name="length">Distance the piece must travel through the rolls.</param>
  /// <param name="tempC">Stock temperature.</param>
  /// <param name="rollRadius">Radius in voxels of the rolls that take the round; sets the bite, the load and the travel.</param>
  /// <param name="piece">The stack held under the rolls until the pass completes.</param>
  /// <param name="grooveX">The fed groove's middle across the barrel in voxels of the mill's authored frame.</param>
  public bool BeginPass(
    float draft,
    float width,
    float length,
    float tempC,
    float rollRadius,
    ItemStack? piece = null,
    float grooveX = MillPieceLayout.BarrelCentreX
  ) {
    if (IsRolling || length <= 0f)
      return false;
    if (!RollingPass.CanBite(draft, rollRadius))
      return false;

    _piece = piece;
    Feeder = null;
    _rollRadius = rollRadius;
    _draft = draft;
    _width = width;
    _tempC = _sentTempC = tempC;
    _remaining = length;
    _length = length;
    _grooveX = grooveX;
    _feedFar = DriveReversed;
    _stalled = false;
    MarkDirty(true);
    if (Api != null)
      ExSounds.PlayLocal(
        Api.World,
        Pos,
        IiexSounds.MillBite,
        LineSounds.BiteVolume,
        LineSounds.OneShotRange,
        false
      );
    return true;
  }

  #region Roll set (the tooling that decides what this mill makes)

  /// <summary>The roll seat: <see cref="RollSetSlot"/>, fitted by a stack that carries a set spec that parses. The
  /// passes, the info and the drawn rolls all read it.</summary>
  public static readonly ToolMount Rolls = new(
    RollSetSlot,
    stack => IsRollSet(stack)
  );

  /// <summary>The fitted set's spec, or null when the stand is bare.</summary>
  public RollSetSpec? RollSet => SpecOf(Rolls.Fitted(Inventory));

  /// <summary>Whether a set is fitted.</summary>
  public bool HasRollSet => RollSet != null;

  /// <summary>The <c>type</c> variant of the fitted roll set (<c>flat</c>, <c>flatwide</c>, <c>grooved</c>); null with
  /// none fitted.</summary>
  public string? RollSetType =>
    Rolls.Fitted(Inventory)?.Collectible?.LastCodePart();

  /// <summary>The stage catalogue this mill reads routes from; settable for fixtures.</summary>
  public ProcessRouteRegistry Routes { get; protected set; } =
    ProcessRouteRegistry.Shared;

  /// <summary>The jobs the notices read the shear's cuts from, and the mill's own seats; settable for fixtures.</summary>
  public JobRegistry Jobs { get; protected set; } = JobRegistry.Shared;

  /// <summary>
  /// The fitted set's branch of <paramref name="piece"/>'s stock-family route, or null when the
  /// stand is bare or nothing matches.
  /// </summary>
  public MillSchedule? ScheduleFor(WorkPiece? piece) =>
    piece == null ? null : MillSchedule.For(RollSet, piece.Form.Name, Routes);

  /// <summary>
  /// Fits <paramref name="set"/> to the stand, returning the previous set through
  /// <paramref name="previous"/>. Refused while stock is under the rolls or the mill is unbuilt.
  /// </summary>
  public bool TryFitRollSet(ItemStack? set, out ItemStack? previous) {
    previous = null;
    if (IsRolling || !IsConstructed)
      return false;
    if (
      set != null
      && RollSetSpec.TryParse(
        set.Collectible?.Attributes?[RollSetSpec.AttributeKey],
        out _,
        out _
      )
        is false
    )
      return false;

    previous = _rollSet;
    _rollSet = set;
    _rollsRaised = false;
    MarkDirty(true);
    return true;
  }

  /// <summary>Steps each player's current hold on a gap cell has applied, by player UID; the block resets a player's count when a hold starts and drops it when the hold ends.</summary>
  public Dictionary<string, int> GapHoldApplied { get; } = [];

  /// <summary>Where the wide set's top roller stands, in voxels; meaningful only while a wide set is fitted.</summary>
  public float RollGap => _rollGap;

  /// <summary>Whether the fitted set's top roller can be moved: only the wide family's.</summary>
  public bool GapAdjustable => RollSet?.Family == "flatwide";

  /// <summary>Whether a flat or grooved set's top roll is lifted clear; always false for the wide set, whose raised state is <see cref="RollGap"/>.</summary>
  public bool RollsRaised => _rollsRaised;

  /// <summary>
  /// Moves the wide set's top roller by <paramref name="steps"/> rungs of <see cref="RollingMillLayout.Rungs"/>,
  /// positive raising it; a negative step lowers a <see cref="RollsRaised"/> flat or grooved roll back to work.
  /// Returns false and changes nothing when the set takes no such step, a pass turns, the mill is unbuilt or the roller is at its end.
  /// </summary>
  public bool TryMoveRollGap(int steps) {
    if (IsRolling || !IsConstructed)
      return false;
    if (_rollsRaised && !GapAdjustable) {
      if (steps >= 0)
        return false;
      _rollsRaised = false;
      MarkDirty(true);
      return true;
    }
    if (!GapAdjustable)
      return false;
    float next = RollingMillLayout.StepGap(_rollGap, steps);
    if (next == _rollGap)
      return false;
    _rollGap = next;
    MarkDirty(true);
    return true;
  }

  /// <summary>
  /// Lifts the top roll clear: the wide roller goes to <see cref="RollingMillLayout.MaxGap"/>, a flat or grooved roll is
  /// marked <see cref="RollsRaised"/>. A piece held in a stalled bite comes out through <paramref name="freed"/> with its heat.
  /// Returns false and changes nothing while a pass turns unstalled, when no roll set is fitted or while the mill is unbuilt.
  /// </summary>
  public bool TryRaiseToTop(out ItemStack? freed) {
    freed = null;
    if (!IsConstructed || RollSet == null || (IsRolling && !_stalled))
      return false;

    if (IsRolling) {
      freed = WorkPiece.Release(Api!.World, _piece!);
      _piece = null;
      Feeder = null;
      _remaining = 0f;
      _stalled = false;
      _pendingGap = 0f;
    }
    if (GapAdjustable)
      _rollGap = RollingMillLayout.MaxGap;
    else
      _rollsRaised = true;
    MarkDirty(true);
    return true;
  }

  #endregion

  #region Render

  private string? _drawnFamily;
  private bool _drawnFar;
  private float _drawnGap;
  private readonly float[] _gapWeights = new float[MillPose.GapClips.Length];

  public double RenderOrder => 0.0;

  public int RenderRange => 24;

  public void Dispose() { }

  /// <summary>The angle in rad of the run the mill turns with; 0 on the server.</summary>
  public float AngleRad() => _turning.AngleRad(0);

  // The built stages' elements while unbuilt, else the stand and the fitted family's set.
  private string[]? Compose(string[]? staged) =>
    _construction is { IsComplete: false }
      ? staged
      : RollingMillLayout.ElementsFor(_drawnFamily, _drawnFar);

  /// <summary>The element paths the mill's drawing selects for its fitted set and the side its fittings are on.</summary>
  internal string[] DrawnElements() =>
    RollingMillLayout.ElementsFor(RollSet?.Family, _fitFar);

  /// <summary>Whether the fittings drawn are those of a feed from the far deck (local +z).</summary>
  internal bool FittingsOnFarSide => _fitFar;

  private float TargetGap =>
    RollingMillLayout.DrawGap(RollSet?.Family, _rollGap, _rollsRaised);

  private static readonly MotionState Rest = new([]);

  /// <summary>Rest: no box of the mill moves.</summary>
  public MotionState? Motion => Rest;

  // What DrawnMotion answers, filled in place so a frame allocates nothing: main thread, read before the next call.
  private readonly MotionClip[] _clips = new MotionClip[
    1 + MillPose.GapClips.Length
  ];
  private MotionState? _drawnState;

  /// <summary>The clips drawn: <see cref="MillPose.Cycle"/> at the run's angle, then each of
  /// <see cref="MillPose.GapClips"/> at its weight. One instance, filled again by each call.</summary>
  internal MotionState DrawnMotion() {
    _clips[0] = new MotionClip(
      MillPose.Cycle,
      MillPose.CycleFrame(ShapeAngleRad())
    );
    for (int i = 0; i < _gapWeights.Length; i++)
      _clips[i + 1] = new MotionClip(MillPose.GapClips[i], 0f, _gapWeights[i]);
    return _drawnState ??= new MotionState(_clips);
  }

  /// <summary>The gap now drawn, in voxels. Client only: it travels to the mill's gap at <see cref="MillPose.GapRate"/>
  /// each render frame.</summary>
  internal float DrawnGap => _drawnGap;

  /// <summary>The weight each of <see cref="MillPose.GapClips"/> poses the stand with, from the gap now drawn.</summary>
  internal float[] GapWeights => _gapWeights;

  /// <summary>Draws the gap at the mill's own at once. Client only.</summary>
  internal void SnapDrawnGap() {
    _drawnGap = TargetGap;
    MillPose.GapWeights(_drawnGap, _gapWeights);
  }

  /// <summary>Advances the drawn gap by <paramref name="dt"/> seconds towards the mill's gap and sets the gap clips'
  /// weights from it.</summary>
  internal void StepDrawnGap(float dt) {
    _drawnGap = MillPose.Travel(_drawnGap, TargetGap, dt);
    MillPose.GapWeights(_drawnGap, _gapWeights);
  }

  private float _drawnRemaining;

  // The drawn segments, the same list while the pass's numbers stand; a segment's place reads the drawn remaining.
  private IReadOnlyList<MotionAttachment> _carried = [];
  private (string, string, float, float, bool)? _carriedKey;

  private IReadOnlyList<MotionAttachment> PieceAttachments() {
    if (
      Api is not ICoreClientAPI capi
      || PieceDraw is not { } draw
      || draw.Stack.Collectible is not ItemStockPiece item
    ) {
      _carriedKey = null;
      return _carried = [];
    }
    var key = (
      StockMesh.CacheKey(draw.Entry),
      StockMesh.CacheKey(draw.Exit),
      draw.Length,
      draw.GrooveX,
      draw.FeedFar
    );
    if (key == _carriedKey)
      return _carried;
    _carriedKey = key;
    List<MotionAttachment> carried = [];
    if (item.MeshFor(capi, draw.Entry) is { } entry)
      carried.Add(Segment(entry, draw.Entry, draw, false));
    if (item.MeshFor(capi, draw.Exit) is { } exit)
      carried.Add(Segment(exit, draw.Exit, draw, true));
    return _carried = carried;
  }

  private MotionAttachment Segment(
    MeshData mesh,
    WorkPiece piece,
    MillPieceDraw draw,
    bool exit
  ) {
    float lengthIn = draw.Entry.Length;
    float meshLength = piece.Length;
    bool across = piece.Form.IsBroadsideOn(piece.Family);
    (float length, float grooveX, float bedY, bool far) = (
      draw.Length,
      draw.GrooveX,
      draw.BedY,
      draw.FeedFar
    );
    // Either segment stays within this of the roll line; the margin of 16 voxels is over any stock's thickness.
    float run = Math.Max(lengthIn, length);
    float half = piece.Width / 2f;
    return new MotionAttachment(mesh) {
      WorkItem = true,
      Glow = () => new MotionGlow(0) { WorkTempC = _tempC },
      Place = () => {
        var (entrySpan, exitSpan) = MillPieceLayout.Spans(
          MillPieceLayout.Segments(_drawnRemaining, length, lengthIn),
          far
        );
        return MillPieceLayout.Pose(
          exit ? exitSpan : entrySpan,
          meshLength,
          grooveX,
          bedY,
          across
        );
      },
      Reach = new Cuboidf(
        (grooveX - half) / 16f,
        bedY / 16f,
        (MillPieceLayout.RollLineZ - run) / 16f,
        (grooveX + half) / 16f,
        (bedY + 16f) / 16f,
        (MillPieceLayout.RollLineZ + run) / 16f
      ),
    };
  }

  /// <summary>The piece as it is drawn in the rolls now, or null when no pass is under way. Client only: the drawn remaining
  /// follows the run's angle between syncs.</summary>
  public MillPieceDraw? PieceDraw {
    get {
      if (
        !IsRolling
        || _piece == null
        || WorkPiece.FromStack(_piece) is not { } incoming
      )
        return null;
      string? family = RollSet?.Family ?? incoming.Family;
      WorkPiece entry = incoming with { Family = family };
      WorkPiece exit =
        _pendingGap > 0f
          ? entry.Feed(_pendingGap) with {
            Family = family,
          }
          : entry;
      return new MillPieceDraw(
        _piece,
        entry,
        exit,
        _drawnRemaining,
        _length,
        _grooveX,
        RollingMillLayout.PieceBedY(family, _grooveX),
        _feedFar,
        _tempC
      );
    }
  }

  /// <summary>The run's angle as the shape turns its rolls, in rad: the shape turns them about its own +x, which
  /// rotateY 90 lays along world -z and 180 along -x, against the +z and +x its main shafts turn about.</summary>
  internal float ShapeAngleRad() => ShapeAngleRad(AngleRad());

  /// <summary><see cref="ShapeAngleRad()"/> for the drawn angle <paramref name="drawnAngleRad"/> of the mill's node.</summary>
  internal float ShapeAngleRad(float drawnAngleRad) =>
    ShapeSign * drawnAngleRad;

  private float ShapeSign =>
    DrivePose.Sense(
      DrawnAxis.X,
      (Block as BlockRollingMill)?.StructureAngle ?? 0
    );

  /// <summary>Moves the drawn piece on by a turn of the rolls and closes any lag behind the server's remaining. Client only;
  /// nothing moves when no pass is under way.</summary>
  /// <param name="angleStep">The run's angle change in rad, unfolded: the drawn speed times the frame time.</param>
  /// <param name="dt">Seconds since the last frame.</param>
  internal void StepDrawn(float angleStep, float dt) {
    if (!IsRolling)
      return;
    _drawnRemaining = MillPieceLayout.Ease(
      MillPieceLayout.Advance(_drawnRemaining, angleStep, _rollRadius),
      _remaining,
      dt
    );
  }

  /// <summary>The remaining the client draws, in voxels.</summary>
  internal float DrawnRemaining => _drawnRemaining;

  public void OnRenderFrame(float dt, EnumRenderStage stage) {
    float frameDt = ClientFrame.Dt(Api, dt);
    StepDrawn(_turning.SpeedRadS(0) * frameDt, frameDt);
    UpdateSounds(Api, DriveRadS);
    StepDrawnGap(frameDt);
  }

  /// <summary>The key of the mill's job machine file.</summary>
  public const string MachineKey = "iiex:rollingmill";

  private const string RollSeat = "rolls";

  /// <summary>The fitted set the mill's shape has no rolls for, with the <c>rolls</c> seat of the mill's job machine
  /// file its item is drawn at; null for a bare stand, a set the shape draws, or a machine file without that seat's
  /// origin.</summary>
  internal (ItemStack Stack, JobSeat Seat)? SeatedRolls =>
    Rolls.Fitted(Inventory) is { } stack
    && RollingMillLayout.RollElement(RollSet?.Family) is null
    && Jobs.Machine(MachineKey)?.Seats.GetValueOrDefault(RollSeat)
      is { Origin: not null } seat
      ? (stack, seat)
      : null;

  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    // Not part of the mill's shape, so the Motion behaviour never draws it.
    if (Api is ICoreClientAPI capi && SeatedRolls is { } rolls)
      SeatedMesh.Add(capi, mesher, tesselator, rolls.Stack, rolls.Seat, Block);
    return base.OnTesselation(mesher, tesselator);
  }

  #endregion

  #region Feeding

  /// <summary>
  /// Offers <paramref name="stack"/> to the rolls at gap <paramref name="gapIndex"/>, in the groove whose middle is
  /// <paramref name="grooveX"/> voxels across the barrel.
  /// </summary>
  public FeedDecision TryFeed(
    ItemStack? stack,
    int gapIndex,
    float grooveX = MillPieceLayout.BarrelCentreX
  ) {
    if (!IsConstructed)
      return new FeedDecision(FeedVerdict.NoRollSet, 0f);
    if (IsRolling)
      return new FeedDecision(FeedVerdict.Busy, 0f);
    if (_rollsRaised)
      return new FeedDecision(FeedVerdict.Raised, 0f);

    stack = Admit(stack);

    float tempC =
      stack != null && Api != null
        ? stack.Collectible.GetTemperature(Api.World, stack)
        : 0f;

    WorkPiece? piece = WorkPiece.FromStack(stack);

    MillSchedule? schedule = ScheduleFor(piece);
    FeedDecision decision = MillFeed.Decide(
      RollSet,
      schedule,
      piece,
      gapIndex,
      tempC
    );
    if (!decision.Accepted || piece == null || stack == null)
      return decision;

    // Written back only on acceptance; a refusal leaves the held stack unchanged.
    piece.ToStack(stack);

    // Not applied yet; committed in CompletePass.
    _pendingGap = schedule!.Gaps[gapIndex];

    // Measured at the gauge this round lands on.
    float target = piece.RoundTarget(_pendingGap);
    BeginPass(
      decision.Draft,
      piece.WidthAt(piece.Thickness, RollSet?.Family),
      piece.LengthAt(target, RollSet?.Family),
      tempC,
      RollSet!.RollRadius,
      stack,
      grooveX
    );
    return decision;
  }

  /// <summary>
  /// Where <paramref name="piece"/> is fed on the fitted set, or why it is refused. A piece the fitted set cannot
  /// roll names the family of the first roll set that can.
  /// </summary>
  public FeedPlan PlanFeed(WorkPiece piece) {
    MillSchedule? schedule = ScheduleFor(piece);
    string? needed = null;
    if (RollSet != null && schedule == null)
      foreach (RollSetItem set in RollSets.Of(Api.World))
        if (MillSchedule.For(set.Spec, piece.Form.Name, Routes) != null) {
          needed = set.Spec.Family;
          break;
        }
    return MillFeed.Plan(
      RollSet,
      schedule,
      piece,
      GapAdjustable,
      _rollGap,
      needed
    );
  }

  /// <summary>The uid of the player who fed the piece under the rolls, who gets the line when the pass ends; null when
  /// no piece is rolling or the feeder is not known. Not saved.</summary>
  public string? Feeder { get; private set; }

  /// <summary>
  /// Records <paramref name="byPlayer"/> as the feeder of the piece just taken, and tells them what rolling it on leads
  /// to when <paramref name="held"/> is an item that enters the mill as stock, such as a finished rod.
  /// </summary>
  public void Fed(IPlayer byPlayer, ItemStack held) {
    Feeder = byPlayer.PlayerUID;
    if (
      WorkPiece.FromStack(held) != null
      || WorkPiece.FromStack(Admit(held)) is not { } entering
    )
      return;
    Notice(text =>
      MillStops.Last(RollSet, Routes, Jobs, entering, GapAdjustable, _rollGap)
        is { Kind: not MillStopKind.None } next
        ? text.Refed(held.GetName(), next)
        : null
    );
  }

  // The line goes to the feeder alone, in their language; nothing is sent where no one fed the piece.
  private void Notice(System.Func<MillNoticeText, string?> line) {
    if (
      Feeder == null
      || Api?.Side != EnumAppSide.Server
      || Api.World.PlayerByUid(Feeder) is not IServerPlayer player
      || Api.ModLoader.GetModSystem<MillNoticeSystem>() is not { } system
      || line(new MillNoticeText(Api.World, player.LanguageCode))
        is not { } text
    )
      return;
    system.Send(player, text);
  }

  /// <summary>Where <paramref name="rolled"/> stands once a pass has left it so: what was claimed, else the shear's cut
  /// and the feeds to the next stop, one sentence an entry. Empty when there is nothing to say.</summary>
  private IReadOnlyList<string> EndLines(
    MillNoticeText text,
    WorkPiece rolled,
    string? finishedName
  ) {
    if (finishedName != null)
      return [text.Finished(finishedName)];
    StrokeJob? job = MillStops.ShearJobAt(Jobs, rolled);
    MillStop next = MillStops.Last(
      RollSet,
      Routes,
      Jobs,
      rolled,
      GapAdjustable,
      _rollGap
    );
    return text.Standing(job, next);
  }

  /// <summary>
  /// The stack the rolls should see for <paramref name="offered"/>: itself when already a work
  /// piece, otherwise the stock item it enters as, at the same heat.
  /// </summary>
  public ItemStack? Admit(ItemStack? offered) =>
    Api == null ? offered : WorkPiece.Admit(Api.World, offered);

  #endregion

  #region Which deck is which (the feed side follows the rolls)

  private bool OnClient => Api?.Side == EnumAppSide.Client;

  /// <summary>Whether the run turns the rolls in reverse in the shape's own frame as they are drawn, which swaps the
  /// two decks. A run at rest keeps the side it last had. The client reads the server's value, since it holds no
  /// run.</summary>
  private bool DriveReversed {
    get {
      if (OnClient)
        return _driveReversed;
      float drawn = _membership.ReadRun().DrawnSpeedRadS;
      return drawn == 0f ? _driveReversed : ShapeSign * drawn < 0f;
    }
  }

  /// <summary>The run's speed in rad/s, sign ignored; the server's synced value on the client.</summary>
  internal float DriveRadS =>
    OnClient ? _driveRadS : MathF.Abs(_membership.ReadRun().SpeedRadS);

  // Speed change in rad/s the client is not told of.
  private const float DriveSyncRadS = 0.05f;

  internal void SyncDrive() {
    if (OnClient)
      return;
    bool reversed = DriveReversed;
    if (!IsRolling && _fitFar != reversed) {
      _fitFar = reversed;
      MarkDirty(true);
    }
    float speed = DriveRadS;
    if (
      reversed == _driveReversed
      && MathF.Abs(speed - _driveRadS) <= DriveSyncRadS
      && (speed != 0f || _driveRadS == 0f)
    )
      return;
    _driveReversed = reversed;
    _driveRadS = speed;
    MarkDirty(false);
  }

  /// <summary>The deck the piece is fed from; follows the drive direction and swaps when reversed.</summary>
  public BlockPos InputDeck => Deck(DriveReversed);

  /// <summary>The deck the piece lands on, always the opposite one.</summary>
  public BlockPos OutputDeck => Deck(!DriveReversed);

  // z = +/-1 in the mill's own frame; the landing cell only, not the whole feed row (see DeckRow).
  private BlockPos Deck(bool far) =>
    ExOrientation.GlobalPos(
      Pos,
      0,
      0,
      far ? 1 : -1,
      (Block as BlockRollingMill)?.StructureAngle ?? 0
    );

  /// <summary>
  /// Every cell of one deck row, local x from <c>MillFeed.DeckOriginOffset</c> down
  /// <c>MillFeed.DeckCells</c> cells, rotated into the placed orientation.
  /// </summary>
  private IEnumerable<BlockPos> DeckRow(bool far) {
    int angle = (Block as BlockRollingMill)?.StructureAngle ?? 0;
    int top = MillFeed.DeckOriginOffset;
    int bottom = top - MillFeed.DeckCells;
    for (int x = top; x > bottom; x--)
      yield return ExOrientation.GlobalPos(Pos, x, 0, far ? 1 : -1, angle);
  }

  /// <summary>The compass side of the mill the input deck lies on: <c>north</c>, <c>east</c>, <c>south</c> or <c>west</c>.</summary>
  public string FeedSide {
    get {
      BlockPos deck = InputDeck;
      int dx = deck.X - Pos.X;
      int dz = deck.Z - Pos.Z;
      return Math.Abs(dx) > Math.Abs(dz)
        ? (dx > 0 ? "east" : "west")
        : (dz > 0 ? "south" : "north");
    }
  }

  /// <summary>Whether <paramref name="cell"/> is one of the cells the mill can currently be fed from.</summary>
  public bool IsInputDeck(BlockPos cell) {
    foreach (BlockPos c in DeckRow(DriveReversed))
      if (c.Equals(cell))
        return true;
    return false;
  }

  /// <summary>Whether a click on the control <paramref name="controlId"/> feeds stock: the deck on the
  /// current feed side.</summary>
  /// <param name="controlId">A control id from the controls of the rolling mill layout; null is no control.</param>
  /// <returns>True for the input deck's control; false for every other id, null included.</returns>
  public bool FeedsFrom(string? controlId) =>
    controlId switch {
      BlockRollingMill.DeckNorthControl => !DriveReversed,
      BlockRollingMill.DeckSouthControl => DriveReversed,
      _ => false,
    };

  /// <summary>No control of the mill has a state. Read on physics threads: never blocks or mutates.</summary>
  public ControlState? StateOf(string controlId) => null;

  #endregion

  /// <summary>Pulls the stock back out, abandoning the pass.</summary>
  public void CancelPass() {
    if (!IsRolling)
      return;
    _remaining = 0f;
    _stalled = false;
    _piece = null;
    Feeder = null;
    MarkDirty(true);
  }

  /// <summary>Applies the completed pass's reduction and lays the piece out along the output deck where it was drawn
  /// running out. An unwelded pile under <see cref="IiexValues.RollingTempC"/> by then comes out as it went in.</summary>
  private void CompletePass() {
    if (
      _piece != null
      && _pendingGap > 0f
      && WorkPiece.FromStack(_piece) is { } piece
      && (piece.Welded || _tempC >= IiexValues.RollingTempC)
    ) {
      WorkPiece rolled = MillFeed.Rolled(piece, _pendingGap, RollSet?.Family);
      rolled.ToStack(_piece);
      if (!piece.Welded && rolled.Welded)
        Grades.Raise(_piece);
      ItemStack? finished = MillFeed.Claims(piece, rolled)
        ? ClaimFinishedPiece(rolled)
        : null;
      Notice(text =>
        EndLines(text, rolled, finished?.GetName()) is { Count: > 0 } lines
          ? string.Join(". ", lines)
          : null
      );
    }
    _pendingGap = 0f;
    Feeder = null;
    EjectPiece(lyingOut: true);
  }

  /// <summary>Swaps the piece for the finished item its stage names, when that stage needs no shear cut.</summary>
  /// <returns>The finished item, or null when the stage names none.</returns>
  private ItemStack? ClaimFinishedPiece(WorkPiece rolled) {
    if (
      _piece == null
      || Api == null
      || ScheduleFor(rolled)?.OutputAt(rolled.Thickness) is not { } code
    )
      return null;

    // The code may name an item or a block; both are tried.
    var loc = new AssetLocation(code);
    ItemStack? finished =
      Api.World.GetItem(loc) is { } item ? new ItemStack(item, _piece.StackSize)
      : Api.World.GetBlock(loc) is { } block
        ? new ItemStack(block, _piece.StackSize)
      : null;
    if (finished == null) {
      Api.Logger.Warning(
        "[iiex] Rolling mill: the stage route names output \"{0}\" at gap {1}, which resolves to no item. "
          + "The piece stays stock.",
        code,
        rolled.Thickness
      );
      return null;
    }

    Grades.Carry(_piece, finished);

    // Heat carries across from the rolled piece to the finished item.
    finished.Collectible.SetTemperature(
      Api.World,
      finished,
      _piece.Collectible.GetTemperature(Api.World, _piece)
    );
    _piece = finished;
    return finished;
  }

  private void EjectPiece(bool lyingOut = false) {
    ItemStack? piece = _piece;
    _piece = null;
    if (piece == null || Api?.Side != EnumAppSide.Server)
      return;
    piece = WorkPiece.Release(Api.World, piece);
    piece.Collectible.SetTemperature(Api.World, piece, _tempC, false);

    // Near-zero velocity; the piece settles where it was drawn running out.
    Vec3d at;
    if (lyingOut) {
      var (x, z) = MillPieceLayout.RestingOffset(_grooveX, _length, _feedFar);
      var (dx, dz) = ExOrientation.RotateXZ(
        x,
        z,
        (Block as BlockRollingMill)?.StructureAngle ?? 0
      );
      at = Api.World.BlockAccessor.OnTop(
        Pos.ToVec3d().Add(0.5 + dx, 0.6, 0.5 + dz)
      );
    } else
      at = OutputDeck.ToVec3d().Add(0.5, 0.6, 0.5);
    Api.World.SpawnItemEntity(piece, at, new Vec3d(0, 0.02, 0));
  }

  /// <summary>Nodes of the run the mill answers for: its principal and the four <c>m</c> cells. Each reads
  /// <c>1 / RunNodes</c> of the load and standing torque, which the run sums to one mill's.</summary>
  public const int RunNodes = 5;

  /// <summary>
  /// The resisting torque (N*m) one run node reads: zero when empty, the stand's draw when loaded, over
  /// <see cref="RunNodes"/>.
  /// </summary>
  public float LoadTorque(float speed) =>
    IsRolling ? StandTorque / RunNodes : 0f;

  /// <summary>Torque (N*m) the stand draws at the stock's present heat for the round under way.</summary>
  private float StandTorque =>
    RollingPass.LoadTorque(
      IiexValues.RollingHotFlowStress,
      _width,
      _draft,
      _rollRadius,
      _tempC,
      IiexValues.RollingTempC,
      IiexValues.RollingColdStressMultiplier,
      IiexValues.RollingColdSpanC
    );

  /// <summary>Standing torque (N*m) of the mill's input shaft that one run node reads, <c>1 / RunNodes</c> of it; zero until the mill is built.</summary>
  public float StandingNm =>
    IsConstructed ? IiexValues.RollingStandingNm / RunNodes : 0f;

  /// <summary>Surface area per unit volume of the piece under the rolls; falls back to <c>1</c> when unreadable.</summary>
  private float PieceAreaOverVolume =>
    WorkPiece.FromStack(_piece) is { } piece
      ? RollingPass.AreaOverVolume(piece.Width, piece.Thickness)
      : 1f;

  /// <summary>
  /// Advances the bite by how far the rolls turned over <paramref name="dt"/> seconds. A stopped
  /// run marks the pass <see cref="IsStalled"/>.
  /// </summary>
  /// <param name="dt">Seconds since the last advance.</param>
  /// <param name="speed">Roll speed in rad/s, zero or more.</param>
  /// <param name="driveNm">Torque in N*m the run is driven with before any load; above zero a stall is told as the
  /// stand's load, at zero as no drive.</param>
  /// <returns>True when the pass completed on this advance.</returns>
  public bool AdvancePass(float dt, float speed, float driveNm = 0f) {
    if (!IsRolling)
      return false;

    // Cools whether or not it is moving; rate scales with surface area over volume.
    _tempC = RollingPass.Cool(
      _tempC,
      IiexValues.RollingAmbientC,
      IiexValues.RollingCoolRate * PieceAreaOverVolume,
      dt
    );
    if (MathF.Abs(_tempC - _sentTempC) >= HeatSyncC) {
      _sentTempC = _tempC;
      MarkDirty(false);
    }

    // No progress with the drive stopped; the pass halts, unapplied.
    float travelled = speed * _rollRadius * dt;
    if (travelled <= 0f) {
      bool driven = driveNm > 0f;
      if (!_stalled || _stallDriven != driven) {
        _stalled = true;
        _stallDriven = driven;
        MarkDirty(true);
      }
      return false;
    }

    if (_stalled) {
      _stalled = false;
      MarkDirty(true);
    }
    _remaining -= travelled;
    if (_remaining > 0f)
      return false;

    _remaining = 0f;
    CompletePass();
    MarkDirty(true);
    return true;
  }

  /// <summary>Drops any stuck piece and the fitted roll set when the mill breaks.</summary>
  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    EjectPiece();
    if (_rollSet != null && Api?.Side == EnumAppSide.Server) {
      Api.World.SpawnItemEntity(_rollSet, Pos.ToVec3d().Add(0.5, 0.6, 0.5));
      _rollSet = null;
    }
    base.OnBlockBroken(byPlayer);
  }

  #region Block info

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (!IsConstructed)
      return;

    if (IsRolling && WorkPiece.FromStack(_piece) is { } rolling) {
      dsc.AppendLine(
        _stalled
          ? Lang.Get(
            _stallDriven
              ? "iiex:rollingmill-info-stalled"
              : "iiex:rollingmill-info-stalled-nodrive"
          )
        : rolling.WeldsAt(_pendingGap)
          ? Lang.Get("iiex:rollingmill-info-welding", Gauge(rolling.Thickness))
        : Lang.Get(
          "iiex:rollingmill-info-rolling",
          Gauge(rolling.Thickness),
          Gauge(rolling.Thickness - _draft)
        )
      );
      dsc.AppendLine(
        Lang.Get("iiex:rollingmill-info-load", MathF.Round(StandTorque))
      );
      foreach (string line in PassEndPreview(rolling))
        dsc.AppendLine(line);
    }

    if (RollSetType is not { } setType)
      dsc.AppendLine(Lang.Get("iiex:rollingmill-info-noset"));
    else {
      dsc.AppendLine(Lang.Get("iiex:rollingmill-info-set", SetName(setType)));
      if (GapAdjustable)
        dsc.AppendLine(Lang.Get("iiex:rollingmill-info-gap", Gauge(_rollGap)));
    }
    if (_rollsRaised)
      dsc.AppendLine(Lang.Get("iiex:rollingmill-info-raised"));
    AppendNextPass(forPlayer, dsc);
  }

  /// <summary>The words a roll set of <paramref name="type"/> goes by in the info lines and refusals: the set's
  /// name and "roll set".</summary>
  public static string SetFullName(string type) =>
    Lang.Get("iiex:rollingmill-setfull", SetName(type));

  private static string SetName(string type) =>
    Lang.Get($"iiex:rollingmill-set-{type}");

  // What the notice will say when the pass under the rolls ends.
  private IReadOnlyList<string> PassEndPreview(WorkPiece rolling) {
    if (Api == null)
      return [];
    WorkPiece rolled = MillFeed.Rolled(rolling, _pendingGap, RollSet?.Family);
    var text = new MillNoticeText(Api.World, null);
    string? claimed =
      MillFeed.Claims(rolling, rolled)
      && ScheduleFor(rolled)?.OutputAt(rolled.Thickness) is { } code
        ? text.NameOf(code)
        : null;
    return EndLines(text, rolled, claimed);
  }

  private void AppendNextPass(IPlayer forPlayer, StringBuilder dsc) {
    ItemStack? held = forPlayer?.InventoryManager?.ActiveHotbarSlot?.Itemstack;
    if (
      held == null
      || RollSet == null
      || IsRolling
      || BlockEntityFastenerBench.PartWorkedBench(held) is not null
      || WorkPiece.FromStack(Admit(held)) is not { } piece
    )
      return;

    dsc.AppendLine(
      Lang.Get(
        "iiex:rollingmill-info-side",
        Lang.Get($"iiex:rollingmill-side-{FeedSide}")
      )
    );
    FeedPlan plan = PlanFeed(piece);
    switch (plan.Kind) {
      case FeedPlanKind.Next when piece.WeldsAt(plan.To):
        dsc.AppendLine(
          Lang.Get("iiex:rollingmill-info-nextweld", Gauge(plan.To))
        );
        break;
      case FeedPlanKind.Next
      or FeedPlanKind.NoRung when plan.Want > 0f && plan.Want < plan.From:
        dsc.AppendLine(
          Lang.Get(
            "iiex:rollingmill-info-next",
            Gauge(plan.From),
            Gauge(piece.RoundTarget(plan.Want)),
            Gauge(plan.Want)
          )
        );
        break;
      case FeedPlanKind.WrongSet:
        dsc.AppendLine(
          Lang.Get("iiex:rollingmill-info-needs", SetFullName(plan.Needed!))
        );
        break;
      case FeedPlanKind.Finished:
        dsc.AppendLine(
          Lang.Get("iiex:rollingmill-info-finished", Gauge(plan.LastGauge))
        );
        break;
    }
    if (plan.Kind is FeedPlanKind.Next or FeedPlanKind.NoRung && Api != null) {
      var text = new MillNoticeText(Api.World, null);
      MillStop next = MillStops.Last(
        RollSet,
        Routes,
        Jobs,
        piece,
        GapAdjustable,
        _rollGap
      );
      if (next.Kind != MillStopKind.None)
        dsc.AppendLine(text.Passes(next));
    }
  }

  /// <summary>A gauge in voxels as the info lines and refusals word it: a bare number.</summary>
  public static string Gauge(float voxels) => RouteTextSource.Gauge(voxels);

  #endregion

  #region Persistence

  // Absent from DeclareState: persisted by the container under its inventory subtree.

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    float syncedBefore = _remaining;
    base.FromTreeAttributes(tree, worldForResolving);
    if (!tree.HasAttribute("rmFitFar"))
      _fitFar = _driveReversed;
    _drawnRemaining = MillPieceLayout.Resync(
      _drawnRemaining,
      syncedBefore,
      _remaining
    );
    _length = MathF.Max(_length, _remaining);
    if (!tree.HasAttribute("rmRollGap"))
      _rollGap = RollingMillLayout.MaxGap;
    if (Api is not { Side: EnumAppSide.Client })
      return;
    if (RollSet?.Family != _drawnFamily || _fitFar != _drawnFar) {
      _drawnFamily = RollSet?.Family;
      _drawnFar = _fitFar;
      SnapDrawnGap();
      Api.World.BlockAccessor.MarkBlockDirty(Pos);
    }
    _motion.Refresh();
  }

  #endregion
}
