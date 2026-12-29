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
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Forming.BlockEntities;

/// <summary>
/// Block entity of the shaper: a self-fed machine tool whose ram strokes while the shaft at the lip turns and whose cut
/// runs from the mounting of a piece, with a cutter fitted, until the piece is done and waits for a hand.
/// </summary>
[BlockEntityRegister]
public class BlockEntityShaper
  : BlockEntityHeldTool,
    IControlStates,
    IMotionSource {
  /// <summary>The clip of the open west cover.</summary>
  public const string CoverClipCode = "coveropen";

  /// <summary>The clip that swings the west cover shut from its open pose, played once on shutting.</summary>
  public const string CoverShutClipCode = "coverclosed";

  /// <summary>The stroke without the clapper's swing, framed by the drive while nothing is mounted.</summary>
  public const string EmptyCycleCode = "cycle-empty";

  // The 20 frames of a cover clip at the game's 30 frames a second.
  private const float SwingSeconds = 20f / 30f;

  // The machine's cut tick, s: how far back PreviousMotion stands on the server.
  private const float SweepSeconds = 0.25f;

  private bool _coverOpen;
  private bool _finished;

  /// <summary>The drive cell: the body cell one north of the principal.</summary>
  protected override (int X, int Y, int Z) DriveOffset => (0, 0, -1);

  /// <summary>The shape element of the cutter, drawn while a cutter is fitted and the job is not a keyseat.</summary>
  public const string CutterStock = "CutterStock";

  /// <summary>The shape element of the table that stands under a piece laid on it, left out by a seat that hides it.</summary>
  public const string Table = "Table";

  /// <summary>The shape element of the table stood beside the arbor, drawn only while the taken seat hides the standing
  /// one.</summary>
  public const string TableAside = "TableAside";

  /// <summary>The shape element of the keyseating bar, drawn with a keyseat job.</summary>
  public const string KeyBar = "KeyBar";

  /// <summary>True while the west cover stands open.</summary>
  public bool CoverOpen => _coverOpen;

  /// <summary>The clip that holds the cover open, null while it is shut.</summary>
  public string? CoverClip => _coverOpen ? CoverClipCode : null;

  /// <summary>The state of the west cover's door control.</summary>
  /// <returns>Null for any other id.</returns>
  public ControlState? StateOf(string controlId) =>
    controlId != BlockShaper.CoverControl ? null
    : _coverOpen ? ControlState.Open
    : ControlState.Shown;

  /// <summary>Opens the cover when shut and shuts it when open, and sends the state. Server side.</summary>
  public void ToggleCover() {
    _coverOpen = !_coverOpen;
    MarkDirty();
  }

  /// <summary>The cutter's element.</summary>
  protected override string[] ToolElements => FittedElements;

  /// <summary>The cutter's elements, drawn once one is fitted.</summary>
  internal static readonly string[] FittedElements = [CutterStock];

  /// <summary>The elements the job leaves out: the keyseating bar's away from a job it tools and the cutter's on one,
  /// and the table stood aside unless the seat hides the standing table.</summary>
  protected override string[] JobHiddenElements {
    get {
      bool keyseat =
        ShowOf(MountClip?.Clip)?.Tooling?.Any(t => t.Tool == KeyBar) == true;
      return
      [
        keyseat ? CutterStock : KeyBar,
        .. SeatHiddenElements.Contains(Table) ? [] : new[] { TableAside },
      ];
    }
  }

  // Indexed: asked every frame, and a query or an enumerator would allocate.
  private JobShow? ShowOf(string? clip) {
    for (int i = 0; clip is not null && i < MachineJobs.Count; i++)
      if (MachineJobs[i].Job.Show.Clip == clip)
        return MachineJobs[i].Job.Show;
    return null;
  }

  /// <summary>The clip framed by the drive's angle: the arbor stroke on a gear job, <see cref="EmptyCycleCode"/> with
  /// nothing mounted, <c>cycle</c> otherwise.</summary>
  internal string TurningClip =>
    ShowOf(MountClip?.Clip)?.Stroke is { } stroke ? stroke
    : Inventory[WorkSlot].Itemstack is null ? EmptyCycleCode
    : HeldToolPose.Cycle;

  /// <summary>Frames of the stroke clips the drive's turn plays: they key the input shaft 12 degrees a frame, so the
  /// ram strokes once in two turns of the line.</summary>
  internal const float CycleFramesPerTurn = 30f;

  /// <summary>The frame of <see cref="TurningClip"/> at a drive angle.</summary>
  /// <param name="runAngleRad">The drive's angle in radians.</param>
  /// <param name="frames">Frames in the clip, 1 or more.</param>
  internal float TurningFrame(double runAngleRad, int frames) =>
    DrivePose.Frame(
      runAngleRad,
      StrokeSense,
      DriveClip.ByFramesPerTurn(frames, CycleFramesPerTurn)
    );

  /// <summary>The sense the stroke clips play for the placed facing.</summary>
  protected override int StrokeSense =>
    HeldToolPose.SideSign(
      (Block as BlockFilledMegastructure)?.StructureAngle ?? 0,
      EnumAxis.X
    );

  /// <summary>The pose of the ram and the cutter: <see cref="TurningClip"/> at the drive's angle under the mounted
  /// job's clip at the cut's progress; no clips while unbuilt. A client answers the pose it draws. Never null, so box
  /// lookups do not ask <see cref="DrawnMotion"/>.</summary>
  public MotionState? Motion =>
    Posed(OnClient ? DriveAngleRad : ReadDrive().DrawnAngleRad);

  /// <summary>The pose one cut tick of the drive before <see cref="Motion"/>. On a client the drawn pose, so it
  /// sweeps nothing.</summary>
  public MotionState? PreviousMotion {
    get {
      if (OnClient)
        return Motion;
      MpRunReading drive = ReadDrive();
      return Posed(drive.DrawnAngleRad - drive.DrawnSpeedRadS * SweepSeconds);
    }
  }

  private static readonly MotionState Rest = new([]);

  private MotionState Posed(double angle) {
    if (!IsConstructed)
      return Rest;
    string turning = TurningClip;
    string rest = MountClip?.Clip ?? HeldToolPose.Idle;
    float fraction = OnClient ? DrawnFraction : MountClip?.Fraction ?? 0f;
    return new MotionState([
      new MotionClip(turning, TurningFrame(angle, ClipFrames(turning))),
      new MotionClip(rest, HeldToolPose.JobFrame(fraction, ClipFrames(rest))),
    ]);
  }

  /// <summary>One tooth's turn of the arbor for each stroke done on a gear job, taken as the drawn ram comes back; 0
  /// on any other.</summary>
  protected override float? SpindleAngleRad =>
    StrokeJob?.Strokes is int strokes
      ? (float)(
        StrokesAt(DriveAngleRad, DriveSpeedRadS) * 2d * Math.PI / strokes
      )
      : 0f;

  private MachiningJob? StrokeJob =>
    MountedJob is { Strokes: not null } job ? job : null;

  /// <summary>The cutter's metal after the hidden elements, so a cutter of another metal redraws.</summary>
  protected override string DrawKey =>
    $"{base.DrawKey}|{CutterTextureSource.MetalOf(Inventory[ToolSlot].Itemstack)}";

  /// <summary>The block's textures with the cutter drawn in its metal, null with no cutter or off the client.</summary>
  protected override MotionTextures? DrawnTextures() =>
    CutterTextureSource.MetalOf(Inventory[ToolSlot].Itemstack) is { } metal
    && Api is ICoreClientAPI capi
      ? new MotionTextures(
        "shaper-cutter|" + metal,
        () =>
          new CutterTextureSource(
            capi.Tesselator.GetTextureSource(Block),
            metal
          )
      )
      : null;

  protected override MotionState DrawnMotion() {
    string turning = TurningClip;
    MotionClip stroke = new(
      turning,
      TurningFrame(DriveAngleRad, ClipFrames(turning))
    );
    if (MountClip is not { Clip: var clip }) {
      _stroking[0] = stroke;
      return _empty ??= new MotionState(_stroking);
    }
    _feeding[0] = stroke;
    _feeding[1] = new MotionClip(
      clip,
      HeldToolPose.JobFrame(DrawnFraction, ClipFrames(clip))
    );
    return _mounted ??= new MotionState(_feeding);
  }

  // What DrawnMotion answers, filled in place so a frame allocates nothing: main thread, read before the next call.
  private readonly MotionClip[] _stroking = new MotionClip[1];
  private readonly MotionClip[] _feeding = new MotionClip[2];
  private MotionState? _empty;
  private MotionState? _mounted;

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    SwingCover();
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    SwingCover();
  }

  // Takes the cover to where _coverOpen says, from where it stands. A shutting swing ends on the cover's rest and
  // drops itself.
  private void SwingCover() {
    if (_coverOpen == (Layer.Played(CoverClipCode) is not null))
      return;
    if (_coverOpen)
      Layer.TurnBack(CoverShutClipCode, CoverClipCode, SwingSeconds);
    else
      Layer.TurnBack(
        CoverClipCode,
        CoverShutClipCode,
        SwingSeconds,
        hold: false
      );
  }

  protected override void DeclareState(ExBlockState state) {
    base.DeclareState(state);
    state.Bool("shaperCover", () => _coverOpen, v => _coverOpen = v);
    state.Bool("shaperDone", () => _finished, v => _finished = v);
  }

  protected override void OnJobDone(MachiningJob job) => _finished = true;

  /// <summary>Disengages the shaper on the tick after a job finishes, so the finished piece waits for a hand.</summary>
  protected override bool BeforeCut(float dt) {
    if (!_finished)
      return true;
    _finished = false;
    Stop();
    return false;
  }

  /// <summary>Takes the piece out, a finished one before the shaper disengaged too: the next piece mounted is cut.
  /// </summary>
  /// <returns>The piece, or null when the work slot is empty.</returns>
  public override ItemStack? TakePiece() {
    _finished = false;
    return base.TakePiece();
  }

  /// <summary>The clip the shaper shows and its frame: the mounted job's clip at the cut's progress,
  /// <see cref="HeldToolPose.Idle"/> with nothing mounted.</summary>
  /// <param name="clipFrames">Frames in the mounted job's clip, 1 or more.</param>
  internal HeldToolPose RestPose(int clipFrames) =>
    MountClip is { } mount
      ? HeldToolPose.Of(mount.Clip, mount.Fraction, clipFrames)
      : HeldToolPose.Of(null, 0d, clipFrames);

  /// <summary>Adds the mounted piece, unless the cut's own line names it, and the fitted cutter to the block info,
  /// below the cut's own line.</summary>
  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (
      Inventory[WorkSlot].Itemstack is { } piece
      && InfoLine()?.Contains(piece.GetName()) != true
    )
      dsc.AppendLine(Lang.Get("iiex:shaper-info-work", piece.GetName()));
    if (Inventory[ToolSlot].Itemstack is { } cutter)
      dsc.AppendLine(Lang.Get("iiex:shaper-info-cutter", cutter.GetName()));
  }

  /// <summary>The fraction of the job clip drawn at the last render frame: carried between syncs on an energy job, the
  /// synced one on a gear job, which indexes once a stroke.</summary>
  internal float DrawnFraction { get; private set; }

  public override void OnRenderFrame(float deltaTime, EnumRenderStage stage) {
    SoundCut();
    float carried = FeedFraction(ClientFrame.Dt(Api, deltaTime));
    DrawnFraction = StrokeJob is null ? carried : MountClip?.Fraction ?? 0f;
  }
}
