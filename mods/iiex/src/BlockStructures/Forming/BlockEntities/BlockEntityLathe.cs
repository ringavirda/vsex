using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Forming.BlockEntities;

/// <summary>
/// Block entity of the lathe: a held-feed machine tool that cuts while a player holds the turret or the tailstock
/// handwheel, driven by the node on the drive cell and drawn by its <see cref="BEBehaviorMotion"/>.
/// </summary>
[BlockEntityRegister]
public class BlockEntityLathe : BlockEntityMachineTool, IRenderer, IMotionSource {
  // Names of the chip heap's elements in the lathe shape, fullest last; the heap of step n is the first n of them.
  private static readonly string[] ChipPiles =
  [
    "ChipPile1",
    "ChipPile2",
    "ChipPile3",
  ];

  private readonly BEBehaviorTurningParts _turning;
  private string? _drawnKey;
  private (string? Clip, float Frame) _drawnAt;
  private string? _active;
  private string _wanted = LathePose.Idle;
  private float _frame;
  private float _target;
  private float _cycleFrame;
  private string? _syncedShown;
  private float _syncedFrame;
  private Dictionary<string, float>? _windInRates;
  private bool _rateWarned;
  private string? _setFor;
  private bool _far;
  private bool _farKnown;
  private readonly FeedCarry _carry = new();

  /// <summary>True once the player has paid the last construction stage; a lathe short of it takes no piece, cutter
  /// or hold.</summary>
  public bool IsConstructed => StructureStanding.Of(this).IsBuilt;

  protected override bool IsBuilt => IsConstructed;

  public double RenderOrder => 0.0;

  public int RenderRange => 24;

  /// <summary>The drive cell, <c>(1, 0, 0)</c> of the drawn hand's footprint and <c>(-1, 0, 0)</c> of the mirrored
  /// one's, turned into the placed orientation.</summary>
  protected override BlockPos DriveCell =>
    ExOrientation.GlobalPos(
      Pos,
      (Block as BlockLathe)?.DriveOffsetX ?? 1,
      0,
      0,
      (Block as BlockLathe)?.StructureAngle ?? 0
    );

  /// <summary>The clips the lathe shows now; reads synced state only.</summary>
  internal LathePose CurrentPose => LathePose.Of(WantedClip);

  /// <summary>The pose key the tailstock is set for, null when it is home.</summary>
  internal string? SetFor {
    get => _setFor;
    set => _setFor = value;
  }

  /// <summary>The carry of the synced progress between syncs.</summary>
  internal FeedCarry Carry => _carry;

  /// <summary>True when the turret rests at the far end, so the next pass runs back toward the headstock.</summary>
  internal bool Far => _far;

  private string? WantedClip =>
    MountClip?.Clip ?? (_setFor is { } key ? PoseClip(key) : null);

  // The frame the turret and tailstock aim at: home 0, the pass frame of a mounted input, the pass's start end otherwise.
  private float Target() =>
    _setFor is null ? 0f
    : MountedInput ? LathePose.PassFrame((float)Progress, _far)
    : _far ? LathePose.FeedLastFrame
    : LathePose.WindInFrames;

  private bool MountedInput => TakenAsInput(Inventory[WorkSlot].Itemstack);

  // True while the shown clip is the wanted one or a twin of it, so the turret follows the cut or its start end.
  private bool OnTrack =>
    _active is { } shown && (shown == _wanted || Twins(shown, _wanted));

  // True while the shown clip stands where a twin takes its place with no turret move.
  private bool AtSwapFrame =>
    _frame <= LathePose.WindInFrames || _frame == LathePose.FeedLastFrame;

  // The server's boxes take a due twin as soon as the piece or fixture changes, ahead of the next cut tick.
  private string Standing(string shown) =>
    !OnClient
    && WantedClip is { } wanted
    && wanted != shown
    && AtSwapFrame
    && Twins(shown, wanted)
      ? wanted
      : shown;

