using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Machines;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Networks.Energy;
using IronIndustryExpanded.Networks.Energy.Belts;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Machines.Shear;

/// <summary>
/// Block entity for the crop shear, a mechanical-energy consumer. A piece laid rests until the clutch lever is pulled;
/// the eccentric then makes one turn, which is one cut: stock at a named stage goes in, one product leaves and the remainder stays stock
/// at the same stage. A job whose output is stock parts the whole piece in that bite.
/// </summary>
[BlockEntityRegister]
public class BlockEntityShear
  : BlockEntityMpBench,
    IRenderer,
    IMotionSource,
    IControlStates {
  #region Inventory

  /// <summary>The fitted blade set - the tooling whose temper gates which jobs the shear will take.</summary>
  public const int BladeSlot = 0;

  /// <summary>The piece in the jaw, from the time it is laid until it is cut or taken out.</summary>
  public const int PieceSlot = 1;

  public override string InventoryClassName => "shear";

  protected override MachineSlotSpec[] SlotSpecs =>
    [
      MachineSlotSpec.Input(ShearBladeItemDefinitions.IsBladeSet, "#6A5A3A"),
      MachineSlotSpec.AnyInput(),
    ];

  private ItemStack? _blades {
    get => Inventory[BladeSlot].Itemstack;
    set => Inventory[BladeSlot].Itemstack = value;
  }

  private ItemStack? _piece {
    get => Inventory[PieceSlot].Itemstack;
    set => Inventory[PieceSlot].Itemstack = value;
  }

  #endregion

  #region Construction

  // The drawn piece, the same list while its item, stage and cuts stand.
  private IReadOnlyList<MotionAttachment> _carried = [];
  private string? _carriedKey;

  private readonly ExSoundLoop _rumble = LineSounds.ShearRun();

  // The shaft's drawn speed in rad/s, from the angle's steps between frames; the client holds no run.
  private float _drawnSpeed;

  /// <summary>The piece in the jaw, resting or being cut; null when none is held.</summary>
  public ItemStack? HeldPiece => _piece;

  /// <summary>The products <paramref name="stack"/> still yields under the blades: its job's count less the crops taken.</summary>
  /// <returns>0 when no job takes the stack.</returns>
  public int ProductsLeft(ItemStack stack) =>
    Entered(stack) is { } piece && JobFor(piece) is { } job
      ? Math.Max(
        1,
        job.Count
          - (job.Stage == null ? 0 : WorkPiece.FromStack(piece)?.Cropped ?? 0)
      )
      : 0;

  // The held piece laid across the fixed blade at its seat.
  private IReadOnlyList<MotionAttachment> PieceAttachments() {
    if (Api is not ICoreClientAPI capi || _piece is not { } stack) {
      _carriedKey = null;
      return _carried = [];
    }
    string key = string.Concat(
      stack.Collectible.Code,
      "|",
      WorkPiece.FromStack(stack) is { } piece ? StockMesh.CacheKey(piece) : "-"
    );
    if (key == _carriedKey)
      return _carried;
    _carriedKey = key;
    _carried = [];
    if (ShearPieceMesh.Of(capi, Entered(stack)!) is not { } mesh)
      return _carried;
    ShearPiecePlacement at = ShearPieceLayout.SeatOf(
      Block is BlockShear { IsMirrored: true }
    );
    Matrix4x4 place = Matrix4x4.CreateTranslation(at.X - 8f, at.Y, at.Z - 8f);
    return _carried = [
      new MotionAttachment(ShearPieceMesh.Lay(mesh, ProductsLeft(stack)))
      {
        WorkItem = true,
        Place = () => place,
        Glow = () => new MotionGlow(0) { WorkTempC = PieceTempC },
      },
    ];
  }

  internal static readonly string[] BladeElements =
  [
    "CutterTop",
    "CutterBottom",
  ];

  /// <summary>The shape elements left out of the drawing: the blades while the nest is bare.</summary>
  /// <returns>Null when the blades are fitted.</returns>
  internal string[]? HiddenElements() => HasBlades ? null : BladeElements;

  private readonly BEBehaviorTurningParts _turning;

  private readonly BEBehaviorMotion _motion;

  public BlockEntityShear() {
    _turning = new BEBehaviorTurningParts(this);
    _turning.UseParts([]);
    Behaviors.Add(_turning);
    _motion = new BEBehaviorMotion(this);
    Behaviors.Add(_motion);
  }

  /// <summary>True once the player has paid the last construction stage; a shear short of it takes no stock, fits
  /// no blades and adds no standing load to the run.</summary>
  public bool IsConstructed => StructureStanding.Of(this).IsBuilt;

  private bool _shaftJoined;

  /// <summary>True once the shaft stage is paid, which is when the shear joins the shafts at its two ends into one
  /// run; before that they stay two runs.</summary>
  public bool ShaftFitted =>
    StructureStanding.Of(this).Reached(ShearLayout.Stages.Shafts);

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    _motion.Drive(
      new MotionSetup {
        State = DrawnMotion,
        Hidden = HiddenElements,
        Sourced = TurningPaths,
        Attachments = PieceAttachments,
      }
    );
    _motion.WarmStages();
    if (ClutchIn)
      SwingLever(0f);
    if (api.Side == EnumAppSide.Server && ShaftFitted) {
      _shaftJoined = true;
      RebuildRun();
    }
    if (api is ICoreClientAPI capi && !this.IsOverAir()) {
      capi.Event.RegisterRenderer(this, EnumRenderStage.Before, "shear-crank");
    }
  }

  public override void MarkDirty(
    bool redrawOnClient = false,
    IPlayer? skipPlayer = null
  ) {
    base.MarkDirty(redrawOnClient, skipPlayer);
    _motion.Refresh();
    if (Api?.Side != EnumAppSide.Server || ShaftFitted == _shaftJoined)
      return;
    _shaftJoined = ShaftFitted;
    RebuildRun();
  }

  private void RebuildRun() =>
    Api!
      .ModLoader.GetModSystem<BlockNetworkModSystem>()
      .RebuildFromRoot(Api.World.BlockAccessor, Pos, "mpshaft");

  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    _motion.Refresh();
  }

  public override void OnBlockRemoved() {
    Unregister();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    Unregister();
    base.OnBlockUnloaded();
  }

  private void Unregister() {
    _rumble.Dispose();
    (Api as ICoreClientAPI)?.Event.UnregisterRenderer(
      this,
      EnumRenderStage.Before
    );
  }

  #endregion

  #region The stroke

  /// <summary>One turn of the eccentric: 8 pi of the shear's input shaft.</summary>
  public const float StrokeAngleRad = CrankRatio * MathF.Tau;

  /// <summary>The drawn blade travel at the stock, in voxels.</summary>
  public const float BladeTravelVx = 1.5f;

  /// <summary>Input-shaft radians per radian of the eccentric that lifts the lever.</summary>
  public const float CrankRatio = 4f;

  // The turn of the eccentric, in input-shaft radians, that is left once the cut has ended.
  private const float ReturnRad = StrokeAngleRad / 2f;

  protected override float StrokeRad => StrokeAngleRad;

  /// <summary>The loose wheel's phase on the server, radians 0 to 2 pi: a function of the run's angle alone, so it
  /// turns whenever the run turns and stands when the run stands.</summary>
  public float Wheel =>
    ShearCrank.WheelPhase(DrawnAngleRad, DrawSign, CrankRatio);

  // The clutch tooth the eccentric is caught on, 0 to 3; -1 with the clutch out, and for a piece whose tooth is not
  // chosen yet.
  [Persist("shearTooth")]
  private int _tooth = -1;

  /// <summary>The clutch tooth the eccentric is caught on or waits for, 0 to 3; -1 while none is chosen.</summary>
  public int Tooth => _tooth;

  /// <summary>Whether the clutch is in: from the pull of its lever until the blade lever is down again.</summary>
  public bool ClutchIn => IsStroking;

  /// <summary>How far the hand lever of the clutch is pulled: 0 out, 1 in. The same on the server and the
  /// client.</summary>
  public float LeverPose => ClutchIn ? 1f : 0f;

  /// <summary>The clutch's hand lever is Hidden while the clutch is in: it neither selects nor collides.</summary>
  /// <param name="controlId">A control of the shear's layout.</param>
  /// <returns>Null for every other control and with the clutch out.</returns>
  public ControlState? StateOf(string controlId) =>
    controlId == BlockShear.ClutchControl && ClutchIn
      ? ControlState.Hidden
      : null;

  /// <summary>The eccentric's phase on the server, radians 0 to 2 pi; 0 at rest and until the tooth comes.</summary>
  public float Eccentric =>
    ClutchIn && _tooth >= 0
      ? ShearCrank.Phase(TurnedNow(Wheel, TurnsForward), TurnsForward)
      : 0f;

  // Radians the eccentric has turned by the radians left, below zero while the tooth is on its way.
  private float TurnedLeft => (StrokeAngleRad - Remaining) / CrankRatio;

  private float TurnedNow(float wheel, bool forward) =>
    ShearCrank.Turned(wheel, _tooth, forward, TurnedLeft);

  // The radians the node had turned, and the wheel's sense, at the last stroke tick; unset after a reload.
  private double? _countedAt;
  private bool? _ranForward;

  // Radians of the eccentric by which the wheel's place and the radians counted may part by rounding.
  private const float PlaceTolerance = 0.02f;

  // Whether the drawn wheel's phase is rising with the run as it turns (true at rest).
  internal bool TurnsForward => DrawnSpeedRadS * DrawSign >= 0f;

  /// <inheritdoc/>
  protected override bool TurnedToRest =>
    _tooth >= 0
    && _countedAt is { } at
    && NetworkSystem?.GetNetworkAt(NodeKey.Centre(RunPos)) != null
    && TurnedRad != at;

  /// <summary>The input shaft's radians until the lever is down again. The crop is committed in the tick the
  /// eccentric passes half its turn. When the run's angle jumps, a cut under way goes on by the radians turned; a
  /// stroke short of its cut, and one whose run has turned about, waits for the next tooth.</summary>
  protected override float StrokeLeft(float dt) {
    // A run at rest shows no sense: the last step's stands.
    bool forward = Speed > 0f ? TurnsForward : _ranForward ?? true;
    bool reversed = _ranForward is { } ran && ran != forward;
    if (
      _tooth < 0
      || (reversed && (_piece != null || Remaining > StrokeAngleRad))
    ) {
      CatchTooth();
      return Remaining;
    }
    double turned = TurnedRad;
    float before = reversed ? StrokeAngleRad - Remaining : Remaining;
    float left = before - (float)Math.Abs(turned - (_countedAt ?? turned));
    _countedAt = turned;
    _ranForward = forward;
    if (_piece != null && left <= ReturnRad) {
      CompleteCut();
      return left;
    }
    float at = (StrokeAngleRad - left) / CrankRatio;
    float wheel = Wheel;
    if (
      Math.Abs(ShearCrank.Turned(wheel, _tooth, forward, at) - at)
      <= PlaceTolerance
    )
      return left;
    if (
      left > StrokeAngleRad
      || (
        _piece != null
        && left > ReturnRad + StrokeCut.Arc(_gauge, BladeTravelVx, CrankRatio)
      )
    ) {
      CatchTooth();
      return Remaining;
    }
    _tooth = ShearCrank.ToothAt(wheel, at, forward);
    return left;
  }

  // Throws the clutch in on the tooth the wheel brings round next.
  private void CatchTooth() {
    (int tooth, float rad) = ShearCrank.NextTooth(Wheel, TurnsForward);
    _tooth = tooth;
    _countedAt = TurnedRad;
    _ranForward = TurnsForward;
    BeginStroke(StrokeAngleRad + rad * CrankRatio);
  }

  // Heat of the piece as the clutch went in; the cold multiplier is applied to this.
  [Persist("shearTempC")]
  private float _tempC;

  // Degrees C: a resting piece cools on, one being cut keeps the heat its cut started at.
  private float PieceTempC =>
    !IsStroking && _piece is { } piece && Api != null
      ? piece.Collectible.GetTemperature(Api.World, piece)
      : _tempC;

  /// <summary>Side (vx) of the square section a whole-item job's piece is cut across when it names no stock form.</summary>
  public const float WholeItemSectionVx = 1f;

  // Depth of the cut in voxels: the piece's gauge.
  [Persist("shearGauge")]
  private float _gauge;

  // Width of the piece across the cut, in voxels.
  [Persist("shearWidth")]
  private float _width;

  /// <summary>Whether a stroke is under way on a turning run, so it ends by itself.</summary>
  public bool StrokeRuns => IsStroking && Speed > 0f;

  /// <summary>Whether a piece is under the blades with the clutch in and its cut still to be made.</summary>
  public bool IsCutting => IsStroking && _piece != null;

  /// <summary>Whether the shaft stands with a piece under the blades and the stroke begun.</summary>
  public bool IsStalled => IsCutting && Speed <= 0f && StrokeMoved;

  /// <summary>Whether a piece lies in the jaw with the clutch out.</summary>
  public bool IsResting => !IsStroking && _piece != null;

  /// <summary>Seconds to the end of the cut at the shaft's present speed; zero with no cut ahead and when the shaft is
  /// at rest.</summary>
  public float SecondsToCut =>
    IsCutting && Speed > 0f ? Math.Max(0f, Remaining - ReturnRad) / Speed : 0f;

  /// <summary>Energy (J) of the cut ahead: <see cref="IiexConfig.ShearHotStrength"/> over the piece's section and
  /// depth times the cold factor for its heat. Zero when no piece is to be cut.</summary>
  public float CutEnergyJ =>
    IsCutting
      ? ShearFeed.CutEnergy(
        IiexValues.ShearHotStrength,
        _width,
        _gauge,
        ShearFeed.ColdFactor(
          _tempC,
          IiexValues.RollingTempC,
          IiexValues.ShearColdMultiplier
        )
      )
      : 0f;

  // Whether the piece under the blades is below rolling heat, so its cut costs the cold factor.
  private bool PieceIsCold =>
    IsCutting
    && ShearFeed.ColdFactor(
      _tempC,
      IiexValues.RollingTempC,
      IiexValues.ShearColdMultiplier
    ) > 1f;

  // Whether a belt on the shear's run slips with the load the cut would put on it hot: a cold piece is named only
  // when the belt would carry it hot.
  [Persist("shearBeltSlips")]
  private bool _beltSlips;

  /// <summary>Whether a belt on the shear's run slips, as the stalled shear names it; read on the server each stroke
  /// tick.</summary>
  public bool BeltSlips => _beltSlips;

  /// <inheritdoc/>
  protected override void WatchRun() {
    bool slips = IsCutting && RunBeltSlips();
    if (slips == _beltSlips)
      return;
    _beltSlips = slips;
    MarkDirty();
  }

  private bool RunBeltSlips() {
    float scale =
      1f
      / ShearFeed.ColdFactor(
        _tempC,
        IiexValues.RollingTempC,
        IiexValues.ShearColdMultiplier
      );
    if (NetworkSystem?.GetNetworkAt(NodeKey.Centre(RunPos)) is not { } run)
      return false;
    foreach (BlockPos at in run.Nodes)
      if (
        Api!
          .World.BlockAccessor.GetBlockEntity(at)
          ?.GetBehavior<BEBehaviorPulley>()
          is { } pulley
        && pulley.BeltSlips(scale)
      )
        return true;
    return false;
  }

  /// <summary>The blade seat: <see cref="BladeSlot"/>, fitted by a stack that carries a machine-tool tier. The cut,
  /// the info and the drawn blades all read it.</summary>
  public static readonly ToolMount Blades = new(
    BladeSlot,
    stack => MachineTool.TierOf(stack) >= 0
  );

  /// <summary>The temper of the fitted blades, or <c>-1</c> when the nest is bare.</summary>
  public int BladeTier => MachineTool.TierOf(Blades.Fitted(Inventory));

  /// <summary>Whether a blade set is fitted.</summary>
  public bool HasBlades => Blades.IsFitted(Inventory);

  /// <summary>The catalogue the shear reads its crops from; settable for fixtures.</summary>
  public JobRegistry Jobs { get; protected set; } = JobRegistry.Shared;

  /// <summary>The machine key the shear's jobs are declared under.</summary>
  public const string MachineKey = "iiex:shear";

  /// <summary>The crop declared for <paramref name="stack"/> at its current gauge, or null when nothing is.</summary>
  public StrokeJob? JobFor(ItemStack? stack) {
    if (stack?.Collectible?.Code is not { } code)
      return null;
    // Family is the roller branch the piece came down, not its form.
    WorkPiece? piece = WorkPiece.FromStack(stack);
    return StrokeJobs.For(
      Jobs,
      MachineKey,
      null,
      code.ToString(),
      piece?.Thickness,
      piece?.Family
    );
  }

  /// <summary>The display names of every input the shear's jobs take, comma separated; empty before the world loads.</summary>
  public string TakenNames() {
    if (Api?.World is not { } world)
      return "";
    return string.Join(
      ", ",
      Jobs.JobsOf(MachineKey)
        .Select(j => j.Piece.Code)
        .Distinct()
        .Select(code => NameOf(world, new AssetLocation(code)))
    );
  }

  private static string NameOf(IWorldAccessor world, AssetLocation code) =>
    world.GetItem(code) is { } item
      ? new ItemStack(item).GetName()
      : code.ToShortString();

  // Feedstock with no crop of its own as the stock item it enters as, when that has one; else the stack itself.
  private ItemStack? Entered(ItemStack? stack) =>
    Api != null
    && JobFor(stack) == null
    && WorkPiece.Admit(Api.World, stack) is { } admitted
    && JobFor(admitted) != null
      ? admitted
      : stack;

  /// <summary>Lays one piece of <paramref name="stack"/> in the jaw, where it rests until <see cref="PullLever"/>.
  /// Feedstock with no crop of its own is taken when the stock item it enters as has one.</summary>
  /// <param name="stack">The stack offered; left as it is.</param>
  /// <returns>The verdict; <see cref="ShearVerdict.Busy"/> while a piece is held or a stroke is under way.</returns>
  public ShearDecision TryLay(ItemStack? stack) {
    if (!IsConstructed || IsStroking || _piece != null)
      return new ShearDecision(ShearVerdict.Busy, null);

    ItemStack? entered = Entered(stack);
    ShearDecision decision = ShearFeed.Decide(
      HasBlades,
      BladeTier,
      JobFor(entered),
      WorkPiece.FromStack(entered)
    );
    if (!decision.Accepted || stack == null)
      return decision;

    _piece = stack.Clone();
    _piece.StackSize = 1;
    MarkDirty(true);
    return decision;
  }

  /// <summary>Pulls the clutch lever: the clutch takes hold at the wheel's next tooth for one turn of the eccentric,
  /// which cuts the piece in the jaw or, with none there, nothing. On a shaft at rest it waits for the shaft to
  /// turn.</summary>
  /// <returns><see cref="ShearVerdict.Ok"/> when the clutch went in, <see cref="ShearVerdict.NoBladeSet"/> without
  /// blades, <see cref="ShearVerdict.Busy"/> unbuilt or with the clutch in already.</returns>
  public ShearVerdict PullLever() {
    if (!IsConstructed || IsStroking)
      return ShearVerdict.Busy;
    if (!HasBlades)
      return ShearVerdict.NoBladeSet;

    if (Entered(_piece) is { } stack) {
      _piece = stack;
      _tempC =
        Api != null ? stack.Collectible.GetTemperature(Api.World, stack) : 0f;
      WorkPiece? piece = WorkPiece.FromStack(stack);
      StockForm? form =
        piece?.Form
        ?? (
          StockFormRegistry.Shared.TryGet(
            stack.Collectible.Code.Path,
            out StockForm? named
          )
            ? named
            : null
        );
      _gauge = piece?.Thickness ?? form?.BaseThickness ?? WholeItemSectionVx;
      _width = piece?.Width ?? form?.BaseWidth ?? WholeItemSectionVx;
    }
    CatchTooth();
    SoundLever();
    MarkDirty(true);
    return ShearVerdict.Ok;
  }

  /// <summary>The lever is down again: the clutch comes out.</summary>
  protected override void CompleteStroke() {
    _tooth = -1;
    SoundLever();
    MarkDirty(true);
  }

  // The coke oven door's open for the lever pulled, its close for the lever back.
  private void SoundLever() {
    if (Api is { Side: EnumAppSide.Server } api)
      ExSounds.PlayAt(
        api.World,
        (Block as BlockShear)?.LeverCell(Pos) ?? Pos,
        ClutchIn ? ExSounds.CokeOvenDoorOpen : ExSounds.CokeOvenDoorClose,
        range: LineSounds.OneShotRange,
        volume: LineSounds.ShearLeverVolume
      );
  }

  // The crop is committed here and nowhere else.
  private void CompleteCut() {
    ItemStack? input = _piece;
    _piece = null;

    // Re-resolved rather than carried from TryLay.
    StrokeJob? job = JobFor(input);
    if (input == null || job == null || Api == null) {
      Eject(input);
      MarkDirty(true);
      return;
    }

    // A staged job hands one product per stroke, and the last stroke the two that are left; a whole-item job hands
    // the lot.
    ItemStack? output = Resolve(job.Output, job.Stage == null ? job.Count : 1);
    if (Parted(input, job, output) is { } pieces) {
      foreach (ItemStack part in pieces)
        Eject(part);
      MarkDirty(true);
      return;
    }
    if (output != null) {
      Grades.Carry(input, output);
      StockHeat.Carry(Api.World, input, output);
    }
    ItemStack? second =
      output != null && job.Stage != null && LastCut(input, job)
        ? output.Clone()
        : null;
    Eject(output);
    Eject(second);
    Eject(second == null ? Remainder(input, job) : null);
    MarkDirty(true);
  }

  /// <summary>Whether the crop under the blades takes the last two products of the piece, which come out together
  /// with nothing left over.</summary>
  private static bool LastCut(ItemStack input, StrokeJob job) =>
    WorkPiece.FromStack(input)?.CropsLeft(job.Count) == 2;

  /// <summary>The stock pieces one stroke parts the input into, when the job's output is itself a stock form:
  /// the job's count of them, each at the input's gauge, gap, roller family, grade and heat, and uncropped.</summary>
  /// <param name="input">The piece cut.</param>
  /// <param name="job">The job it was cut under.</param>
  /// <param name="output">The job's output as an item, or null when it resolves to none.</param>
  /// <returns>One stack a piece; null when the job hands out a product and leaves a remainder.</returns>
  private ItemStack[]? Parted(ItemStack input, StrokeJob job, ItemStack? output) {
    if (
      WorkPiece.FromStack(output) is not { } cut
      || WorkPiece.FromStack(input) is not { } piece
    )
      return null;

    output!.StackSize = 1;
    (piece with { Form = cut.Form, Cropped = 0 }).ToStack(output);
    Grades.Carry(input, output);
    StockHeat.Carry(Api!.World, input, output);
    return [.. Enumerable.Range(0, job.Count).Select(_ => output.Clone())];
  }

  /// <summary>What is left of the input after one crop, or null when the job consumes it whole or the crop was the last
  /// the piece yields.</summary>
  private static ItemStack? Remainder(ItemStack input, StrokeJob job) {
    if (job.Stage == null)
      return null;
    if (WorkPiece.FromStack(input) is not { } piece)
      return input;

    WorkPiece left = piece.Crop(job.Count);
    if (left.IsSpent(job.Count))
      return null;

    left.ToStack(input);
    return input;
  }

  /// <summary>The nest cell's middle at the height of the fixed blade's edge.</summary>
  protected override Vec3d DropAt =>
    (Block as BlockShear)?.NestCell(Pos) is { } nest
      ? new Vec3d(nest.X + 0.5, Pos.Y + ShearPieceLayout.DropY, nest.Z + 0.5)
      : base.DropAt;

  /// <summary>Takes the piece out of the jaw, resting or under the blades, and lets the lever down. Returns null when no piece
  /// is held.</summary>
  public ItemStack? ReleasePiece() {
    if (_piece is not { } piece)
      return null;
    _piece = null;
    _tooth = -1;
    bool pulled = ClutchIn;
    AbandonStroke();
    if (pulled)
      SoundLever();
    MarkDirty(true);
    return piece;
  }

  #endregion

  #region The swing

  /// <inheritdoc/>
  public double RenderOrder => 0.0;

  /// <inheritdoc/>
  public int RenderRange => 24;

  /// <inheritdoc/>
  public void Dispose() { }

  // The drawn phase of the eccentric, the last frame's, and the run's angle it was drawn at.
  private float _drawPhase;
  private double _lastRunAngle;
  private bool _drawn;

  // The turn under way has already clanked; cleared with the lever down.
  private bool _clanked;

  // A piece was in the jaw during the turn under way: it leaves at the cut, which may be synced before it is drawn.
  private bool _loaded;

  /// <summary>Draws the gears and the lever from the run's angle and clanks when the drawn eccentric passes the end of
  /// the cut.</summary>
  public void OnRenderFrame(float deltaTime, EnumRenderStage stage) {
    if (Api == null)
      return;
    double angle = _turning.NodeAngleRad(0);
    _drawnSpeed = ShearPieceLayout.DrawnSpeed(
      _drawnSpeed,
      _drawn ? angle - _lastRunAngle : 0.0,
      ClientFrame.Dt(Api, deltaTime)
    );
    _rumble.Pitch = ExSoundLoop.PitchForSpeed(
      _drawnSpeed,
      ShearPieceLayout.NominalRunRadS,
      1f
    );
    _rumble.Update(Api, Pos, ShearPieceLayout.LoopOn(_drawnSpeed));
    DrawTrain(Api.World, angle, _turning.SpeedRadS(0));
  }

  private static readonly MotionState Rest = new([]);

  /// <summary>Rest: no box of the shear moves.</summary>
  public MotionState? Motion => Rest;

  // The parts that turn whenever the shaft does; the clip leaves them alone.
  internal static readonly string[] TurningPaths =
  [
    "ShaftGroup/Shaft",
    "MiddleGroup/MiddleShaft",
    "WheelGroup/ThirdWheel",
  ];

  private static readonly string[] TurningNames =
  [
    "Shaft",
    "MiddleShaft",
    "ThirdWheel",
  ];

  // Turns of each part of TurningNames per turn of the input shaft: two pairs of 12 into 24.
  private static readonly double[] TurningRatios = [1.0, -0.5, 0.25];

  internal const string HandLever = "HandLever";

  // Degrees the hand lever leans about its shaft when pulled. In the clip it stands still: it turns back what the fork
  // it hangs on turns.
  internal const float LeverThrowDeg = -17f;

  /// <summary>Seconds the drawn hand lever takes from out to in.</summary>
  internal const float LeverPullSeconds = 0.25f;

  /// <summary>Seconds the drawn hand lever takes from in to out.</summary>
  internal const float LeverReturnSeconds = 0.4f;

  // A play the shape has no clip for: it times the lever's swing, which DrawnMotion turns by an offset.
  private const string LeverSwing = "leverswing";

  private void SwingLever(float seconds) =>
    _motion.MoveTo(LeverSwing, LeverPose, seconds);

  // How far the hand lever is drawn pulled, 0 out to 1 in, slow at both ends of its swing.
  private float LeverDrawn {
    get {
      float way = _motion.Played(LeverSwing) ?? LeverPose;
      return way * way * (3f - 2f * way);
    }
  }

  // What DrawnMotion answers, filled in place so a frame allocates nothing: main thread, read before the next call.
  private readonly MotionClip[] _clips = new MotionClip[1];
  private readonly MotionOffset[] _turns = new MotionOffset[
    TurningNames.Length + 1
  ];
  private MotionState? _drawnState;

  /// <summary>The motion drawn: <c>cycle</c> at the eccentric's phase, the gears and shafts at the run's angle and the
  /// clutch's hand lever on its swing to <see cref="LeverPose"/>. One instance, filled again by each call.</summary>
  internal MotionState DrawnMotion() {
    _clips[0] = new MotionClip("cycle", ShearCrank.Frame(_drawPhase));
    // The mirrored hand's shape turns the other way for the same shaft.
    int sign = DrawSign * (Block is BlockShear { IsMirrored: true } ? -1 : 1);
    for (int i = 0; i < TurningNames.Length; i++)
      _turns[i] = new MotionOffset(
        TurningNames[i],
        new Vector3(
          0f,
          0f,
          (float)
            double.RadiansToDegrees(
              DrivePose.Wrap(_lastRunAngle * sign * TurningRatios[i])
            )
        ),
        Vector3.Zero
      );
    _turns[^1] = new MotionOffset(
      HandLever,
      new Vector3(LeverThrowDeg * LeverDrawn, 0f, 0f),
      Vector3.Zero
    );
    return _drawnState ??= new MotionState(_clips, _turns);
  }

  /// <summary>Sets the drawn wheel and eccentric from the run's absolute angle, whichever angles were drawn before. The
  /// eccentric starts when the drawn wheel brings the tooth round and rests once its turn is made.</summary>
  /// <param name="world">The client's world, for the clank.</param>
  /// <param name="nodeAngleRad">The input node's signed, unwrapped angle, radians.</param>
  /// <param name="speedRadS">The input node's speed, rad/s, signed; 0 at rest.</param>
  public void DrawTrain(
    IWorldAccessor world,
    double nodeAngleRad,
    float speedRadS
  ) {
    float turned = 0f;
    bool forward = true;
    if (ClutchIn && _tooth >= 0) {
      float wheel = ShearCrank.WheelPhase(nodeAngleRad, DrawSign, CrankRatio);
      forward =
        speedRadS != 0f
          ? speedRadS * DrawSign > 0f
          : Off(wheel, true) <= Off(wheel, false);
      turned = TurnedNow(wheel, forward);
    }
    bool closed = turned >= ShearCrank.CloseRad;
    _loaded = _piece != null || (_loaded && ClutchIn);
    if (_drawn && closed && !_clanked && _loaded)
      PlayCut(world, Pos);
    _clanked = closed || (_clanked && turned > 0f);
    _drawPhase = ShearCrank.Phase(turned, forward);
    _lastRunAngle = nodeAngleRad;
    _drawn = true;
  }

  // How far the wheel's place, read in a sense, lies from the radians counted: a run at rest shows no sense.
  private float Off(float wheel, bool forward) =>
    Math.Abs(TurnedNow(wheel, forward) - TurnedLeft);

  /// <summary>+1 where the drawn wheel turns with the run, -1 where it turns against it: the sense of a vanilla axle on
  /// the face the shaft's positive end points to, the opposite for the mirrored hand, whose clip turns the shaft the
  /// other way.</summary>
  protected virtual int DrawSign =>
    Block is BlockShear shear
      ? MPAnim.FaceSign(shear.ShaftPositiveEnd) * (shear.IsMirrored ? -1 : 1)
      : 1;

  /// <summary>Sounds the blades closing on a piece.</summary>
  /// <param name="world">The client's world.</param>
  /// <param name="at">The shear's principal cell.</param>
  public static void PlayCut(IWorldAccessor world, BlockPos at) =>
    ExSounds.PlayLocal(world, at, ExSounds.HeavyMetalHit, 0.5f, 16f);

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    bool was = ClutchIn;
    base.FromTreeAttributes(tree, worldForResolving);
    if (Api?.Side != EnumAppSide.Client)
      return;
    if (was != ClutchIn)
      SwingLever(ClutchIn ? LeverPullSeconds : LeverReturnSeconds);
    _motion.Refresh();
  }

  #endregion

  #region Tooling

  /// <summary>
  /// Fits <paramref name="blades"/> to the nest, returning the previous set through
  /// <paramref name="previous"/>. Refused with a piece in the jaw, mid-stroke and for anything but a blade set.
  /// </summary>
  public bool TryFitBlades(ItemStack? blades, out ItemStack? previous) {
    previous = null;
    if (!IsConstructed || IsStroking || _piece != null)
      return false;
    if (blades != null && !ShearBladeItemDefinitions.IsBladeSet(blades))
      return false;

    previous = _blades;
    _blades = blades;
    MarkDirty(true);
    return true;
  }

  #endregion

  #region Network

  /// <summary>The shear's draw off the run (N*m), read at its principal, its one node on the run: the cut's torque
  /// for the share of the tick that lies in the cut, nothing elsewhere or when idle.</summary>
  public override float LoadTorque(float speed) {
    if (!IsCutting)
      return 0f;
    float arc = StrokeCut.Arc(_gauge, BladeTravelVx, CrankRatio);
    return StrokeCut.Torque(CutEnergyJ, arc) * CutShareNow(speed, arc);
  }

  /// <summary>Standing torque (N*m) of the shear's input shaft; zero until the shear is built.</summary>
  public override float StandingNm =>
    IsConstructed ? IiexValues.ShearStandingNm : 0f;

  #endregion

  #region Block info

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    AppendStatus(dsc);
  }

  /// <summary>Appends the shear's own lines to <paramref name="dsc"/>: the blades once built, the piece at rest, and the
  /// stroke, its wait for the shaft or its stall.</summary>
  public void AppendStatus(StringBuilder dsc) {
    if (IsConstructed)
      dsc.AppendLine(
        HasBlades
          ? Lang.Get("iiex:shear-blades-fitted", BladeTier)
          : Lang.Get("iiex:shear-blades-none")
      );
    if (_piece is not { } piece) {
      if (IsStroking && Speed <= 0f)
        dsc.AppendLine(Lang.Get("iiex:shear-lever-waits"));
      return;
    }
    if (IsResting)
      dsc.AppendLine(Lang.Get("iiex:shear-piece-rests", piece.GetName()));
    AppendCuts(dsc);
    string heat = Lang.Get("iiex:shear-piece-heat", PieceTempC.ToString("0"));
    if (IsResting) {
      dsc.AppendLine(heat);
      return;
    }
    float arc = StrokeCut.Arc(_gauge, BladeTravelVx, CrankRatio);
    dsc.AppendLine(
      Lang.Get(
        "iiex:shear-cut-draw",
        MathF.Round(StrokeCut.Torque(CutEnergyJ, arc))
      )
    );
    dsc.AppendLine(heat);
    dsc.AppendLine(
      Speed > 0f
        ? Lang.Get("iiex:shear-stroking", SecondsToCut.ToString("0.0"))
        : Lang.Get(IsStalled ? StalledLine : "iiex:shear-cut-waits")
    );
  }

  // How many of its cuts the held piece has had, for a piece that is cropped in steps.
  private void AppendCuts(StringBuilder dsc) {
    ItemStack? stack = Entered(_piece);
    if (
      JobFor(stack) is not { Stage: not null } job
      || WorkPiece.FromStack(stack) is not { } piece
    )
      return;
    dsc.AppendLine(
      Lang.Get(
        "iiex:shear-cuts-taken",
        piece.Cropped,
        piece.Cropped + piece.CutsLeft(job.Count)
      )
    );
  }

  // The line a stalled stroke shows: the slipping belt, else the piece's cold (saying so when no heater takes
  // the piece), else the plain stall.
  private string StalledLine =>
    _beltSlips ? IiexLang.StrokeHeldBelt
    : !PieceIsCold ? IiexLang.StrokeHeld
    : HollowFireLayout.Admit(WorkPiece.FromStack(_piece))
    == HollowFireLayout.Refusal.None
      ? IiexLang.ShearHeldCold
    : IiexLang.ShearHeldColdNoheater;

  #endregion

  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    // The blades and any piece in the jaw come back with the block.
    Eject(_blades);
    Eject(_piece);
    _blades = null;
    _piece = null;
    base.OnBlockBroken(byPlayer);
  }
}
