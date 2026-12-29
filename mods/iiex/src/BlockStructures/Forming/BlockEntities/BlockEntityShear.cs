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
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using IronIndustryExpanded.BlockStructures.Furnaces;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Forming.BlockEntities;

/// <summary>
/// Block entity for the crop shear, a mechanical-energy consumer. A stroke is one bite: stock at
/// a named stage goes in, one product leaves and the remainder stays stock at the same stage. A job whose output is
/// stock parts the whole piece in that bite.
/// </summary>
[BlockEntityRegister]
public class BlockEntityShear : BlockEntityMpBench, IRenderer, IMotionSource {
  #region Inventory

  /// <summary>The fitted blade set - the tooling whose temper gates which jobs the shear will take.</summary>
  public const int BladeSlot = 0;

  /// <summary>The piece under the blades, held only for the duration of a stroke.</summary>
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

  /// <summary>The piece under the blades; null when none is held.</summary>
  public ItemStack? HeldPiece => _piece;

  /// <summary>The products <paramref name="stack"/> still yields under the blades: its job's count less the crops taken.</summary>
  /// <returns>0 when no job takes the stack.</returns>
  public int ProductsLeft(ItemStack stack) =>
    JobFor(stack) is { } job
      ? Math.Max(
        1,
        job.Count
          - (job.Stage == null ? 0 : WorkPiece.FromStack(stack)?.Cropped ?? 0)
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
    if (ShearPieceMesh.Of(capi, stack) is not { } mesh)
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
        Glow = () => new MotionGlow(0) { WorkTempC = _tempC },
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
        Attachments = PieceAttachments,
      }
    );
    _motion.WarmStages();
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

  /// <summary>One turn of the shear's slow shaft: 4 pi of its input shaft.</summary>
  public const float StrokeAngleRad = 4f * MathF.PI;

  /// <summary>The drawn blade travel at the stock, in voxels.</summary>
  public const float BladeTravelVx = 2.7f;

  /// <summary>Input-shaft radians per radian of the crank the blade rides.</summary>
  public const float CrankRatio = 2f;

  protected override float StrokeRad => StrokeAngleRad;

  protected override float CutEndRad => StrokeAngleRad;

  /// <summary>The crank's phase on the server, radians 0 to 2 pi: the swing's place in its turn, a function of the
  /// run's angle alone, so it turns whenever the run turns, stroke or not, and stands when the run stands.</summary>
  public float Crank => ShearCrank.Phase(DrawnAngleRad, DrawSign, CrankRatio);

  // The piece was fed with the blade already closing on it, so the close the crank next reaches is not its cut.
  [Persist("shearSkip")]
  private bool _skipClose;

  // The drawn angle less the radians turned that the stroke counts its crank at. The two part when a slipping coupling
  // locks and the shear takes the angle of the run it joins; unset after a reload.
  private double? _strokeOffset;

  // Radians by which two sums of the same steps may part by rounding.
  private const double OffsetTolerance = 1e-3;

  private double AngleOffset => DrawnAngleRad - TurnedRad;

  // The crank's phase at the last stroke tick; unset after a reload, when the first tick only notes it.
  private float? _stepPhase;

  // Whether the drawn crank's phase is rising with the run as it turns (true at rest).
  internal bool TurnsForward => DrawnSpeedRadS * DrawSign >= 0f;

  /// <summary>The input shaft's radians to the drawn blade's bottom, in the sense the drawn crank turns now. The
  /// stroke ends in the tick the crank's phase passes the bottom in either sense. A cut under way when the run's angle
  /// jumps goes on by the radians turned; short of its cut, the stroke is armed again from the crank's new place.</summary>
  protected override float StrokeLeft(float dt) {
    double offset = _strokeOffset ??= AngleOffset;
    float now = ShearCrank.Phase(TurnedRad + offset, DrawSign, CrankRatio);
    float prev = _stepPhase ?? now;
    _stepPhase = now;
    bool forward = TurnsForward;
    bool crossed = forward
      ? ShearCrank.Crossed(prev, now)
      : ShearCrank.Crossed(now, prev);
    if (crossed && !_skipClose)
      return 0f;
    if (crossed)
      _skipClose = false;
    float ahead = ShearCrank.InputToClose(now, CrankRatio, forward);
    if (_skipClose)
      ahead += MathF.Tau * CrankRatio;
    if (
      Math.Abs(AngleOffset - offset) > OffsetTolerance
      && ahead > StrokeCut.Arc(_gauge, BladeTravelVx, CrankRatio)
    ) {
      ArmStroke();
      return Remaining;
    }
    return ahead;
  }

  // The last stroke ended in a cut, not in a piece taken out from under the blades.
  [Persist("shearCut")]
  private bool _cutDone;

  // Heat of the piece under the blades; the cold multiplier is applied to this.
  [Persist("shearTempC")]
  private float _tempC;

  /// <summary>Side (vx) of the square section a whole-item job's piece is cut across when it names no stock form.</summary>
  public const float WholeItemSectionVx = 1f;

  // Depth of the cut in voxels: the piece's gauge.
  [Persist("shearGauge")]
  private float _gauge;

  // Width of the piece across the cut, in voxels.
  [Persist("shearWidth")]
  private float _width;

  // Strokes of the job in hand, and those already made on the held piece; 1 and 0 while no job runs.
  [Persist("shearStrokesOf")]
  private int _strokesOf = 1;

  [Persist("shearStrokesDone")]
  private int _strokesDone;

  // The piece is held between strokes with no stroke under way, until the next click arms the next.
  [Persist("shearWaiting")]
  private bool _waiting;

  /// <summary>Whether a piece is held between two strokes of its crop: the shear runs free and the next click on the
  /// nest arms the next stroke.</summary>
  public bool IsWaiting => _waiting;

  /// <summary>Whether a stroke is under way on a turning run, so it ends by itself.</summary>
  public bool StrokeRuns => IsStroking && Speed > 0f;

  /// <summary>Strokes the held piece's crop takes, at least one.</summary>
  public int StrokesOf => Math.Max(1, _strokesOf);

  /// <summary>Strokes already made on the held piece; the stroke under way is the next.</summary>
  public int StrokesDone => _strokesDone;

  /// <summary>Energy (J) of the stroke under way: the cut's, <see cref="IiexConfig.ShearHotStrength"/> over the
  /// piece's section and depth times the cold factor for its heat, over the job's strokes. Zero when no stroke is
  /// under way.</summary>
  public float CutEnergyJ =>
    IsStroking
      ? ShearFeed.CutEnergy(
        IiexValues.ShearHotStrength,
        _width,
        _gauge,
        ShearFeed.ColdFactor(
          _tempC,
          IiexValues.RollingTempC,
          IiexValues.ShearColdMultiplier
        )
      ) / StrokesOf
      : 0f;

  // Whether the piece under the blades is below rolling heat, so its cut costs the cold factor.
  private bool PieceIsCold =>
    IsStroking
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
    bool slips = IsStroking && RunBeltSlips();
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

  /// <summary>Offers <paramref name="stack"/> to the blades; feedstock with no crop of its own is cut as the
  /// stock item it enters as, when that has one.</summary>
  public ShearDecision TryCrop(ItemStack? stack) {
    if (!IsConstructed || IsStroking || _waiting)
      return new ShearDecision(ShearVerdict.Busy, null);

    if (
      Api != null
      && JobFor(stack) == null
      && WorkPiece.Admit(Api.World, stack) is { } admitted
      && JobFor(admitted) != null
    )
      stack = admitted;

    float tempC =
      stack != null && Api != null
        ? stack.Collectible.GetTemperature(Api.World, stack)
        : 0f;

    ShearDecision decision = ShearFeed.Decide(
      HasBlades,
      BladeTier,
      JobFor(stack),
      WorkPiece.FromStack(stack)
    );
    if (!decision.Accepted || stack == null)
      return decision;

    // Not tallied yet; committed in CompleteStroke.
    _piece = stack.Clone();
    _piece.StackSize = 1;
    _tempC = tempC;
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
    _strokesOf = Math.Max(1, decision.Job?.Strokes ?? 1);
    _strokesDone = 0;
    _cutDone = false;
    ArmStroke();
    MarkDirty(true);
    return decision;
  }

  // Arms a stroke from the crank's present phase to the cut it next reaches.
  private void ArmStroke() {
    float arc = StrokeCut.Arc(_gauge, BladeTravelVx, CrankRatio);
    _strokeOffset = AngleOffset;
    _stepPhase = Crank;
    float toCut = ShearCrank.InputToCut(
      Crank,
      arc / CrankRatio,
      CrankRatio,
      TurnsForward
    );
    _skipClose =
      toCut > ShearCrank.InputToClose(Crank, CrankRatio, TurnsForward);
    BeginStroke(toCut);
  }

  /// <summary>Arms the next stroke of the piece held between strokes.</summary>
  /// <returns>False when no piece waits.</returns>
  public bool BeginNextStroke() {
    if (!_waiting || _piece == null)
      return false;
    _waiting = false;
    ArmStroke();
    MarkDirty(true);
    return true;
  }

  /// <summary>The cut itself: the crop is committed here and nowhere else.</summary>
  protected override void CompleteStroke() {
    if (_piece != null && _strokesDone + 1 < StrokesOf) {
      _strokesDone++;
      _waiting = true;
      MarkDirty(true);
      return;
    }
    _strokesDone = 0;
    _cutDone = true;
    ItemStack? input = _piece;
    _piece = null;

    // Re-resolved rather than carried from TryCrop.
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

  /// <summary>Takes a piece out from under the blades, unchanged. Returns null when nothing is stuck.</summary>
  public ItemStack? ReleaseStuckPiece() {
    if (!IsStroking && !_waiting)
      return null;
    ItemStack? piece = _piece;
    _piece = null;
    _strokesDone = 0;
    _waiting = false;
    AbandonStroke();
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

  // Drawn crank phase, the last frame's.
  private float _drawCrank;
  private double _lastRunAngle;
  private bool _drawn;

  // The cut under way has already clanked, so its later sync does not clank again.
  private bool _clanked;

  /// <summary>Draws the blade at the crank's phase from the run's angle and clanks when the drawn crank passes the
  /// close with a piece held.</summary>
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
    DrawCrank(Api.World, angle);
  }

  private static readonly MotionState Rest = new([]);

  /// <summary>Rest: no box of the shear moves.</summary>
  public MotionState? Motion => Rest;

  // What DrawnMotion answers, filled in place so a frame allocates nothing: main thread, read before the next call.
  private readonly MotionClip[] _clips = new MotionClip[1];
  private MotionState? _drawnState;

  /// <summary>The clip drawn: <c>cycle</c> at the drawn crank's phase. One instance, filled again by each
  /// call.</summary>
  internal MotionState DrawnMotion() {
    _clips[0] = new MotionClip("cycle", ShearCrank.Frame(_drawCrank));
    return _drawnState ??= new MotionState(_clips);
  }

  /// <summary>Sets the drawn crank to the phase of the run's absolute angle, whichever angles were drawn before; the
  /// crank turns with the shaft's sense on the block's side. The first call only notes the angle for the clank.</summary>
  /// <param name="world">The client's world, for the clank.</param>
  /// <param name="nodeAngleRad">The input node's signed, unwrapped angle, radians.</param>
  public void DrawCrank(IWorldAccessor world, double nodeAngleRad) {
    float prev = _drawCrank;
    bool stepped = _drawn;
    float turn = (float)(nodeAngleRad - _lastRunAngle) * DrawSign;
    _drawCrank = ShearCrank.Phase(nodeAngleRad, DrawSign, CrankRatio);
    _lastRunAngle = nodeAngleRad;
    _drawn = true;
    bool crossed =
      turn >= 0f
        ? ShearCrank.Crossed(prev, _drawCrank)
        : ShearCrank.Crossed(_drawCrank, prev);
    if (stepped && IsStroking && !_clanked && crossed) {
      _clanked = true;
      PlayCut(world, Pos);
    }
  }

  /// <summary>+1 where the drawn crank turns with the run, -1 where it turns against it: the sense of a vanilla axle on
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

  /// <summary>Takes a sync from the server on a client: a cut the server finished before the drawn crank reached the
  /// close clanks now.</summary>
  /// <param name="world">The client's world.</param>
  /// <param name="remainingBefore">The stroke's radians left before the sync.</param>
  public void Synced(IWorldAccessor world, float remainingBefore) {
    if (!IsStroking && remainingBefore > 0f) {
      if (!_clanked && _cutDone)
        PlayCut(world, Pos);
      _clanked = false;
    } else if (IsStroking && remainingBefore <= 0f)
      _clanked = false;
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    float before = Remaining;
    int doneBefore = _strokesDone;
    base.FromTreeAttributes(tree, worldForResolving);
    if (Api?.Side != EnumAppSide.Client)
      return;
    if (_strokesDone != doneBefore)
      _clanked = false;
    Synced(Api.World, before);
    _motion.Refresh();
  }

  #endregion

  #region Tooling

  /// <summary>
  /// Fits <paramref name="blades"/> to the nest, returning the previous set through
  /// <paramref name="previous"/>. Refused mid-stroke and for anything but a blade set.
  /// </summary>
  public bool TryFitBlades(ItemStack? blades, out ItemStack? previous) {
    previous = null;
    if (!IsConstructed || IsStroking || _waiting)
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
    if (!IsStroking)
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

  /// <summary>Appends the shear's own lines to <paramref name="dsc"/>: the blades once built, and the stroke or its stall.</summary>
  public void AppendStatus(StringBuilder dsc) {
    if (IsConstructed)
      dsc.AppendLine(
        HasBlades
          ? Lang.Get("iiex:shear-blades-fitted", BladeTier)
          : Lang.Get("iiex:shear-blades-none")
      );
    if (_waiting) {
      dsc.AppendLine(Lang.Get("iiex:shear-waiting", _strokesDone, StrokesOf));
      AppendCuts(dsc);
      return;
    }
    if (!IsStroking)
      return;
    AppendCuts(dsc);
    float arc = StrokeCut.Arc(_gauge, BladeTravelVx, CrankRatio);
    dsc.AppendLine(
      Lang.Get("iiex:shear-cut-draw", StrokeCut.Torque(CutEnergyJ, arc) / 1000f)
    );
    dsc.AppendLine(Lang.Get("iiex:shear-piece-heat", _tempC.ToString("0")));
    dsc.AppendLine(
      Speed > 0f
        ? StrokesOf > 1
          ? Lang.Get(
            "iiex:shear-stroking-of",
            _strokesDone + 1,
            StrokesOf,
            SecondsLeft.ToString("0.0")
          )
          : Lang.Get("iiex:shear-stroking", SecondsLeft.ToString("0.0"))
        : Lang.Get(StalledLine)
    );
  }

  // How many of its cuts the held piece has had, for a piece that is cropped in steps.
  private void AppendCuts(StringBuilder dsc) {
    if (
      JobFor(_piece) is not { Stage: not null } job
      || WorkPiece.FromStack(_piece) is not { } piece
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

  // The line a stalled stroke shows: the slipping belt, else the piece's cold (naming the flywheel when no heater
  // takes the piece), else the plain stall.
  private string StalledLine =>
    _beltSlips ? IiexLang.StrokeHeldBelt
    : !PieceIsCold ? IiexLang.StrokeHeld
    : HollowFireLayout.Admit(WorkPiece.FromStack(_piece))
    == HollowFireLayout.Refusal.None
      ? IiexLang.ShearHeldCold
    : IiexLang.ShearHeldColdNoheater;

  #endregion

  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    // The blades and any piece mid-stroke come back with the block.
    Eject(_blades);
    Eject(_piece);
    _waiting = false;
    _blades = null;
    _piece = null;
    base.OnBlockBroken(byPlayer);
  }
}