  // True while the mounted input is wound in: the frame follows the pass, not a glide.
  private bool InPass => MountedInput && WoundIn;

  private static readonly MotionState Rest = new([]);

  /// <summary>Where the turret's and tailstock's boxes stand: the drawn frame on a client; on a server the pass frame
  /// once an input is wound in, else the shown clip or the wanted twin the next cut tick swaps to; no clips while idle
  /// shows. Before a client's first clip, the wanted clip at the synced pass frame, none with the tailstock home and
  /// nothing mounted. Never null, so box lookups do not ask <see cref="DrawnMotion"/>.</summary>
  public MotionState? Motion =>
    _active switch {
      null => WantedClip is { } wanted && wanted != LathePose.Idle
        ? MotionState.At(wanted, Target())
        : Rest,
      LathePose.Idle => Rest,
      { } shown => MotionState.At(
        Standing(shown),
        !OnClient && InPass
          ? LathePose.PassFrame((float)Progress, _far)
          : _frame
      ),
    };

  /// <summary>The pose one server tick before <see cref="Motion"/>: the shown clip at the frame the last cut tick
  /// left it, no clips while idle shows. On the client the drawn pose, so it sweeps nothing.</summary>
  public MotionState? PreviousMotion =>
    OnClient ? Motion
    : _active is { } shown && shown != LathePose.Idle
      ? MotionState.At(shown, _frame)
    : Rest;

  /// <summary>True on a client; a test lathe that plays the client's part overrides it.</summary>
  protected virtual bool OnClient => Api?.Side == EnumAppSide.Client;

  /// <summary>True when the mounted piece's feed clip has wound in, or nothing mounted plays one.</summary>
  internal bool WoundIn =>
    MountClip is not { } mounted
    || (_active == mounted.Clip && _frame >= LathePose.WindInFrames);

  /// <summary>The rest clip that shows now, or null before one has.</summary>
  internal string? ShownClip => _active;

  /// <summary>The frame the rest clip stands at now.</summary>
  internal float Frame => _frame;

  /// <summary>The metal of the fitted cutter, the name of a texture in the lathe shape; null with no tool fitted
  /// (the slot empty or holding no tool), steel for a tool of no known metal.</summary>
  internal string? CutterMetal => CutterTextureSource.MetalOf(FittedTool);

  /// <summary>Puts one of <paramref name="from"/> in the work slot when the tailstock is set for it. A faceplate or chock
  /// piece sets no tailstock: it sets its own key and mounts, and the turret goes home first when the key changed.
  /// Server side.</summary>
  /// <param name="from">The player's slot.</param>
  /// <returns><see cref="LatheRefusal.None"/> once mounted; <see cref="LatheRefusal.Occupied"/> when the work slot is
  /// taken; <see cref="LatheRefusal.NoJob"/> for an empty slot or a piece no job works;
  /// <see cref="LatheRefusal.SetFirst"/> when the tailstock is home or set for another piece. Nothing moves on a
  /// refusal.</returns>
  internal LatheRefusal Mount(ItemSlot from) {
    ItemSlot target = Inventory[WorkSlot];
    if (target.Itemstack is not null)
      return LatheRefusal.Occupied;
    if (PoseKey(from.Itemstack?.Collectible.Code?.ToString()) is not { } key)
      return LatheRefusal.NoJob;
    if (!Same(key, _setFor)) {
      if (!IsCentreOut(key))
        return LatheRefusal.SetFirst;
      _setFor = key;
      _far = false;
      MarkDirty();
    }
    ItemStack one = from.TakeOut(1);
    from.MarkDirty();
    target.Itemstack = one;
    target.MarkDirty();
    return LatheRefusal.None;
  }

