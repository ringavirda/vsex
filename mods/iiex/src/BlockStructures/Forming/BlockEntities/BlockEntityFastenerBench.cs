using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Machines;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockStructures.Crafting;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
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
/// Block entity for the three fastener benches - the nail cutter, the bolt cutter and the riveter - one
/// machine with a die, a shape and a footprint each. A stroke makes one piece of the stock in the press; the bin
/// counts the pieces and hands a pile when it has a pile's worth.
/// </summary>
[BlockEntityRegister]
public class BlockEntityFastenerBench
  : BlockEntityMpBench,
    IMpEnergyStorage,
    IMpDriveHost,
    IRenderer,
    IMotionSource {
  #region Inventory

  /// <summary>The fitted die - the tooling that names the job this bench does.</summary>
  public const int DieSlot = 0;

  /// <summary>The blank under the press, held only for the duration of a stroke.</summary>
  public const int BlankSlot = 1;

  public override string InventoryClassName => "fastenerbench";

  protected override MachineSlotSpec[] SlotSpecs =>
    [
      MachineSlotSpec.Input(IsDie, "#6A5A3A"),
      MachineSlotSpec.Input(stack => JobFor(stack) != null),
    ];

  private ItemStack? _die {
    get => Inventory[DieSlot].Itemstack;
    set => Inventory[DieSlot].Itemstack = value;
  }

  private ItemStack? _blank {
    get => Inventory[BlankSlot].Itemstack;
    set => Inventory[BlankSlot].Itemstack = value;
  }

  /// <summary>The catalogue the bench reads its jobs from; settable for fixtures.</summary>
  public JobRegistry Jobs { get; protected set; } = JobRegistry.Shared;

  /// <summary>Whether <paramref name="stack"/> is a die: a job of one of the three benches names it as its
  /// tool.</summary>
  public bool IsDie(ItemStack? stack) =>
    BenchDieItemDefinitions.JobsOfDie(Jobs, stack).Count > 0;

  /// <summary>Whether a die is fitted; false for a die whose job is no longer loaded, which the slot still
  /// holds.</summary>
  public bool HasDie => IsDie(_die);

  /// <summary>Whether the die slot holds anything, a die with no loaded job included; what comes out by hand.</summary>
  public bool HoldsDie => _die != null;

  #endregion

  #region Clips

  /// <summary>True when the machine has no construction or the player has paid its last stage; a machine
  /// short of it takes no piece, fits no die and draws nothing off the run.</summary>
  public bool IsConstructed => StructureStanding.Of(this).IsBuilt;

  private string DriveStage =>
    MachineKey switch {
      BlockFastenerBench.BoltCutter => BoltcutterLayout.Stages.Spindles,
      BlockFastenerBench.Riveter => RiveterLayout.Stages.Shaft,
      _ => NailcutterLayout.Stages.Shaft,
    };

  /// <summary>True once the drive stage is paid, which is when the bench's shaft port joins the run; before that
  /// a shaft beside it stays a run of its own.</summary>
  public bool DriveFitted => StructureStanding.Of(this).Reached(DriveStage);

  bool IMpDriveHost.DriveOpen => DriveFitted;

  private readonly MpDriveJoin _join;

  public override void MarkDirty(
    bool redrawOnClient = false,
    IPlayer? skipPlayer = null
  ) {
    base.MarkDirty(redrawOnClient, skipPlayer);
    _join.Sync();
  }

  private readonly BEBehaviorTurningParts _turning;
  private readonly BEBehaviorMotion _motion;
  private float _driveFrame;
  private float _cycleFrame;

  public BlockEntityFastenerBench() {
    _turning = new BEBehaviorTurningParts(this);
    _turning.UseParts([]);
    Behaviors.Add(_turning);
    _motion = new BEBehaviorMotion(this);
    Behaviors.Add(_motion);
    _join = new MpDriveJoin(this, () => RunPos);
  }

  /// <summary>The frame of <see cref="BenchDrive.Clip"/> the drive groups are drawn at, 0 inclusive to
  /// <see cref="BenchDrive.ClipFrames"/> exclusive.</summary>
  internal float DriveFrame => _driveFrame;

  /// <summary>The frame of the <c>cycle</c> clip the work's motion is drawn at, from the stroke's progress; 0
  /// while no stroke runs.</summary>
  internal float CycleFrame => _cycleFrame;

  public double RenderOrder => 0.0;

  public int RenderRange => 24;

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    ApplyReload();
    _motion.Drive(
      new MotionSetup {
        State = DrawnMotion,
        Compose = ComposeBin,
        Sourced = PieceElements,
        Textures = PieceTextures,
        Glow = PieceGlow,
      }
    );
    _motion.WarmStages();
    _drawnHeat = PieceHeat;
    _shown = ShownKey();
    _join.Sync();
    (api as ICoreClientAPI)?.Event.RegisterRenderer(
      this,
      EnumRenderStage.Before,
      "fastener-bench-drive"
    );
  }

  private static readonly MotionState Rest = new([]);

  /// <summary>Rest: no box of a bench moves.</summary>
  public MotionState? Motion => Rest;

  // What DrawnMotion answers, filled in place so a frame allocates nothing: main thread, read before the next call.
  private readonly MotionClip[] _clips = new MotionClip[2];
  private MotionState? _drawnState;

  /// <summary>The clips drawn: <see cref="BenchDrive.Clip"/> at <see cref="DriveFrame"/> and <c>cycle</c> at
  /// <see cref="CycleFrame"/>. One instance, filled again by each call.</summary>
  internal MotionState DrawnMotion() {
    _clips[0] = new MotionClip(BenchDrive.Clip, _driveFrame);
    _clips[1] = new MotionClip("cycle", _cycleFrame);
    return _drawnState ??= new MotionState(_clips);
  }

  public void OnRenderFrame(float dt, EnumRenderStage stage) {
    if (Api == null)
      return;
    if (PieceHeat != _drawnHeat) {
      Redraw();
      Api.World.BlockAccessor.MarkBlockDirty(Pos);
    }
    StepDrive(_turning.NodeAngleRad(0));
    StepCycle(_turning.NodeAngleRad(0), ClientFrame.Dt(Api, dt));
    SoundStrike();
  }

  // The stroke under way has sounded its cut.
  private bool _struck;

  /// <summary>The sound a stroke's cut lands with: the heading blow of the riveter, the shear's knock for the nail
  /// and bolt cuts.</summary>
  internal static AssetLocation StrikeSound(string machine) =>
    machine == BlockFastenerBench.Riveter
      ? ExSounds.AnvilHitShort
      : ExSounds.HeavyMetalHit;

  // Sounds the cut once a stroke, as the drawn stroke reaches the progress where its cut ends.
  private void SoundStrike() {
    if (
      !StrikeDue(
        IsStroking,
        _shownProgress,
        CutEndProgress(MachineKey),
        ref _struck
      )
      || Api == null
    )
      return;
    ExSounds.PlayLocal(Api.World, Pos, StrikeSound(MachineKey), 0.5f, 16f);
  }

  /// <summary>Whether the cut of the stroke under way sounds now: once, when the stroke's progress first reaches
  /// <paramref name="cutEnd"/>.</summary>
  /// <param name="stroking">Whether a stroke is under way.</param>
  /// <param name="progress">The stroke's drawn progress, 0 to 1.</param>
  /// <param name="cutEnd">The progress at which the cut sounds, from <see cref="CutEndProgress"/>.</param>
  /// <param name="struck">Whether this stroke has sounded; set here, cleared when the stroke is not past the cut.</param>
  internal static bool StrikeDue(
    bool stroking,
    float progress,
    float cutEnd,
    ref bool struck
  ) {
    if (!stroking || progress < cutEnd) {
      struck = false;
      return false;
    }
    if (struck)
      return false;
    struck = true;
    return true;
  }

  /// <summary>The share of a stroke at which its cut ends and the cut sounds: for the nail cutter the drive clip's
  /// strike, where the stroke ends, one cycle frame before the clip's last; half the stroke for the others.</summary>
  /// <param name="machine">The bench's <c>type</c> variant.</param>
  /// <returns>0 to 1.</returns>
  internal static float CutEndProgress(string machine) =>
    machine == BlockFastenerBench.NailCutter
      ? (BenchDrive.ClipFrames - 2f) / (BenchDrive.ClipFrames - 1f)
      : 0.5f;

  // Radians left and node angle at the last change of the remaining; what that change took off; progress shown.
  private float _syncRemaining;
  private double _syncAngle;
  private float _syncStep;
  private float _shownProgress;

  /// <summary>Seconds a cycle clip cut short takes to ease back to rest.</summary>
  internal const float ReturnSeconds = 0.5f;

  private float _returnLeft;
  private float _returnFrom;

  /// <summary>Sets the cycle clip to the stroke's progress, carried between the server's stroke ticks by the
  /// run node's turn since the remaining last changed. The carry never exceeds what the last change took off,
  /// never passes the stroke's end and never takes back progress already shown in the stroke. A stroke that ends
  /// with more left than its last step could have taken off was abandoned: the clip then eases to rest over
  /// <see cref="ReturnSeconds"/> instead of jumping.</summary>
  /// <param name="nodeAngleRad">The node's signed, unwrapped angle, radians.</param>
  /// <param name="dt">Seconds since the last call, 0 or more; carries an ease back to rest.</param>
  internal void StepCycle(double nodeAngleRad, float dt = 0f) {
    if (!IsStroking) {
      if (_shownProgress > 0f && _syncRemaining > _syncStep * 1.5f) {
        _returnFrom = _cycleFrame;
        _returnLeft = ReturnSeconds;
      }
      _syncRemaining = 0f;
      _syncStep = 0f;
      _shownProgress = 0f;
      _returnLeft = Math.Max(0f, _returnLeft - dt);
      float t = _returnLeft / ReturnSeconds;
      _cycleFrame =
        _returnLeft > 0f
          ? _returnFrom * t * t * (3f - 2f * t)
          : BenchDrive.CycleFrame(0f);
      return;
    }
    _returnLeft = 0f;
    float floor = _shownProgress;
    if (Remaining != _syncRemaining) {
      bool sameStroke = _syncRemaining > Remaining;
      _syncStep = sameStroke ? _syncRemaining - Remaining : 0f;
      floor = sameStroke ? floor : 0f;
      _syncRemaining = Remaining;
      _syncAngle = nodeAngleRad;
    }
    float turned = Math.Min(
      (float)Math.Abs(nodeAngleRad - _syncAngle),
      _syncStep
    );
    _shownProgress = Math.Max(floor, 1f - (Remaining - turned) / StrokeRad);
    _cycleFrame = BenchDrive.CycleFrame(_shownProgress);
  }

  /// <summary>Sets the drive clip to the run node's absolute angle.</summary>
  /// <param name="nodeAngleRad">The node's signed, unwrapped angle, radians.</param>
  internal void StepDrive(double nodeAngleRad) =>
    _driveFrame = BenchDrive.Frame(
      nodeAngleRad,
      BenchDrive.Sign(MachineKey, Block.Shape.rotateY),
      StrokeRad
    );

  public void Dispose() { }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    _reloaded = worldForResolving.Side == EnumAppSide.Server;
    ApplyReload();
    if (Api?.Side != EnumAppSide.Client || ShownKey() == _shown)
      return;
    _shown = ShownKey();
    Redraw();
    Api.World.BlockAccessor.MarkBlockDirty(Pos);
  }

  // Set by a server-side load until the bench can tell what it was holding: its block and api come with Initialize.
  private bool _reloaded;

  // A saved bench is never held: the nail machine puts its plate out with the strokes done, and a half stroke of
  // the bolt cutter counts nothing. The heading machine keeps its piece and runs on.
  private void ApplyReload() {
    if (!_reloaded || Api == null || Block == null)
      return;
    _reloaded = false;
    if (_blank == null || !HandWorked || Feeding)
      return;
    AbandonStroke();
    if (MachineKey == BlockFastenerBench.NailCutter) {
      CarryProgress(_blank);
      Eject(_blank);
      _blank = null;
      _strokesDone = 0;
    }
    MarkDirty(true);
  }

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

  private void Unregister() =>
    (Api as ICoreClientAPI)?.Event.UnregisterRenderer(
      this,
      EnumRenderStage.Before
    );

  #endregion

  #region The job

  /// <summary>One turn of the slow shaft: 4 pi of the input shaft on the bolt cutter and the riveter, 2 pi on
  /// the nail cutter.</summary>
  protected override float StrokeRad => StrokeRadOf(MachineKey);

  /// <summary>Radians of the input shaft in one stroke of a bench.</summary>
  /// <param name="machine">The bench's <c>type</c> variant.</param>
  internal static float StrokeRadOf(string machine) =>
    machine == BlockFastenerBench.NailCutter ? 2f * MathF.PI : 4f * MathF.PI;

  /// <summary>The nail cutter's cut ends on the strike, where its stroke ends; the others' at half the stroke.</summary>
  protected override float CutEndRad =>
    MachineKey == BlockFastenerBench.NailCutter ? StrokeRad : base.CutEndRad;

  /// <inheritdoc/>
  protected override float? StrikeDistanceRad {
    get {
      if (BenchDrive.StrikeFrame(MachineKey) is not { } strike)
        return null;
      float sign = BenchDrive.Sign(MachineKey, Block?.Shape?.rotateY ?? 0f);
      float distance = BenchDrive.StrikeDistance(
        Run.DrawnAngleRad,
        sign,
        MathF.Sign(Run.DrawnSpeedRadS),
        StrokeRad,
        strike
      );
      float arc = CutFor()?.ArcRad(StrokeRad) ?? 0f;
      return arc < StrokeRad && distance < arc
        ? distance + StrokeRad
        : distance;
    }
  }

  // Strokes of the job in hand already made; 0 while no job runs.
  [Persist("benchStrokes")]
  private int _strokesDone;

  /// <summary>Which bench this is, read off the block's own <c>type</c> variant.</summary>
  public string MachineKey => BlockFastenerBench.MachineOf(Block) ?? "";

  /// <summary>The machine key this bench's jobs are declared under.</summary>
  public string JobMachineKey =>
    BenchDieItemDefinitions.JobMachineKey(MachineKey);

  /// <summary>Every job the fitted die has on this bench; empty with no die or a die for another machine.</summary>
  public IReadOnlyList<StrokeJob> DieJobs => JobsFor(_die);

  /// <summary>The die seat: <see cref="DieSlot"/>, fitted by a die made for this bench. The jobs and the drawn tooling
  /// both read it, so a die for another bench is neither worked with nor drawn.</summary>
  public ToolMount DieMount => _dieMount ??= new(DieSlot, TakesDie);

  private ToolMount? _dieMount;

  /// <summary>Whether <paramref name="die"/> may be fitted here: a job of this bench names it as its tool.</summary>
  public bool TakesDie(ItemStack? die) => JobsFor(die).Count > 0;

  private IReadOnlyList<StrokeJob> JobsFor(ItemStack? die) {
    IReadOnlyList<Job> named = Jobs.ToolOf(die);
    return
    [
      .. Jobs.JobsOf(JobMachineKey).Where(named.Contains).Select(StrokeJob.Of),
    ];
  }

  /// <summary>The job the fitted die has for <paramref name="stack"/>, or null when it has none.</summary>
  public StrokeJob? JobFor(ItemStack? stack) =>
    stack?.Collectible?.Code is { } code
      ? StrokeJobs.For(Jobs, JobMachineKey, _die, code.ToString(), null, null)
      : null;

  /// <summary>One stack of each input the fitted die takes, sized at the pieces the job needs; empty with no die
  /// or a die for another machine.</summary>
  public ItemStack[] InputStacks() =>
    [
      .. DieJobs
        .Select(job => Resolve(job.Input, job.InputCount))
        .OfType<ItemStack>(),
    ];

  /// <summary>Whether a player's held button is feeding the bench; set at the start of the hold and cleared
  /// at its end. Not saved.</summary>
  public bool Feeding { get; set; }

  /// <summary>The nail machine and the bolt cutter work only while the control is held; the riveter runs on
  /// the drive once loaded.</summary>
  protected override bool Held =>
    Feeding || MachineKey == BlockFastenerBench.Riveter;

  // Whether the operator's hold works the bench; the riveter is loaded by a click and runs on the drive.
  private bool HandWorked => MachineKey != BlockFastenerBench.Riveter;

  // Pieces the bin counts to one pile: the strokes of each stock piece the pile is worth.
  private static int PilePieces(StrokeJob job) =>
    job.Strokes * job.StocksPerPile;

  /// <summary>Item attribute that carries the strokes a stock piece has had worked, int.</summary>
  public const string StrokesDoneKey = "benchStrokesDone";

  /// <summary>The bench a piece that carries worked strokes belongs to.</summary>
  /// <param name="stack">Any stack; null is allowed.</param>
  /// <returns>Its <see cref="BenchDieItemDefinitions"/> machine key, or null for a stack with no strokes or one that
  /// is no bench's stock.</returns>
  public static string? PartWorkedBench(ItemStack? stack) =>
    stack?.Attributes?.GetInt(StrokesDoneKey) > 0
      ? BenchDieItemDefinitions.MachineOf(stack.Collectible.Code)
      : null;

  /// <summary>Refuses a part-worked piece to anything but its own bench, telling the player where it goes.</summary>
  /// <param name="stack">The offered stack, left as it is.</param>
  /// <param name="player">Told the line when on the server; null tells nobody.</param>
  /// <param name="taker">The machine key of the bench offered the piece; null for any other taker.</param>
  /// <returns>True when the piece must stay where it is.</returns>
  public static bool RefusePartWorked(
    ItemStack? stack,
    IPlayer? player,
    string? taker = null
  ) {
    if (PartWorkedBench(stack) is not { } machine || machine == taker)
      return false;
    (player as IServerPlayer)?.SendIngameError(BenchLines.PartWorked(machine));
    return true;
  }

  // Pieces the bin has counted toward the next pile; a partial count is kept until the pile completes.
  [Persist("binPieces")]
  private int _binPieces;

  /// <summary>Pieces made and counted in the bin toward its next pile, 0 up to one stock's worth less one.</summary>
  public int BinPieces => _binPieces;

  // The output of the job the count belongs to; null while the count is 0.
  [Persist("binProduct")]
  private string? _binProduct;

  // Pieces the last change of die or product dropped from the count; shown until the next pile is handed.
  [Persist("binDropped")]
  private int _binDropped;

  /// <summary>Pieces a change of die or product dropped from the count and not yet followed by a pile.</summary>
  public int BinDropped => _binDropped;

  // The count belongs to its product: a partial count of another product does not carry over.
  private void DropRemainder() {
    if (_binPieces > 0)
      _binDropped = _binPieces;
    _binPieces = 0;
    _binProduct = null;
  }

  // Reads the strokes a stock piece arrives with and clears the mark; 0 for a piece that has none.
  private int TakeProgress(ItemStack stock, StrokeJob job) {
    int done = stock.Attributes.GetInt(StrokesDoneKey);
    stock.Attributes.RemoveAttribute(StrokesDoneKey);
    return System.Math.Clamp(done, 0, System.Math.Max(0, job.Strokes - 1));
  }

  // Marks the strokes worked on a piece that leaves the press.
  private void CarryProgress(ItemStack stock) {
    if (_strokesDone > 0)
      stock.Attributes.SetInt(StrokesDoneKey, _strokesDone);
  }

  /// <summary>The piece in work, or null when the bench is free. A job that takes several input pieces holds them
  /// here as one stack while the rest arrive.</summary>
  public ItemStack? PieceInWork => _blank;

  /// <summary>Whether a stroke is under way on a turning run. On the riveter it ends by itself; on the nail machine
  /// and the bolt cutter it goes on only while the control is held.</summary>
  public bool StrokeRuns => IsStroking && Speed > 0f;

  /// <summary>Whether the press holds fewer input pieces than its job takes, so no stroke has begun.</summary>
  public bool IsWaitingForPieces =>
    _blank != null
    && JobFor(_blank) is { } job
    && _blank.StackSize < job.InputCount;

  /// <summary>Offers <paramref name="stack"/> to the press; returns the verdict either way. The press
  /// takes one piece whatever the run's drive; the stroke begins once the job's last input piece is in and
  /// goes on as the run turns.</summary>
  public BenchDecision TryPress(ItemStack? stack) {
    if (!IsConstructed)
      return new BenchDecision(BenchVerdict.NoJob, null);
    BenchDecision decision = BenchFeed.Decide(HasDie, JobFor(stack));
    if (!decision.Accepted || stack == null)
      return decision;
    StrokeJob job = decision.Job!;
    bool topsUp =
      _blank != null
      && _blank.Collectible == stack.Collectible
      && _blank.StackSize < job.InputCount;
    if (_blank != null && !topsUp)
      return new BenchDecision(BenchVerdict.Busy, job);
    if (!HasRoomFor(Resolve(job.Output, job.Count)))
      return new BenchDecision(BenchVerdict.BinFull, job);

    if (topsUp)
      _blank!.StackSize++;
    else {
      _blank = stack.Clone();
      _blank.StackSize = 1;
      _strokesDone = TakeProgress(_blank, job);
    }
    ExSounds.Play(Api, Pos, ExSounds.Ingot, 0.5f);
    if (_blank!.StackSize >= job.InputCount)
      BeginStroke();
    MarkDirty(true);
    return decision;
  }

  /// <summary>Starts the stroke of a piece that is loaded and idle, as a hold on a bolt blank left in the press
  /// does; no piece is taken from the hand.</summary>
  /// <returns>True when a stroke began.</returns>
  public bool Resume() {
    if (
      !IsConstructed
      || _blank == null
      || IsStroking
      || IsWaitingForPieces
      || JobFor(_blank) == null
    )
      return false;
    BeginStroke();
    MarkDirty(true);
    return true;
  }

  /// <summary>Whether a feed of <paramref name="stack"/> would go on: the machine is built, the die has a job
  /// for it and the bin has room for the job's product.</summary>
  public bool CanFeed(ItemStack? stack) =>
    IsConstructed
    && JobFor(stack) is { } job
    && HasRoomFor(Resolve(job.Output, job.Count));

  /// <summary>The press coming down; the job is re-resolved, not carried from <see cref="TryPress"/>. The blank
  /// stays under the press until the job's last stroke.</summary>
  protected override void CompleteStroke() {
    StrokeJob? job = JobFor(_blank);
    if (_blank == null || job == null || Api == null) {
      Eject(_blank);
      _blank = null;
      _strokesDone = 0;
      MarkDirty(true);
      return;
    }

    _strokesDone++;
    int pile = PilePieces(job);
    if (_binProduct != job.Output) {
      DropRemainder();
      _binProduct = job.Output;
    }
    if (++_binPieces >= pile) {
      _binPieces -= pile;
      _binDropped = 0;
      Deposit(Resolve(job.Output, job.Count), _blank);
      Eject(MachineToolWear.Apply(Inventory[DieSlot], 1));
    }
    if (_strokesDone < job.Strokes) {
      BeginStroke(StrokeRad);
      MarkDirty(true);
      return;
    }

    _blank = null;
    _strokesDone = 0;
    MarkDirty(true);
  }

  /// <summary>Takes the piece, or the pieces a job is still waiting to fill, back out from under the press,
  /// marked with the strokes already worked on it; returns null when the press is empty.</summary>
  public ItemStack? ReleaseStuckBlank() {
    if (_blank == null)
      return null;
    ItemStack? blank = _blank;
    CarryProgress(blank);
    _blank = null;
    _strokesDone = 0;
    AbandonStroke();
    MarkDirty(true);
    return blank;
  }

  /// <summary>The hold ended: the stroke in hand is cut off and counts nothing. The nail machine gives the
  /// plate back with its strokes done; the bolt cutter keeps the blank loaded; the riveter is unaffected.</summary>
  /// <param name="byPlayer">The player who let go; takes the plate, or has it dropped at their feet when the
  /// inventory is full.</param>
  public void ReleasePiece(IPlayer byPlayer) {
    if (_blank == null || !HandWorked || Api?.Side != EnumAppSide.Server)
      return;
    if (MachineKey != BlockFastenerBench.NailCutter) {
      AbandonStroke();
      MarkDirty(true);
      return;
    }
    if (ReleaseStuckBlank() is not { } plate)
      return;
    Api.World.GiveOrDrop(byPlayer, plate, byPlayer.Entity.Pos.XYZ);
  }

  #endregion

  #region The bin

  // The product the bench has made and nobody has taken yet; only a bench with a drawn bin keeps one.
  [Persist("benchTray")]
  private ItemStack? _tray;

  /// <summary>Whether the bench has a bin; one without drops its product at the bench.</summary>
  public bool HasBin =>
    MachineKey
      is BlockFastenerBench.NailCutter
        or BlockFastenerBench.BoltCutter
        or BlockFastenerBench.Riveter;

  /// <summary>The product waiting in the bin, or null when it is empty.</summary>
  public ItemStack? Bin => _tray;

  /// <summary>How full the bin draws: 0 empty, then 1, 2 and 3 for up to a third, up to two thirds and
  /// above of the product's max stack.</summary>
  public int BinLevel {
    get {
      if (_tray == null)
        return 0;
      int max = System.Math.Max(1, _tray.Collectible.MaxStackSize);
      return (3 * _tray.StackSize + max - 1) / max;
    }
  }

  /// <summary>Whether a refused <paramref name="job"/> was refused because the bin holds another kind, not
  /// because it is full of the job's own product.</summary>
  public bool BinHoldsOtherThan(StrokeJob job) =>
    _tray != null
    && Resolve(job.Output, job.Count) is { } product
    && product.Collectible != _tray.Collectible;

  /// <summary>The name of what <paramref name="job"/> makes, or an empty string when its output does not resolve.</summary>
  public string ProductName(StrokeJob job) =>
    Resolve(job.Output, job.Count)?.GetName() ?? "";

  private bool HasRoomFor(ItemStack? product) =>
    !HasBin
    || product == null
    || _tray == null
    || (
      _tray.Collectible == product.Collectible
      && _tray.StackSize + product.StackSize <= product.Collectible.MaxStackSize
    );

  // The product leaves at the heat of the blank it was made from; a pile in the bin takes the mean of both by count.
  private void Deposit(ItemStack? product, ItemStack? blank) {
    if (product == null)
      return;
    if (blank != null)
      StockHeat.Carry(Api!.World, blank, product);
    if (!HasBin || (_tray != null && _tray.Collectible != product.Collectible)) {
      Eject(product);
      return;
    }

    int moved = System.Math.Min(
      product.Collectible.MaxStackSize - (_tray?.StackSize ?? 0),
      product.StackSize
    );
    if (moved > 0) {
      if (_tray == null) {
        _tray = product.Clone();
        _tray.StackSize = moved;
      } else {
        StockHeat.Set(
          Api!.World,
          _tray,
          StockHeat.Mean(
            Api.World,
            [(_tray, _tray.StackSize), (product, moved)]
          )
        );
        _tray.StackSize += moved;
      }
    }
    if (moved < product.StackSize) {
      product.StackSize -= moved;
      Eject(product);
    }
  }

  /// <summary>Whether the bin holds as much of its product as one stack takes.</summary>
  public bool BinIsFull =>
    _tray != null && _tray.StackSize >= _tray.Collectible.MaxStackSize;

  /// <summary>Empties the bin.</summary>
  /// <returns>The product that was in it, or null when it was empty.</returns>
  public ItemStack? TakeBin() {
    ItemStack? taken = _tray;
    if (taken == null)
      return null;
    _tray = null;
    MarkDirty(true);
    return taken;
  }

  private string? _shown;

  /// <summary>The groups of the shape the bench shows beyond its fixed ones: the piece in work while a job
  /// runs, the bin's fill level and the fitted tool, each as a subtree selector by full path. The bolt cutter's
  /// piece and its waiting pairs are on its die carriage, a pair fewer for each stroke done; the riveter's is the small square under the bolt die and the heading rod under
  /// the rivet die, and its bin is a heap of bolt blanks or of rivets in the tray. Tools are drawn only while
  /// fitted, <see cref="BlockFastenerBench.ToolGroups"/>.</summary>
  public IReadOnlyList<string> ShownGroups {
    get {
      if (!HasBin)
        return [];
      var groups = new List<string>();
      groups.AddRange(
        DieMount.Drawn(
          Inventory,
          die => BlockFastenerBench.GroupsOf(die.Collectible.Code)
        )
      );
      bool riveter = MachineKey == BlockFastenerBench.Riveter;
      bool drawsPiece =
        _blank != null
        && BlockFastenerBench.DrawsStock(MachineKey, _blank.Collectible.Code);
      if (drawsPiece && MachineKey == BlockFastenerBench.BoltCutter)
        groups.AddRange(BoltBundleGroups(_strokesDone));
      else if (drawsPiece)
        groups.Add(
          riveter && _blank!.Collectible.LastCodePart() == "smallsquare"
            ? SquareLengths[
              System.Math.Clamp(_strokesDone, 0, SquareLengths.Length - 1)
            ]
          : MachineKey == BlockFastenerBench.NailCutter
            ? NailPlateLengths[
              System.Math.Clamp(_strokesDone, 0, NailPlateLengths.Length - 1)
            ]
          : "PieceInWork/*"
        );
      string? level = BinLevel switch {
        1 => "BinLow",
        2 => "BinMid",
        3 => "BinFull",
        _ => null,
      };
      if (level != null) {
        string bin =
          MachineKey == BlockFastenerBench.NailCutter ? "NailTray/Box"
          : !riveter ? "Tray"
          : _tray!.Collectible.FirstCodePart() == "boltblank" ? "Tray/Blanks"
          : "Tray/Rivets";
        groups.Add($"{bin}/{level}/*");
      }
      return groups;
    }
  }

  // The blank and nut in work, and one waiting blank and nut pair less for each stroke done (3 less at the fourth).
  private static IEnumerable<string> BoltBundleGroups(int strokesDone) {
    yield return "PieceInWork/BlankHead/*";
    yield return "PieceInWork/BlankShank/*";
    yield return "PieceInWork/Nut/*";
    int waiting = System.Math.Clamp(3 - strokesDone, 0, 3);
    for (int pair = 1; pair <= waiting; pair++)
      yield return $"PieceInWork/Waiting{pair}/*";
  }

  // The plate drawn in the press for 0, 1, 2 and 3 strokes done: one element, a quarter shorter each.
  private static readonly string[] NailPlateLengths =
  [
    "PieceInWork/NailPlate",
    "PieceInWork/NailPlate3",
    "PieceInWork/NailPlate2",
    "PieceInWork/NailPlate1",
  ];

  // The small square drawn in the press for 0, 1, 2 and 3 strokes done: one element, a quarter shorter each.
  private static readonly string[] SquareLengths =
  [
    "PieceSquare/Square",
    "PieceSquare/Square3",
    "PieceSquare/Square2",
    "PieceSquare/Square1",
  ];

  private const string ToolSeat = "tool";
  private const string PieceSeat = "piece";

  /// <summary>What the bench draws from an item's or block's own shape, each at a seat of its job machine file: a
  /// fitted die without groups in <see cref="BlockFastenerBench.ToolGroups"/> at <c>tool</c>, and a piece in work
  /// the bench's shape does not draw at <c>piece</c>. Empty for a seat the file does not give an origin.</summary>
  internal IReadOnlyList<(ItemStack Stack, JobSeat Seat)> Seated {
    get {
      var seated = new List<(ItemStack, JobSeat)>();
      foreach (
        ItemStack die in DieMount.Drawn<ItemStack>(
          Inventory,
          die =>
            BlockFastenerBench.GroupsOf(die.Collectible.Code).Length == 0
              ? [die]
              : []
        )
      )
        Seat(die, ToolSeat);
      if (
        _blank != null
        && !BlockFastenerBench.DrawsStock(MachineKey, _blank.Collectible.Code)
      )
        Seat(_blank, PieceSeat);
      return seated;

      void Seat(ItemStack stack, string name) {
        if (
          Jobs.Machine(BenchDieItemDefinitions.JobMachineKey(MachineKey))
            ?.Seats.GetValueOrDefault(name) is { Origin: not null } seat
        )
          seated.Add((stack, seat));
      }
    }
  }

  private string ShownKey() =>
    string.Join(
      ',',
      ShownGroups.Concat(
        Seated.Select(s => s.Stack.Collectible.Code.ToString())
      )
    );

  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    bool skip = base.OnTesselation(mesher, tesselator);
    if (Api is not ICoreClientAPI capi)
      return skip;
    int band = _drawnHeat;
    foreach ((ItemStack stack, JobSeat seat) in Seated)
      SeatedMesh.Add(
        capi,
        mesher,
        tesselator,
        stack,
        seat,
        Block,
        band > 0 && stack == _blank ? HeatGlow.BandTemp(band) : 0f
      );
    return skip;
  }

  /// <summary>The band of <see cref="HeatGlow"/> the piece in work is drawn at, a falling one held; 0 when none
  /// is in work or it is below the glow.</summary>
  internal int PieceHeat {
    get {
      if (_blank == null || Api == null)
        return 0;
      // GetTemperature allocates on every call: asked again only when something it reads has changed.
      var from = (
        _blank,
        (_blank.Attributes["temperature"] as ITreeAttribute)?.GetFloat(
          "temperature"
        ),
        (long)(Api.World.Calendar.TotalHours * CoolingStepsPerHour)
      );
      if (from != _tempFrom) {
        _tempFrom = from;
        _temp = _blank.Collectible.GetTemperature(Api.World, _blank);
      }
      return HeatGlow.Band(_temp, _drawnHeat);
    }
  }

  // The game cools a stack in steps of 1/150 hour.
  private const double CoolingStepsPerHour = 150.0;

  // What the piece's temperature was last read from, and what it read, C.
  private (ItemStack?, float?, long) _tempFrom;
  private float _temp;

  // The band of the piece as last drawn.
  private int _drawnHeat;

  // The shape's roots that hold the piece in work: all their faces take the texture code "piece".
  private static readonly string[] PieceElements =
  [
    "PieceInWork",
    "PieceSquare",
  ];

  private void Redraw() {
    _drawnHeat = PieceHeat;
    _motion.Refresh();
  }

  // Null, the block's own textures, while the piece is not hot: the rest of the machine keeps its own either way.
  private MotionTextures? PieceTextures() {
    int band = PieceHeat;
    if (band == 0 || Api is not ICoreClientAPI capi)
      return null;
    Block block = Block;
    return new MotionTextures(
      $"iiex-piece-{band}",
      () => {
        ITexPositionSource own = capi.Tesselator.GetTextureSource(block);
        return new PieceTextureSource(
          own,
          new HeatedTextures(capi, block, band, own)
        );
      }
    );
  }

  /// <summary>The glow of the drawn part at <paramref name="path"/>: the vertex glow of the drawn band on the parts
  /// that hold the piece in work, null for every other part and while the piece is not hot.</summary>
  /// <param name="path">The part's element path from the shape's root.</param>
  internal MotionGlow? PieceGlow(string path) {
    if (_drawnHeat == 0)
      return null;
    foreach (string root in PieceElements)
      if (
        path.StartsWith(root, StringComparison.Ordinal)
        && (path.Length == root.Length || path[root.Length] == '/')
      )
        return new MotionGlow(HeatGlow.Vertex(HeatGlow.BandTemp(_drawnHeat)));
    return null;
  }

  // The block's textures heated to band.
  private sealed class HeatedTextures(
    ICoreClientAPI capi,
    Block block,
    int band,
    ITexPositionSource cold
  ) : ITexPositionSource {
    public Size2i AtlasSize => cold.AtlasSize;

    public TextureAtlasPosition this[string textureCode] =>
      block.Textures is { } textures
      && textures.TryGetValue(textureCode, out CompositeTexture? texture)
      && HeatTextures.TextureAt(capi, texture.Base, band) is { } hot
        ? hot
        : cold[textureCode];
  }

  /// <summary>The element set the bench draws: the block's own selective elements, or the construction's
  /// stage when it has one, with <see cref="ShownGroups"/> added.</summary>
  internal string[]? ComposeBin(string[]? built) {
    built ??= Block?.Shape?.SelectiveElements;
    return built == null ? null : [.. built, .. ShownGroups];
  }

  #endregion

  #region Tooling

  /// <summary>Fits <paramref name="die"/>, handing back the previous one through <paramref name="previous"/>; refused
  /// mid-stroke and for a die <see cref="TakesDie"/> turns down. Null takes the fitted die out.</summary>
  public bool TryFitDie(ItemStack? die, out ItemStack? previous) {
    previous = null;
    if (!IsConstructed || IsStroking)
      return false;
    if (die != null && !TakesDie(die))
      return false;

    previous = _die;
    if (previous?.Collectible != die?.Collectible)
      DropRemainder();
    _die = die;
    MarkDirty(true);
    return true;
  }

  #endregion

  /// <summary>How far above the floor of its working cell the bench's drops spawn, in blocks.</summary>
  public const float DropHeight = 0.6f;

  /// <summary>The middle of the cell the bench is worked at, at <see cref="DropHeight"/> or on top of what stands
  /// there.</summary>
  protected override Vec3d DropAt =>
    (Block as BlockFastenerBench)?.FaceCell(Pos) is { } face
      ? Api.World.BlockAccessor.OnTop(
        new Vec3d(face.X + 0.5, face.Y + DropHeight, face.Z + 0.5)
      )
      : base.DropAt;

  #region Network

  /// <inheritdoc/>
  protected override BlockPos RunPos =>
    (Block as BlockFastenerBench)?.PortCell(Pos) ?? Pos;

  /// <summary>What the bench draws off the run (N*m): the die's cut energy over the cut's arc of the stroke, the
  /// whole stroke for the bolt cutter's thread, nothing while idle or when the die carries no cut.</summary>
  public override float LoadTorque(float speed) {
    if (
      !IsStroking
      || !Held
      || JobFor(_blank) is not { } job
      || CutFor() is not { } cut
    )
      return 0f;
    float arc = cut.ArcRad(StrokeRad);
    float torque = StrokeCut.Torque(
      cut.EnergyJ(
        cut.Kind == BenchCut.CutKind
          ? IiexValues.BenchNailHotStrength
          : IiexValues.BenchHotStrength,
        IiexValues.BenchHotFlowStress,
        HeatFactor(cut),
        job.Strokes
      ),
      arc
    );
    return cut.Kind == BenchCut.ThreadKind
      ? torque
      : torque * CutShareNow(speed, arc);
  }

  /// <summary>What a stroke does to the piece in the press, or to the fitted die's first stock while the press is
  /// empty; null with no die or a job that names no cut.</summary>
  public BenchCut? CutFor() =>
    (JobFor(_blank) ?? DieJobs.FirstOrDefault())?.Cut;

  // A thread is cut cold whatever the blank's heat; a cut or an upset follows the piece's heat on the mill's ramp.
  private float HeatFactor(BenchCut cut) {
    if (cut.Kind == BenchCut.ThreadKind)
      return IiexValues.RollingColdStressMultiplier;
    float tempC =
      _blank != null && Api != null
        ? _blank.Collectible.GetTemperature(Api.World, _blank)
        : 0f;
    return RollingPass.FlowStress(
      tempC,
      IiexValues.RollingTempC,
      IiexValues.RollingColdStressMultiplier,
      IiexValues.RollingColdSpanC
    );
  }

  // Whether the belt on the bench's run slips with the load the piece would put on it at heading heat: a cold piece
  // is named only when the belt would carry it hot.
  [Persist("benchBeltSlips")]
  private bool _beltSlips;

  /// <summary>Whether the run's belt slips, as the stalled bench names it; read on the server each stroke tick.</summary>
  public bool BeltSlips => _beltSlips;

  /// <inheritdoc/>
  protected override void WatchRun() {
    bool slips = _blank != null && IsStroking && RunBeltSlips();
    if (slips == _beltSlips)
      return;
    _beltSlips = slips;
    MarkDirty();
  }

  private bool RunBeltSlips() {
    float scale =
      PieceIsCold && CutFor() is { } cut ? 1f / HeatFactor(cut) : 1f;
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

  // The line a stalled stroke shows: the slipping belt, else the piece's cold, else `plain`.
  private string StalledLine(string plain) =>
    _beltSlips ? IiexLang.StrokeHeldBelt
    : PieceIsCold ? IiexLang.StrokeHeldCold
    : plain;

  // Whether the piece under the press is colder than the cut's heading heat, so its stroke costs more than the run
  // gives.
  private bool PieceIsCold =>
    CutFor() is { Kind: not BenchCut.ThreadKind } cut && HeatFactor(cut) > 1f;

  /// <summary>Rotational inertia (kg*m^2) of the nail machine's drawn wheel; the other benches carry none.</summary>
  public float Inertia =>
    IsConstructed && MachineKey == BlockFastenerBench.NailCutter
      ? IiexValues.NailWheelInertia
      : 0f;

  /// <inheritdoc/>
  public override float StandingNm =>
    IsConstructed ? IiexValues.BenchStandingNm : 0f;

  #endregion

  #region Block info

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    AppendStatus(dsc);
  }

  /// <summary>Appends the bench's own lines to <paramref name="dsc"/>: the die, what it takes while nothing is in the
  /// press, the piece in work and its stroke, a waiting or stalled run, the bin and the pieces counted toward its next pile.</summary>
  public void AppendStatus(StringBuilder dsc) {
    if (IsConstructed) {
      dsc.AppendLine(
        HoldsDie
          ? Lang.Get(BenchLines.Fitted(MachineKey), _die!.GetName())
          : Lang.Get(BenchLines.None(MachineKey))
      );
      if (HoldsDie && _blank == null)
        dsc.AppendLine(TakesLine());
    }
    if (_blank != null) {
      dsc.AppendLine(Lang.Get(IiexLang.BenchInWork, _blank.GetName()));
      if (IsWaitingForPieces)
        dsc.AppendLine(
          Lang.Get(
            IiexLang.BenchShort,
            _blank.StackSize,
            JobFor(_blank)!.InputCount
          )
        );
      else if (!Held)
        dsc.AppendLine(Lang.Get(IiexLang.BenchUnheld));
      else if (Speed > 0f)
        dsc.AppendLine(
          Lang.Get(IiexLang.BenchStroking, SecondsLeft.ToString("0.0"))
        );
      else if (HandWorked)
        dsc.AppendLine(Lang.Get(StalledLine(IiexLang.BenchHeldStalled)));
      else if (!StrokeBegun)
        dsc.AppendLine(Lang.Get(IiexLang.BenchWaiting));
      else
        dsc.AppendLine(Lang.Get(StalledLine(IiexLang.StrokeHeld)));
    }
    if (_tray != null)
      dsc.AppendLine(
        Lang.Get(
          BinIsFull ? IiexLang.BenchBinfull : IiexLang.BenchBin,
          _tray.StackSize,
          _tray.GetName()
        )
      );
    if (_binDropped > 0)
      dsc.AppendLine(Lang.Get(IiexLang.BenchBindropped, _binDropped));
    if (
      _binPieces > 0
      && DieJobs.FirstOrDefault(j => j.Output == _binProduct) is { } job
      && job.Job.Show.Help is { } toward
    )
      dsc.AppendLine(Lang.Get(toward, _binPieces, PilePieces(job)));
  }

  /// <summary>What the fitted die takes, one entry per input, led by the pieces a job needs when that is more than
  /// one; empty with no die or a die for another machine.</summary>
  public string[] InputNames() =>
    [
      .. InputStacks()
        .Select(stack =>
          stack.StackSize > 1
            ? Lang.Get(
              IiexLang.BenchTakesCount,
              stack.StackSize,
              stack.GetName()
            )
            : stack.GetName()
        ),
    ];

  private string TakesLine() =>
    DieJobs.Count == 0
      ? Lang.Get(IiexLang.BenchTakesNothing)
      : Lang.Get(IiexLang.BenchTakes, string.Join(", ", InputNames()));

  // Whether the stroke in hand has moved at all; a piece taken at rest waits at its full stroke.
  private bool StrokeBegun => _strokesDone > 0 || StrokeMoved;

  #endregion

  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    // The die and any blank mid-stroke come back, not destroyed with the machine.
    Eject(_die);
    if (_blank != null)
      CarryProgress(_blank);
    Eject(_blank);
    Eject(_tray);
    _die = null;
    _blank = null;
    _tray = null;
    _binPieces = 0;
    _binProduct = null;
    _binDropped = 0;
    base.OnBlockBroken(byPlayer);
  }
}