  /// <summary>Sets the tailstock for the held piece: it winds to that piece's pose, and the turret runs home first when
  /// it rests at the far end. Nothing is mounted. A faceplate or chock piece sets no pose and is left for
  /// <see cref="Mount"/>. Server side.</summary>
  /// <param name="held">The piece in the player's hand.</param>
  /// <returns><see cref="LatheRefusal.None"/> once set or already set; <see cref="LatheRefusal.Occupied"/> while a
  /// piece is mounted; <see cref="LatheRefusal.NoJob"/> for a piece no job works.</returns>
  internal LatheRefusal SetPose(ItemStack held) {
    if (Inventory[WorkSlot].Itemstack is not null)
      return LatheRefusal.Occupied;
    if (PoseKey(held.Collectible.Code?.ToString()) is not { } key)
      return LatheRefusal.NoJob;
    if (IsCentreOut(key) || Same(key, _setFor))
      return LatheRefusal.None;
    _setFor = key;
    _far = false;
    MarkDirty();
    return LatheRefusal.None;
  }

  /// <summary>True when a click at the tailstock with <paramref name="held"/> mounts it: the tailstock is set for
  /// it, or it is a faceplate or chock piece.</summary>
  internal bool MountsAtTailstock(ItemStack held) =>
    PoseKey(held.Collectible.Code?.ToString()) is { } key
    && (IsCentreOut(key) || Same(key, _setFor));

  /// <summary>Sends the tailstock home: it winds back and idle shows, the turret running home first from the far end.
  /// Server side.</summary>
  /// <returns><see cref="LatheRefusal.Occupied"/> while a piece is mounted, else <see cref="LatheRefusal.None"/>.</returns>
  internal LatheRefusal SendHome() {
    if (Inventory[WorkSlot].Itemstack is not null)
      return LatheRefusal.Occupied;
    if (_setFor is null)
      return LatheRefusal.None;
    _setFor = null;
    _far = false;
    MarkDirty();
    return LatheRefusal.None;
  }

  /// <summary>Takes the piece out of the chuck, a part cut one with its progress on it (<see cref="BlockEntityMachineTool.TakeWork"/>).
  /// The tailstock stays set; a faceplate or chock piece leaves it home. Server side.</summary>
  /// <returns>The piece, or null when the work slot is empty.</returns>
  public ItemStack? TakeFromChuck() {
    string? code = Inventory[WorkSlot].Itemstack?.Collectible.Code?.ToString();
    ItemStack? taken = TakeWork();
    if (taken is not null && PoseKey(code) is { } key && IsCentreOut(key)) {
      _setFor = null;
      _far = false;
      MarkDirty();
    }
    return taken;
  }

  /// <summary>Flips the pass direction once a job's cut ends, except for faceplate and chock work, which always cuts
  /// forward.</summary>
  protected override void OnJobDone(MachiningJob job) {
    if (PoseKey(job.Input) is { } key && IsCentreOut(key))
      return;
    _far = !_far;
    MarkDirty();
  }

  /// <summary>The item code a piece is set by: its own when a lathe job takes it as input, the input of the job that
  /// makes it otherwise.</summary>
  /// <param name="code">The piece's item code.</param>
  /// <returns>The key, or null when no job here takes or makes the piece.</returns>
  internal string? PoseKey(string? code) {
    if (StackOf(code) is not { } stack)
      return null;
    ResolvedJob? job =
      MachineJobs.FirstOrDefault(j => j.Takes(stack))
      ?? MachineJobs.FirstOrDefault(j => j.Makes(stack));
    return job?.Job.Piece.Code;
  }

  private ItemStack? StackOf(string? code) =>
    code is not null && Api?.World.GetItem(new AssetLocation(code)) is { } item
      ? new ItemStack(item)
      : null;

  /// <summary>The clip the tailstock winds out with for a pose key: the first job's clip of that input in the jobs'
  /// order.</summary>
  /// <param name="key">A key from <see cref="PoseKey"/>.</param>
  /// <returns>The clip, or null when no job of that input names one.</returns>
  internal string? PoseClip(string? key) =>
    MachineJobs
      .FirstOrDefault(j =>
        Same(j.Job.Piece.Code, key) && j.Job.Show.Clip is not null
      )
      ?.Job.Show.Clip;

  private static bool Same(string? a, string? b) =>
    a is not null
    && string.Equals(a, b, System.StringComparison.OrdinalIgnoreCase);

  private bool Twins(string? a, string? b) =>
    a is not null
    && b is not null
    && MachineJobs.Any(x =>
      x.Job.Show.Clip == a
      && MachineJobs.Any(y =>
        y.Job.Show.Clip == b && Same(y.Job.Piece.Code, x.Job.Piece.Code)
      )
    );

  /// <summary>Takes every chip off the bed. Server side.</summary>
  /// <returns>The chips, or null when none lie there.</returns>
  public ItemStack? TakeChips() => Empty(ChipsSlot);

  /// <summary>True while chips lie on the bed.</summary>
  public bool HasChips => Inventory[ChipsSlot].Itemstack is not null;

  private ItemStack? Empty(int index) {
    ItemSlot slot = Inventory[index];
    if (slot.Itemstack is not { } stack)
      return null;
    slot.Itemstack = null;
    slot.MarkDirty();
    return stack;
  }

  /// <summary>Fits <paramref name="tool"/> in the tool slot. Server side.</summary>
  /// <param name="tool">The cutter, one item.</param>
  /// <param name="previous">The cutter it replaced, or null.</param>
  public void FitCutter(ItemStack? tool, out ItemStack? previous) {
    previous = Inventory[ToolSlot].Itemstack;
    Inventory[ToolSlot].Itemstack = tool;
    Inventory[ToolSlot].MarkDirty();
  }

  /// <summary>Adds the mounted piece and the chips lying on the bed to the block info, below the cut's own line; the
  /// line for chips that stop the cut names the bed.</summary>
  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    var stock = new StringBuilder();
    base.GetBlockInfo(forPlayer, stock);
    dsc.Append(
      stock.Replace(
        Lang.Get("exlib:machine-tool-info-chips"),
        Lang.Get("iiex:lathe-info-bedfull")
      )
    );
    if (
      Inventory[WorkSlot].Itemstack is { } piece
      && InfoLine()?.Contains(piece.GetName()) != true
    )
      dsc.AppendLine(Lang.Get("iiex:lathe-info-work", piece.GetName()));
    if (Inventory[ChipsSlot].Itemstack is { } chips)
      dsc.AppendLine(
        Lang.Get("iiex:lathe-info-chips", chips.GetName(), chips.StackSize)
      );
  }

  protected override void DeclareState(ExBlockState state) {
    base.DeclareState(state);
    state
      .String("latheShown", () => _active, v => _syncedShown = v)
      .Float("latheFrame", () => _frame, v => _syncedFrame = v)
      .String("latheSetFor", () => _setFor, v => _setFor = v)
      .Tree(
        "latheFar",
        t => t.SetBool("latheFar", _far),
        (t, _) => {
          _farKnown = t.HasAttribute("latheFar");
          _far = t.GetBool("latheFar");
        }
      );
  }

  public BlockEntityLathe() {
    _turning = new BEBehaviorTurningParts(this);
    _turning.UseParts([]);
    Behaviors.Add(_turning);
    Behaviors.Add(new BEBehaviorMotion(this));
  }

  private BEBehaviorMotion Layer => GetBehavior<BEBehaviorMotion>()!;

  protected override bool PieceByMotion => true;

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (api.Side == EnumAppSide.Server) {
      _active = _syncedShown ?? LathePose.Idle;
      _frame = _syncedFrame;
      string? mounted = Inventory[WorkSlot]
        .Itemstack?.Collectible.Code?.ToString();
      _setFor ??= PoseKey(mounted);
      if (
        !_farKnown
        && mounted is not null
        && !TakenAsInput(Inventory[WorkSlot].Itemstack)
        && PoseKey(mounted) is { } key
        && !IsCentreOut(key)
      )
        _far = true;
    }
    if (this.IsOverAir())
      return;
    BEBehaviorMotion motion = Layer;
    motion.Drive(
      new MotionSetup {
        State = DrawnMotion,
        Compose = Drawn,
        Hidden = HiddenElements,
        Attachments = PieceAttachments,
        Textures = CutterTextures,
      }
    );
    motion.WarmStages();
    if (api.Side == EnumAppSide.Client)
      Apply();
    _drawnKey = DrawKey;
    (api as ICoreClientAPI)?.Event.RegisterRenderer(
      this,
      EnumRenderStage.Before,
      "lathe-pose"
    );
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    // A paste reads the tree into a lathe already initialised.
    if (Api is { Side: EnumAppSide.Server }) {
      _active = _syncedShown ?? LathePose.Idle;
      _frame = _syncedFrame;
    }
    if (OnClient) {
      _carry.Synced((float)Progress, ProgressRate);
    }
    if (Api is not { Side: EnumAppSide.Client })
      return;
    Apply();
    Redraw();
  }

  private string DrawKey =>
    $"{string.Join(',', HiddenElements())}|{PieceKey}|{CutterMetal}";

  private void Redraw() {
    if (DrawKey == _drawnKey)
      return;
    _drawnKey = DrawKey;
    Layer.Refresh();
  }

  /// <summary>The step of the chip heap drawn on the bed: 0 with no chips, then 1 to 3 as the count passes a third and
  /// two thirds of the chips' stack size.</summary>
  internal int PileStep =>
    Inventory[ChipsSlot].Itemstack is { } chips
      ? PileStepOf(chips.StackSize, chips.Collectible.MaxStackSize)
      : 0;

  /// <summary>The heap step of <paramref name="count"/> chips against a stack of <paramref name="maxStack"/>.</summary>
  /// <returns>0 for no chips, 1 up to a third of the stack, 2 up to two thirds, 3 above.</returns>
  internal static int PileStepOf(int count, int maxStack) =>
    count <= 0 ? 0
    : count * 3 <= maxStack ? 1
    : count * 3 <= maxStack * 2 ? 2
    : 3;

  /// <summary>The tool the box shows now: by the shown clip's frame, or by the synced clip and frame before the client has
  /// shown one.</summary>
  internal string ToolShown =>
    _active is null
      ? LatheTools.Shown(ToolingOf(_syncedShown), _syncedFrame)
      : LatheTools.Shown(ToolingOf(_active), _frame);

  private JobTooling[]? ToolingOf(string? clip) =>
    clip is null
      ? null
      : MachineJobs
        .FirstOrDefault(j => j.Job.Show.Clip == clip)
        ?.Job.Show.Tooling;

  private bool CentreOut =>
    IsCentreOutSeat(SeatOf(Inventory[WorkSlot].Itemstack));

  // A piece mounted at the spindle's end, as a faceplate or a chock, leaves the live centre out and sets no tailstock.
  private bool IsCentreOut(string? key) =>
    IsCentreOutSeat(
      MachineJobs
        .FirstOrDefault(j => Same(j.Job.Piece.Code, key))
        ?.Job.Show.Seat
    );

  private bool IsCentreOutSeat(string? seat) =>
    SeatNamed(seat) is { Centres: false };

  // Whether a job holds the mounted piece's seat in a carrier.
  private bool Carried =>
    SeatOf(Inventory[WorkSlot].Itemstack) is { } seat
    && MachineJobs.Any(j =>
      Same(j.Job.Show.Seat, seat) && j.Job.Show.Carrier is not null
    );

  private IEnumerable<string> HiddenTools() {
    IEnumerable<string> tools = LatheTools.Except(
      CutterMetal is null ? null : ToolShown
    );
    if (!CentreOut)
      return tools;
    tools = tools.Concat(LatheTools.LiveCentre);
    return Carried ? tools.Concat(LatheTools.Dogs) : tools;
  }

  /// <summary>The shape elements left undrawn: every tool but the one shown, all of them without a cutter, the live
  /// centre on a faceplate or chock mount, the faceplate's dogs on a mount with a carrier, and the heaps above
  /// the current step.</summary>
  internal string[] HiddenElements() {
    var hidden = new List<string>(HiddenTools());
    hidden.AddRange(ChipPiles.Skip(PileStep));
    return [.. hidden];
  }

  /// <summary>The elements tesselated: the built stages' groups and the three chip heaps, which no stage
  /// adds; <see cref="HiddenElements"/> cuts the heaps above the current step.</summary>
  /// <param name="built">The construction's selective list, or null for the whole shape.</param>
  /// <returns>Null when <paramref name="built"/> is null; otherwise the list with each heap's group.</returns>
  internal static string[]? Drawn(string[]? built) =>
    built is null ? null : [.. built, .. ChipPiles.Select(p => p + "/*")];

  private MotionTextures? CutterTextures() =>
    CutterMetal is { } metal && Api is ICoreClientAPI capi
      ? new MotionTextures(
        "lathe-cutter|" + metal,
        () =>
          new CutterTextureSource(
            capi.Tesselator.GetTextureSource(Block),
            metal
          )
      )
      : null;

  private void Apply() {
    Retarget(CurrentPose);
    if (Due() is { } next)
      Shown(next);
  }

  // What DrawnMotion answers, filled in place so a frame allocates nothing: main thread, read before the next call.
  private readonly MotionClip[] _train = new MotionClip[1];
  private readonly MotionClip[] _feed = new MotionClip[2];
  private MotionState? _training;
  private MotionState? _feeding;

  private MotionState DrawnMotion() {
    var cycle = new MotionClip(LathePose.Cycle, _cycleFrame);
    if (_active is not { } shown) {
      _train[0] = cycle;
      return _training ??= new MotionState(_train);
    }
    _feed[0] = cycle;
    _feed[1] = new MotionClip(shown, _frame);
    return _feeding ??= new MotionState(_feed);
  }

  /// <summary>Points the rest clip at the state's pose: the feed clip goes to the target frame, or back to frame 0
  /// when the state wants another clip.</summary>
  /// <param name="pose">The pose of the synced state.</param>
  internal void Retarget(LathePose pose) {
    _wanted = pose.Rest;
    _target = Target();
  }

  /// <summary>The clip to start now: the wanted one when none shows, when idle shows, when the shown feed clip has
  /// run back to frame 0, or when it is a twin of the wanted one and stands at the start or the far end; otherwise
  /// null.</summary>
  internal string? Due() =>
    _wanted != _active
    && (
      _active is null
      || _active == LathePose.Idle
      || _frame <= 0f
      || (AtSwapFrame && Twins(_active, _wanted))
    )
      ? _wanted
      : null;

  /// <summary>Records <paramref name="clip"/> as shown, at the saved frame when it is the clip the state saved and
  /// none showed before, at the target frame when none showed before, at the same frame when it takes the place of
  /// a twin, and at frame 0 after another clip.</summary>
  /// <param name="clip">The clip <see cref="Due"/> gave.</param>
  internal void Shown(string clip) {
    _frame =
      _active is null && clip != LathePose.Idle
        ? clip == _syncedShown
          ? _syncedFrame
          : _target
        : Twins(_active, clip)
          ? _frame
          : 0f;
    _active = clip;
  }

  /// <summary>Winds the shown clip and runs the turret on the server, as <see cref="Advance"/> does for the drawing:
  /// the frame follows the pass once an input is wound in, and glides otherwise. The cut credits only once the
  /// mounted piece's clip has wound in.</summary>
  /// <param name="dt">Seconds since the last cut tick.</param>
  /// <returns>False while the mounted piece's feed clip is still winding in.</returns>
  protected override bool BeforeCut(float dt) {
    Apply();
    _frame = InPass
      ? LathePose.PassFrame((float)Progress, _far)
      : LathePose.Glide(
        _frame,
        OnTrack ? _target : 0f,
        dt,
        _active is { } rest && rest != LathePose.Idle
          ? WindInRateOf(rest)
          : LathePose.WindInFrames / LathePose.MinWindInSeconds
      );
    return WoundIn;
  }

  private float WindInRateOf(string clip) {
    _windInRates ??= [];
    if (_windInRates.TryGetValue(clip, out float known))
      return known;
    Shape? shape = Api is null
      ? null
      : Shape.TryGet(
        Api,
        Block
          .Shape.Base.Clone()
          .WithPathPrefixOnce("shapes/")
          .WithPathAppendixOnce(".json")
      );
    float rate;
    if (shape?.Animations?.FirstOrDefault(a => a.Code == clip) is { } found)
      rate = LathePose.WindInRate(found);
    else {
      if (!_rateWarned)
        Api?.Logger.Warning(
          "[iiex] Lathe shape or clip '{0}' not found; the wind-in runs at {1} frames a second.",
          clip,
          LathePose.WindInFrames / LathePose.MinWindInSeconds
        );
      _rateWarned = true;
      rate = LathePose.WindInFrames / LathePose.MinWindInSeconds;
    }
    return _windInRates[clip] = rate;
  }

  /// <summary>Moves the rest clip's frame for <paramref name="dt"/> seconds. Inside a pass the frame follows the progress
  /// the last syncs reported at their rate, never running back and never more than
  /// <see cref="FeedCarry.DrawAheadSeconds"/> ahead of the last sync; elsewhere it glides to the target.</summary>
  /// <param name="dt">Seconds elapsed, 0 or more.</param>
  internal void Advance(float dt) {
    _carry.Tick(dt);
    if (_active is not { } rest || rest == LathePose.Idle)
      return;
    if (InPass) {
      _frame = LathePose.PassFrame(_carry.Advance(), _far);
    } else {
      _carry.Reset();
      _frame = LathePose.Glide(
        _frame,
        OnTrack ? _target : 0f,
        dt,
        WindInRateOf(rest)
      );
    }
  }

  private long _cutSoundMs;

  public void OnRenderFrame(float dt, EnumRenderStage stage) {
    CutSounds.Play(this, ref _cutSoundMs);
    Advance(ClientFrame.Dt(Api, dt));
    if (Due() is { } next)
      Shown(next);
    StepTrain(_turning.NodeAngleRad(0));
    // The tool shown changes with the clip and frame alone between syncs.
    if ((_active, _frame) != _drawnAt) {
      _drawnAt = (_active, _frame);
      Redraw();
    }
  }

  /// <summary>Sets <see cref="LathePose.Cycle"/> to the drive node's absolute angle; holds it while the drive shaft is
  /// not drawn.</summary>
  /// <param name="nodeAngleRad">The drive node's signed, unwrapped angle, radians.</param>
  internal void StepTrain(double nodeAngleRad) {
    if (
      GetBehavior<ExRightClickConstructable>()?.shape.SelectiveElements
        is { } built
      && !Array.Exists(built, e => e.StartsWith("GearGroup"))
    )
      return;
    _cycleFrame = LathePose.TrainFrame(
      nodeAngleRad,
      LathePose.TrainSign(Block.Shape.rotateY)
    );
  }

  /// <summary>The faceplate's turn: the train's frame, which turns the opposite way about the block's +x.</summary>
  protected override float? SpindleAngleRad =>
    GameMath.Mod(
      -_cycleFrame * GameMath.TWOPI / LathePose.CycleFrames,
      GameMath.TWOPI
    );

  public void Dispose() { }

  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    Layer.Refresh();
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
}

/// <summary>Why the lathe refuses to mount a piece, set the tailstock or send it home.</summary>
internal enum LatheRefusal {
  /// <summary>Done.</summary>
  None,

  /// <summary>A piece is already mounted.</summary>
  Occupied,

  /// <summary>The tailstock is home or set for another piece.</summary>
  SetFirst,

  /// <summary>No job here works the piece.</summary>
  NoJob,
}
