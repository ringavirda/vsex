using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Machines;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ExpandedLib.Industry.Machining;

/// <summary>
/// A machine tool on an "mpshaft" run: while engaged and driven it pays the mounted piece's cut in joules, counted in
/// game seconds, for the job <see cref="JobRegistry"/> gives the piece and a step its
/// <see cref="MachineKind"/> declares; a finished job leaves its result, byproducts and tool wear.
/// </summary>
/// <remarks>
/// A kind that declares <see cref="MachineFeed.Held"/> feed, the default, cuts only while a player holds its feed control
/// through <see cref="Hold"/>; a <see cref="MachineFeed.Self"/> kind is started and stopped.
/// Slots: work 0, tool 1, chips 2 (take-only). The work slot holds one piece. An input with several jobs waits
/// mounted until <see cref="Hold"/> finds a diagram of one of them in the holding player's off hand; that diagram
/// fixes the job for the piece. The run is read at <see cref="DriveCell"/> through <see cref="ReadDrive"/>.
/// Each tick credits its real seconds times the calendar's speed of time and speed multiplier; an unloaded chunk runs no
/// tick and a calendar jump adds no seconds, so neither credits, and a world with no calendar credits nothing.
/// </remarks>
public abstract class BlockEntityMachineTool
  : BlockEntityMachineStation,
    IMpEnergyConsumer,
    IControlBoxSource {
  /// <summary>Slot index of the mounted piece.</summary>
  public const int WorkSlot = 0;

  /// <summary>Slot index of the fitted tool.</summary>
  public const int ToolSlot = 1;

  /// <summary>Slot index of the chips: byproducts and a worn tool's drop. Take-only.</summary>
  public const int ChipsSlot = 2;

  // Fraction of a job a saved float may fall short of its turn-over by.
  private const double TurnSlack = 1e-5d;

  // Real milliseconds between ticks; a tick credits its own real seconds scaled to game seconds.
  private const int TickMs = 250;

  /// <summary>Milliseconds of <c>World.ElapsedMilliseconds</c> a hold lasts without a refresh; the cut tick drops a hold older than this.</summary>
  public const int HoldLapseMs = 1000;

  private readonly BEBehaviorMpDrive _membership;
  private bool _running;
  private bool _cutting;
  private bool _driven;

  // Speed in rad/s, unsigned, and spare torque in N*m of the drive at the last cut tick; 0 on a still drive.
  private float _driveRadS;
  private float _driveNm;
  private readonly Dictionary<string, long> _holds = [];
  private string? _piece;
  private string? _step;
  private string? _diagram;
  private double _joules;
  private double _turns;
  private double _lastAngle = double.NaN;

  // The angle the count stood at when it was last synced or saved; NaN while nothing was counted.
  private double _syncedAngle = double.NaN;
  private bool _angleDue;
  private long _lastStep;
  private bool _turned;
  private float _rate;
  private MachineCutVerdict _verdict;

  protected BlockEntityMachineTool() {
    // Added in the constructor: BlockEntity fans FromTreeAttributes and Initialize out over Behaviors.
    _membership = new BEBehaviorMpDrive(this, () => DriveCell);
    Behaviors.Add(_membership);
    Behaviors.Add(new CutProcess(this));
  }

  /// <summary>The cut's clock: its ticks count only while the machine is loaded, at the calendar's speed.</summary>
  private sealed class CutProcess(BlockEntityMachineTool owner)
    : BEBehaviorProductionMachine(owner) {
    protected override int ProductionTickMs => TickMs;

    protected override FastForwardMode FastForwardMode =>
      FastForwardMode.Loaded;

    protected override void OnProductionTick(float dt) =>
      owner.OnCutTick(dt, TickGameHours * 3600d);

    protected override void OnIdleProductionTick(float dt) =>
      owner.OnIdleCutTick();
  }

  /// <summary>The network manager this machine is registered with; the setter writes through for test injection.</summary>
  public BlockNetworkModSystem? NetworkSystem {
    get => _membership.NetworkSystem;
    protected set => _membership.NetworkSystem = value;
  }

  public override string InventoryClassName => "machinetool";

  // The block's machine as last looked up, at one revision of one registry; the lookup allocates.
  private (JobRegistry Jobs, int Revision, JobMachine? Machine)? _machine;

  /// <summary>The machine kind of this block, or null when no <c>machining</c> machine names it in its
  /// <c>blocks</c>.</summary>
  protected virtual MachineKind? Kind {
    get {
      JobRegistry jobs = Jobs;
      if (
        _machine is not { } known
        || known.Jobs != jobs
        || known.Revision != jobs.Revision
      )
        _machine = known = (
          jobs,
          jobs.Revision,
          MachiningProgress.MachineOf(jobs, Block)
        );
      return MachiningProgress.KindOf(jobs, known.Machine?.Key);
    }
  }

  // The axis this block is mirrored across as the mirrored hand of a two-handed block; null for any other block.
  private EnumAxis? MirrorAxis =>
    Block?.GetBehavior<BlockBehaviorExSideChoice>()
      is { IsMirrored: true } hands
      ? hands.Face.Axis
      : null;

  private MachineSpindle? Spindle =>
    Kind?.Spindle is not { } spindle ? null
    : MirrorAxis is { } axis ? MachineAnchors.Reflected(spindle, axis)
    : spindle;

  /// <summary>The registry the machine's kind and jobs come from.</summary>
  protected virtual JobRegistry Jobs => JobRegistry.Shared;

  /// <summary>The materials the jobs' energies come from.</summary>
  protected virtual CuttingMaterialRegistry Materials =>
    CuttingMaterialRegistry.Shared;

  /// <summary>The run the machine's node is on, read at <see cref="DriveCell"/>.</summary>
  /// <returns><see cref="MpRunReading.None"/> while the node is on no run, as after a load before the network re-forms.</returns>
  protected virtual MpRunReading ReadDrive() => _membership.Read();

  /// <summary>The cell whose mpshaft node carries the drive; the machine's own cell by default. A block whose node sits on a structure filler names that cell.</summary>
  protected virtual BlockPos DriveCell => Pos;

  /// <summary>Whether the machine is engaged.</summary>
  public bool IsRunning => _running;

  /// <summary>Whether the last cut tick credited the cut. Set on the server and synced; false while stopped, undriven, starved or unable to cut.</summary>
  public bool IsCutting => _cutting;

  /// <summary>Fraction of the current job done, 0 to 1: strokes run over its strokes on a stroke job, energy delivered on
  /// any other; 0 when nothing is mounted or no job applies.</summary>
  public double Progress {
    get {
      (MachiningJob? job, MachineKindStep? step) = CurrentJob();
      if (job is null || step is null)
        return 0d;
      if (job.Strokes is int strokes)
        return Math.Clamp(_turns / strokes, 0d, 1d);
      float energy = MachineCut.GameEnergy(job, step, Materials);
      return energy <= 0f ? 0d : Math.Clamp(_joules / energy, 0d, 1d);
    }
  }

  /// <summary>True while the cut stands at its job's <see cref="MachiningJob.TurnAt"/> and the piece is not turned over:
  /// nothing is credited until <see cref="TurnOver"/>. Reads synced state, so it answers the same on the client.</summary>
  public bool AwaitsTurn =>
    !_turned
    && CurrentJob().Job?.TurnAt is float at
    && Progress >= at - TurnSlack;

  /// <summary>Whether the mounted piece was turned over for the second part of its job. Set on the server, synced, saved
  /// and carried by a piece taken out part cut.</summary>
  public bool IsTurned => _turned;

  /// <summary>Turns the mounted piece over, so its cut can go on past the job's <see cref="MachiningJob.TurnAt"/>. Server
  /// side.</summary>
  /// <returns>False, with nothing changed, unless <see cref="AwaitsTurn"/>.</returns>
  public virtual bool TurnOver() {
    if (!AwaitsTurn)
      return false;
    _turned = true;
    MarkDirty();
    return true;
  }

  /// <summary>Whole strokes counted on the current stroke job, each as the kind's <see cref="MachineKind.Stroke"/>
  /// passes its index; 0 when nothing is mounted or the job is counted by energy. Set on the server and synced.</summary>
  public int StrokesDone =>
    CurrentJob().Job?.Strokes is > 0 ? (int)Math.Floor(_turns) : 0;

  /// <summary>+1 when the stroke clip plays forward as the drive's drawn angle grows, -1 when it plays back.</summary>
  protected virtual int StrokeSense => 1;

  /// <summary>The whole strokes done with the drive at an angle drawn now, so that the count changes on the frame the
  /// drawn stroke passes its index and not at the next sync. Client side.</summary>
  /// <param name="angleRad">The drive node's drawn angle, rad, signed and unwrapped.</param>
  /// <param name="speedRadS">Its drawn speed, rad/s, signed.</param>
  /// <returns><see cref="StrokesDone"/> while the machine does not cut or the drive stands.</returns>
  protected int StrokesAt(double angleRad, float speedRadS) {
    if (
      !_cutting
      || speedRadS == 0f
      || double.IsNaN(_syncedAngle)
      || Kind is not { } kind
      || CurrentJob().Job?.Strokes is not int strokes
    )
      return StrokesDone;
    double from = StrokePlace(_syncedAngle, kind);
    double to = StrokePlace(angleRad, kind);
    if ((angleRad - _syncedAngle) * speedRadS < 0d)
      return StrokeCount.Before(_turns, Math.Abs(to - from));
    return Math.Min(
      (int)StrokeCount.Advance(_turns, from, to, kind.Stroke.Index),
      strokes
    );
  }

  private double StrokePlace(double angleRad, MachineKind kind) =>
    StrokeSense * angleRad / (Math.Tau * kind.Stroke.Turns);

  /// <summary>The job's progress fraction gained per real second over the last cut tick: above 1 for a job shorter than
  /// a second, 0 while not cutting. Set on the server and synced, so a client can carry <see cref="Progress"/> between
  /// syncs.</summary>
  public float ProgressRate => _rate;

  /// <summary>The fraction of <see cref="MountClip"/> gained per real second over the last cut tick:
  /// <see cref="ProgressRate"/>, faster by its side's share of the cut on a job that is turned over.</summary>
  protected float ClipRate =>
    CurrentJob().Job?.TurnAt is float at
      ? _rate / (_turned ? 1f - at : at)
      : _rate;

  /// <summary>The verdict of the last tick while engaged; <see cref="MachineCutVerdict.Ready"/> before the first.</summary>
  public MachineCutVerdict Verdict => _verdict;

  protected override MachineSlotSpec[] SlotSpecs {
    get {
      List<MachineSlotSpec> specs =
      [
        MachineSlotSpec.AnyInput(),
        MachineSlotSpec.Input(stack => MachineTool.KindOf(stack) != null),
        MachineSlotSpec.Output(),
      ];
      return [.. specs];
    }
  }

  protected override void DeclareState(ExBlockState state) =>
    state
      .Bool("toolRunning", () => _running, v => _running = v)
      .Bool("toolCutting", () => _cutting, v => _cutting = v)
      .Bool("toolDriven", () => _driven, v => _driven = v)
      .Float("toolDriveRadS", () => _driveRadS, v => _driveRadS = v)
      .Float("toolDriveNm", () => _driveNm, v => _driveNm = v)
      .String("toolPiece", () => _piece, v => _piece = v)
      .String("toolStep", () => _step, v => _step = v)
      .String("toolDiagram", () => _diagram, v => _diagram = v)
      .Double("toolJoules", () => _joules, v => _joules = v)
      .Double("toolTurns", () => _turns, v => _turns = v)
      .Double(
        "toolStrokeAngle",
        () => _angleDue ? _syncedAngle : _lastAngle,
        v => {
          _syncedAngle = v;
          _angleDue = !double.IsNaN(v);
        }
      )
      .Bool("toolTurned", () => _turned, v => _turned = v)
      .Float("toolRate", () => _rate, v => _rate = v)
      .Enum("toolVerdict", () => _verdict, v => _verdict = v);

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    bool was = _cutting;
    base.FromTreeAttributes(tree, worldForResolving);
    if (Api is { Side: EnumAppSide.Client } && was != _cutting)
      OnCuttingChanged(_cutting);
  }

  /// <summary>The spindle's turn in radians, 0 to 2 pi, about the kind's spindle line in the block frame, positive by the
  /// right hand about the line's axis. Null lets <see cref="PieceAttachments"/> turn the piece at
  /// <see cref="MachineSpindle.DegreesPerSecond"/> while the machine cuts and hold it otherwise. Client side; read each
  /// drawn frame.</summary>
  protected internal virtual float? SpindleAngleRad => null;

  /// <summary>Called on the client when <see cref="IsCutting"/> flips, with its new value.</summary>
  /// <param name="cutting">Whether the machine is now cutting.</param>
  protected virtual void OnCuttingChanged(bool cutting) { }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    Inventory[WorkSlot].MaxSlotStackSize = 1;
    Inventory.SlotModified += OnSlotModified;
  }

  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    if (Inventory[WorkSlot].Itemstack is { } piece)
      Carry(piece);
    base.OnBlockBroken(byPlayer);
  }

  /// <summary>True when the machine draws its mounted piece and that piece's carrier through its
  /// <see cref="BEBehaviorMotion"/> from <see cref="PieceAttachments"/>; the base then draws neither, and the machine
  /// refreshes that behaviour from its <c>OnExchanged</c>.</summary>
  protected virtual bool PieceByMotion => false;

  /// <summary>Names what <see cref="PieceAttachments"/> answers now: another string whenever its meshes or the element
  /// they ride differ.</summary>
  /// <value>Empty when it answers nothing.</value>
  protected string PieceKey =>
    Mounted() is var (piece, anchor, carrier, turn)
      ? $"{MachineToolRenderer.PieceMeshKey(piece, HiddenOn(piece))}|{anchor.Name}|{turn}|{carrier}"
      : "";

  private (string Key, IReadOnlyList<MotionAttachment> Carried) _rides = (
    "",
    []
  );

  /// <summary>The mounted piece and its mount's carrier as meshes the motion layer draws: at the mount's anchor, riding
  /// the anchor's <see cref="MachineAnchor.Parent"/> element when it has one, turned over as the machine draws it and
  /// turned about the kind's spindle by <see cref="SpindleAngleRad"/>, or by its rate while that is null. The piece
  /// glows at the temperature the work slot's stack has, the carrier never. The same
  /// list is answered while <see cref="PieceKey"/> stands. Call on the main thread.</summary>
  /// <returns>Empty on a server, with an empty work slot, with no anchor for the piece or a piece that cannot be
  /// tesselated.</returns>
  protected IReadOnlyList<MotionAttachment> PieceAttachments() {
    if (Api is not ICoreClientAPI capi)
      return [];
    string key = PieceKey;
    if (key != _rides.Key)
      _rides = (key, Rides(capi));
    return _rides.Carried;
  }

  private (
    ItemStack Piece,
    MachineAnchor Anchor,
    string? Carrier,
    Vector3 Turn
  )? Mounted() =>
    Inventory[WorkSlot].Itemstack is { } piece
    && FindMount(piece) is var (anchor, carrier, turn)
      ? (piece, anchor, carrier, turn)
      : null;

  private IReadOnlyList<MotionAttachment> Rides(ICoreClientAPI capi) {
    if (Mounted() is not var (piece, anchor, carrier, turn))
      return [];
    float[] placed = MachineAnchors.Compose(
      anchor,
      new Vec3f(),
      null,
      0f,
      null,
      turn
    );
    MachineSpindle? spindle = Spindle;
    // Recomputed only when the turn-over or the spindle moves, so a piece at rest allocates nothing.
    ((Vector3, float), float)? turned = null;
    Matrix4x4 moved = Matrix4x4.Identity;
    // The angle of a machine that supplies none, and the in-world time it was last advanced at.
    float spun = 0f;
    long last = capi.InWorldEllapsedMilliseconds;
    float Angle() {
      if (spindle is null)
        return 0f;
      if (SpindleAngleRad is { } driven)
        return driven;
      long at = capi.InWorldEllapsedMilliseconds;
      if (IsCutting)
        spun =
          (
            spun
            + spindle.DegreesPerSecond * GameMath.DEG2RAD * (at - last) / 1000f
          ) % GameMath.TWOPI;
      last = at;
      return spun;
    }
    System.Func<Matrix4x4> place = () => {
      var now = (PieceTurn, Angle());
      if (turned != now) {
        turned = now;
        moved =
          SpindlePlace(spindle, now.Item2) * TurnedOverPlace(anchor, turn);
      }
      return moved;
    };
    string[] hide = HiddenOn(piece);
    (string Key, MeshData? Mesh, System.Func<MotionGlow?>? Glow)[] meshes =
    [
      (
        MachineToolRenderer.PieceMeshKey(piece, hide),
        MachineToolRenderer.PieceMesh(capi, capi.Tesselator, piece, hide),
        MountedGlow
      ),
      (
        "carrier|" + carrier,
        carrier is null
          ? null
          : MachineToolRenderer.CarrierMesh(capi, capi.Tesselator, carrier),
        null
      ),
    ];
    string at = string.Join(',', placed);
    return
    [
      .. meshes
        .Where(m => m.Mesh is not null)
        .Select(m =>
        {
          // One object for every machine that mounts it alike, so they are drawn together.
          MeshData mesh = ExMeshCache.GetOrCreate(
            capi,
            $"machinemounted|{m.Key}|{at}",
            () => m.Mesh!.Clone().MatrixTransform(placed)
          )!;
          return new MotionAttachment(mesh)
          {
            Element = anchor.Parent,
            Place = place,
            Reach = ReachOf(mesh),
            Glow = m.Glow,
          };
        }),
    ];
  }

  private readonly MotionHeat _pieceHeat = new();

  private MotionGlow? MountedGlow() =>
    _pieceHeat.Of(Api.World, Inventory[WorkSlot].Itemstack);

  // Row-vector, in voxels of the block's north frame.
  private static Matrix4x4 SpindlePlace(MachineSpindle? spindle, float angle) =>
    spindle is null
      ? Matrix4x4.Identity
      : Matrix4x4.CreateTranslation(-spindle.Through)
        * spindle.Axis switch {
          EnumAxis.X => Matrix4x4.CreateRotationX(angle),
          EnumAxis.Y => Matrix4x4.CreateRotationY(angle),
          _ => Matrix4x4.CreateRotationZ(angle),
        }
        * Matrix4x4.CreateTranslation(spindle.Through);

  private Matrix4x4 TurnedOverPlace(MachineAnchor anchor, Vector3 rotation) {
    if (TurnedOver(anchor, rotation) is not { } m)
      return Matrix4x4.Identity;
    var by = new Matrix4x4(
      m[0],
      m[1],
      m[2],
      m[3],
      m[4],
      m[5],
      m[6],
      m[7],
      m[8],
      m[9],
      m[10],
      m[11],
      m[12],
      m[13],
      m[14],
      m[15]
    );
    by.Translation *= 16f;
    return by;
  }

  // The mesh's box grown by one block, which covers a turn-over and the travel of the element it rides.
  private static Cuboidf ReachOf(MeshData mesh) {
    var box = new Cuboidf(
      float.MaxValue,
      float.MaxValue,
      float.MaxValue,
      float.MinValue,
      float.MinValue,
      float.MinValue
    );
    for (int i = 0; i < mesh.VerticesCount * 3; i += 3) {
      box.X1 = Math.Min(box.X1, mesh.xyz[i] - 1f);
      box.Y1 = Math.Min(box.Y1, mesh.xyz[i + 1] - 1f);
      box.Z1 = Math.Min(box.Z1, mesh.xyz[i + 2] - 1f);
      box.X2 = Math.Max(box.X2, mesh.xyz[i] + 1f);
      box.Y2 = Math.Max(box.Y2, mesh.xyz[i + 1] + 1f);
      box.Z2 = Math.Max(box.Z2, mesh.xyz[i + 2] + 1f);
    }
    return box;
  }

  /// <summary>The mounted piece, its anchor, its kind's spindle, the block's rotation, the carrier drawn with the
  /// piece and the mount's own rotation, as <see cref="PieceAttachments"/> places them.</summary>
  /// <returns>Null when the work slot is empty or no anchor applies. The spindle is null for a kind that declares
  /// none. The carrier is the shape location of the matching <see cref="MachineMount.Carrier"/>,
  /// null when the mount names none or the anchor came from a step. The turn is the mount's
  /// <see cref="MachineMount.Rotation"/>, zero when the anchor came from a step.</returns>
  internal (
    ItemStack Piece,
    MachineAnchor Anchor,
    MachineSpindle? Spindle,
    Vec3f Rotation,
    string? Carrier,
    Vector3 Turn
  )? MountedDraw() {
    if (
      Inventory[WorkSlot].Itemstack is not { } piece
      || FindMount(piece) is not var (anchor, carrier, turn)
    )
      return null;
    CompositeShape? shape = Block?.Shape;
    return (
      piece,
      anchor,
      Spindle,
      new Vec3f(
        shape?.rotateX ?? 0f,
        shape?.rotateY ?? 0f,
        shape?.rotateZ ?? 0f
      ),
      carrier,
      turn
    );
  }

  /// <summary>How the mounted piece is drawn off its mount while the player turns it over: moved by <c>Offset</c>, voxels
  /// of the block's north frame, and turned by <c>AngleRad</c> about the X axis through the centre of its selection box.
  /// Both zero by default. Client side; read each frame.</summary>
  protected internal virtual (Vector3 Offset, float AngleRad) PieceTurn =>
    (Vector3.Zero, 0f);

  /// <summary>The matrix of <see cref="PieceTurn"/> for the mounted piece.</summary>
  /// <param name="anchor">The anchor the piece is mounted at.</param>
  /// <param name="rotation">The mount's rotation, degrees.</param>
  /// <returns>A column-major 4x4 matrix in blocks of the block's north frame; null for no turn, an empty work slot or a
  /// piece with no box.</returns>
  internal float[]? TurnedOver(MachineAnchor anchor, Vector3 rotation) {
    (Vector3 offset, float angle) = PieceTurn;
    if (
      (offset == Vector3.Zero && angle == 0f)
      || Inventory[WorkSlot].Itemstack is not { Collectible: { } } piece
      || PieceBox(piece, anchor, rotation, null) is not { } box
    )
      return null;
    Vector3 centre =
      new Vector3(box.X1 + box.X2, box.Y1 + box.Y2, box.Z1 + box.Z2) / 32f;
    Vector3 to = centre + offset / 16f;
    float[] m = Mat4f.Create();
    Mat4f.Translate(m, m, to.X, to.Y, to.Z);
    Mat4f.RotateX(m, m, angle);
    Mat4f.Translate(m, m, -centre.X, -centre.Y, -centre.Z);
    return m;
  }

  /// <summary>Adds the mounted piece's item mesh at its step's anchor, turned with the block. The piece after a cut is
  /// drawn at the anchor of the step whose job yields it, at rest: no spindle turn and no parent element's pose. Adds
  /// nothing when the work slot is empty, no anchor applies or <see cref="PieceByMotion"/> is true.</summary>
  /// <returns>The behaviours' answer: true leaves the block's own mesh out of the chunk while an animator draws it.</returns>
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    bool skip = base.OnTesselation(mesher, tesselator);
    if (
      Api is ICoreClientAPI capi
      && !PieceByMotion
      && Inventory[WorkSlot].Itemstack is { } piece
      && FindMount(piece) is var (anchor, carrier, turn)
    ) {
      CompositeShape? rotation = Block?.Shape;
      float[] transform = MachineAnchors.Compose(
        anchor,
        new Vec3f(
          rotation?.rotateX ?? 0f,
          rotation?.rotateY ?? 0f,
          rotation?.rotateZ ?? 0f
        ),
        null,
        0f,
        null,
        turn
      );
      MachineToolRenderer.AddPiece(
        capi,
        mesher,
        tesselator,
        piece,
        transform,
        HiddenOn(piece)
      );
      MachineToolRenderer.AddCarrier(
        capi,
        mesher,
        tesselator,
        carrier,
        transform
      );
    }
    return skip;
  }

  /// <summary>The anchor the piece is drawn at, the carrier its mount names and the mount's rotation: the piece's mount
  /// first, then the current step's anchor, then the anchor of the step whose job yields the piece.</summary>
  /// <returns>Null when no anchor applies. The carrier is null and the turn zero when the anchor came from a step.</returns>
  // Where a piece is held: the seat and boxes its job's show gives the blank, or the finished part.
  private sealed record Mounting(
    string Seat,
    string? Carrier,
    Vector3 Turn,
    float[][]? Boxes,
    string[]? Hide
  );

  private sealed record Held(
    CollectibleObject Piece,
    Listed Listed,
    Mounting? Mounting
  );

  private volatile Held? _mount;

  private Mounting? MountingOf(ItemStack? stack) {
    if (stack?.Collectible is not { } piece || ListedJobs() is not { } listed)
      return null;
    Held? held = _mount;
    if (held is null || held.Piece != piece || held.Listed != listed)
      _mount = held = new Held(piece, listed, SeatIn(stack, listed));
    return held.Mounting;
  }

  private static Mounting? SeatIn(ItemStack stack, Listed listed) {
    foreach (ResolvedJob job in listed.Resolved)
      if (job.Takes(stack))
        return job.Job.Show is { Seat: { } seat } show
          ? new Mounting(
            seat,
            show.Carrier,
            Vector3.Zero,
            show.BlankBoxes,
            show.Hide
          )
          : null;
    foreach (ResolvedJob job in listed.Resolved)
      if (
        job.Makes(stack)
        && (job.Job.Show.OutputSeat ?? job.Job.Show.Seat) is { } seat
      )
        return new Mounting(
          seat,
          job.Job.Show.Carrier,
          job.Job.Show.OutputTurn is [var x, var y, var z]
            ? new Vector3(x, y, z)
            : Vector3.Zero,
          job.Job.Show.OutputBoxes,
          job.Job.Show.Hide
        );
    return null;
  }

  // Blocks and items that mesh themselves are drawn whole.
  private string[] HiddenOn(ItemStack piece) =>
    piece.Class == EnumItemClass.Item
    && piece.Collectible.GetCollectibleInterface<IContainedMeshSource>() is null
      ? MountingOf(piece)?.Hide ?? []
      : [];

  /// <summary>The seat <paramref name="stack"/> is held in: the one of the first job taking it, else of the first
  /// job making it.</summary>
  /// <returns>Null for no stack, a piece no job here takes or makes, or a job that shows no seat.</returns>
  protected string? SeatOf(ItemStack? stack) => MountingOf(stack)?.Seat;

  /// <summary>The seat of the machine's file named <paramref name="name"/>, in any case.</summary>
  /// <param name="name">A seat's name, or null.</param>
  /// <returns>Null for null, a name no seat has, or before the machine is initialised.</returns>
  protected JobSeat? SeatNamed(string? name) =>
    Jobs.Machine(Kind?.Code)
      ?.Seats.FirstOrDefault(s => SameCode(s.Key, name))
      .Value;

  private sealed record Asked(
    CollectibleObject Piece,
    Listed Listed,
    bool Taken
  );

  private volatile Asked? _asked;

  /// <summary>Whether some job of the machine takes <paramref name="stack"/> as its worked piece.</summary>
  /// <param name="stack">The piece, or null.</param>
  protected bool TakenAsInput(ItemStack? stack) {
    if (stack?.Collectible is not { } piece || ListedJobs() is not { } listed)
      return false;
    Asked? asked = _asked;
    if (asked is null || asked.Piece != piece || asked.Listed != listed)
      _asked = asked = new Asked(piece, listed, Takes(stack, listed));
    return asked.Taken;
  }

  private static bool Takes(ItemStack stack, Listed listed) =>
    listed.Resolved.Any(j => j.Takes(stack));

  private (MachineAnchor Anchor, string? Carrier, Vector3 Turn)? FindMount(
    ItemStack piece
  ) =>
    MountingOf(piece) is { } mounting && AnchorOf(mounting.Seat) is { } anchor
      ? (
        anchor,
        mounting.Carrier,
        MirrorAxis is null
          ? mounting.Turn
          : MachineAnchors.ReflectedTurn(mounting.Turn, anchor.EvenAlong)
      )
      : null;

  private MachineAnchor? AnchorOf(string seat) {
    foreach (MachineAnchor anchor in Kind?.Anchors ?? [])
      if (SameCode(anchor.Name, seat))
        return MirrorAxis is { } axis
          ? MachineAnchors.Reflected(anchor, axis)
          : anchor;
    return null;
  }

  /// <summary>The animation clip that shows the mounted piece's cut and how far along it is. Reads synced state and the
  /// registries only, so it answers the same on the client.</summary>
  /// <returns>The current job's clip at <see cref="Progress"/> while its input is mounted, from 0 to 1 for each side of a
  /// job with a <see cref="MachiningJob.TurnAt"/>; the clip of the job whose
  /// output is mounted at 1; null when the work slot is empty or no such job names a clip.</returns>
  public (string Clip, float Fraction)? MountClip {
    get {
      if (MountedCut() is not { } cut)
        return null;
      if (cut.Current?.Job is { Clip: { } clip } current)
        return (clip, ClipFraction(current));
      return cut.MadeClip is { } made ? (made, 1f) : null;
    }
  }

  private float ClipFraction(MachiningJob job) {
    float done = (float)Progress;
    if (job.TurnAt is not float at)
      return done;
    return Math.Clamp(_turned ? (done - at) / (1f - at) : done / at, 0f, 1f);
  }

  /// <summary>Engages a self-fed machine: the cut counts game time from now, tick by tick while loaded.</summary>
  /// <returns>False when it is already engaged, its block names no declared kind or its kind is held.</returns>
  public bool TryStart() {
    if (_running || Kind is not { Feed: MachineFeed.Self })
      return false;
    _running = true;
    SyncPiece();
    Judge(ReadDrive());
    MarkDirty();
    return true;
  }

  /// <summary>Takes the mounted piece out of the work slot. A piece part cut leaves with its job's progress in its
  /// attributes (<see cref="WorkProgress"/>), and the same kind of machine resumes from them when it takes the piece
  /// again. Server side.</summary>
  /// <returns>The piece, or null when the work slot is empty.</returns>
  public ItemStack? TakeWork() {
    ItemSlot slot = Inventory[WorkSlot];
    if (slot.Itemstack is not { } piece)
      return null;
    Carry(piece);
    slot.Itemstack = null;
    slot.MarkDirty();
    return piece;
  }

  private void Carry(ItemStack piece) {
    Cut? cut = MountedCut();
    bool stroked = cut?.Current?.Job.Strokes is not null;
    double within = stroked ? _turns : _joules;
    if (cut?.Current is not { } current || within <= 0d)
      return;
    WorkProgress.Clear(piece.Attributes);
    piece.Attributes.SetString(WorkProgress.RouteKey, current.On.Job.Job.Id);
    float kept = (float)within;
    // Rounded up, an open stroke would come back as a counted one.
    if (stroked && kept > within)
      kept = MathF.BitDecrement(kept);
    piece.Attributes.SetFloat(WorkProgress.WithinKey, kept);
    if (_turned)
      piece.Attributes.SetBool(WorkProgress.TurnedKey, true);
  }

  private void Resume(ItemStack piece) {
    if (
      Kind is not { } kind
      || MachiningProgress.JobOf(piece, Jobs, Api.World) is not { } on
      || !SameCode(on.Job.Job.Machine, kind.Code)
    )
      return;
    if (MountedCut() is { Offered.Length: > 1 })
      _diagram = on.Cut.Fixture;
    Cut? cut = MountedCut();
    if (
      cut?.Current is not { } current
      || cut.Step is not { } step
      || !ReferenceEquals(current.On.Job.Job, on.Job.Job)
    ) {
      _diagram = null;
      return;
    }
    MachiningJob job = current.Job;
    float within = Math.Max(WorkProgress.Within(piece.Attributes), 0f);
    if (job.Strokes is int strokes)
      _turns = Math.Min(within, strokes - 1);
    else
      _joules = Math.Min(within, MachineCut.GameEnergy(job, step, Materials));
    _turned =
      job.TurnAt is not null
      && piece.Attributes.GetBool(WorkProgress.TurnedKey);
    WorkProgress.Clear(piece.Attributes);
  }

  /// <summary>Disengages the machine and, on a held kind, drops every hold; the joules already delivered stay with the piece.</summary>
  public void Stop() {
    _holds.Clear();
    ForgetAngle();
    if (!_running)
      return;
    _running = false;
    _cutting = false;
    _rate = 0f;
    MarkDirty();
  }

  /// <summary>Begins or refreshes <paramref name="playerUid"/>'s hold on the feed control of a held kind and engages
  /// the machine. When the mounted input has several jobs and none is fixed yet, a diagram of one of them in the
  /// player's off hand fixes it for this piece; the diagram stays with the player. A press that begins a hold while the mounted input still needs a diagram sends the player an in-game error naming the diagrams. The hold lapses on the cut tick once <see cref="HoldLapseMs"/> pass without a refresh. Holds are not
  /// saved. Does nothing on a self-fed kind or a block that names no declared kind. Server side.</summary>
  /// <param name="playerUid">Unique id of the holding player.</param>
  public void Hold(string playerUid) {
    if (Kind is not { Feed: MachineFeed.Held } || Api is null)
      return;
    bool pressed = !_holds.ContainsKey(playerUid);
    _holds[playerUid] = Api.World.ElapsedMilliseconds;
    bool changed = SyncPiece();
    changed |= FixDiagram(playerUid);
    if (pressed && DiagramsNeeded() is { Count: > 0 } needed)
      (Api.World.PlayerByUid(playerUid) as IServerPlayer)?.SendIngameError(
        "machine-tool-needs-diagram",
        Lang.Get("exlib:machine-tool-needs-diagram", string.Join(" / ", needed))
      );
    if (!_running) {
      _running = true;
      Judge(ReadDrive());
      changed = true;
    }
    if (changed)
      MarkDirty();
  }

  /// <summary>Ends <paramref name="playerUid"/>'s hold; the machine disengages with the last one and keeps its joules.
  /// Does nothing for a player who holds nothing.</summary>
  /// <param name="playerUid">Unique id of the releasing player.</param>
  public void Release(string playerUid) {
    if (!_holds.Remove(playerUid) || _holds.Count > 0)
      return;
    ForgetAngle();
    _running = false;
    _cutting = false;
    _rate = 0f;
    MarkDirty();
  }

  private void DropLapsedHolds() {
    long now = Api.World.ElapsedMilliseconds;
    foreach (string uid in _holds.Keys.ToList())
      if (now - _holds[uid] >= HoldLapseMs)
        _holds.Remove(uid);
    if (_holds.Count == 0)
      ForgetAngle();
  }

  private void ForgetAngle() => _lastAngle = double.NaN;

  // A run saves no angle: put back, the drawn stroke goes on from where the count left it.
  private void RestoreAngle() {
    if (
      _angleDue
      && MpRun.TryRestoreAngle(
        NetworkSystem,
        NodeKey.Centre(DriveCell),
        _syncedAngle
      )
    )
      _angleDue = false;
  }

  private bool SetCutting(bool cutting) {
    if (_cutting == cutting)
      return false;
    _cutting = cutting;
    if (!cutting)
      _rate = 0f;
    return true;
  }

  #region Network

  /// <inheritdoc/>
  public float LoadTorque(float speed) {
    if (!_running || Kind is not { } kind)
      return 0f;
    (MachiningJob? job, MachineKindStep? step) = CurrentJob();
    if (
      job is null
      || step is null
      || MachineCut.Energy(job, step.Motion, Materials) <= 0f
    )
      return 0f;
    return Evaluate(job, kind, step, 1f, 0f) == MachineCutVerdict.Ready
      ? MachineCut.LoadTorque(kind, step, true)
      : 0f;
  }

  /// <inheritdoc/>
  public float StandingNm => IsBuilt ? Kind?.StandingNm ?? 0f : 0f;

  /// <summary>Whether the machine is complete and so loads its line by its kind's standing torque, engaged or not. True by default; a machine built in stages answers false until its last stage is paid.</summary>
  protected virtual bool IsBuilt => true;

  #endregion

  #region The cut

  // The jobs of the kind, listed again only when the kind, the registry or the world changes.
  private sealed record Listed(
    MachineKind Kind,
    JobRegistry Jobs,
    int Revision,
    IWorldAccessor World,
    MachineJob[] All,
    ResolvedJob[] Resolved
  );

  // Swapped whole, as _cut, _mount and _asked are: physics threads ask too.
  private volatile Listed? _listed;

  private Listed? ListedJobs() {
    if (Api?.World is not { } world || Kind is not { } kind)
      return null;
    JobRegistry jobs = Jobs;
    Listed? held = _listed;
    if (
      held is not null
      && held.Kind == kind
      && held.Jobs == jobs
      && held.Revision == jobs.Revision
      && held.World == world
    )
      return held;
    return _listed = List(kind, jobs, world);
  }

  // Its own method: a lambda's closure is allocated on entry to the method that declares what it captures.
  private static Listed List(
    MachineKind kind,
    JobRegistry jobs,
    IWorldAccessor world
  ) {
    int revision = jobs.Revision;
    MachineJob[] all = [.. MachiningProgress.JobsOf(jobs, kind, world)];
    return new Listed(
      kind,
      jobs,
      revision,
      world,
      all,
      [.. all.Select(j => j.Job)]
    );
  }

  /// <summary>The jobs the machine's kind does, in load order; empty before the machine is initialised or when it has
  /// no kind.</summary>
  protected IReadOnlyList<ResolvedJob> MachineJobs =>
    ListedJobs()?.Resolved ?? [];

  /// <summary>The job the mounted piece is cut on, its figures filled in for that piece; with several to choose
  /// between and none fixed, the one without a diagram, else the first.</summary>
  /// <value>Null when the work slot is empty or no job takes its piece.</value>
  protected MachiningJob? MountedJob => CurrentJob().Job;

  // A job that takes the mounted piece: as listed, and with its figures for that piece.
  private sealed record Offer(MachineJob On, MachiningJob Job);

  // What the mounted piece decides.
  private sealed record Cut(
    CollectibleObject Piece,
    string? Diagram,
    Listed Listed,
    Offer[] Offered,
    Offer? Current,
    MachineKindStep? Step,
    string? MadeClip
  );

  private volatile Cut? _cut;

  // Looked up again only when the piece, the diagram or the job list changes: a machine asks every frame.
  private Cut? MountedCut() {
    if (
      Inventory[WorkSlot].Itemstack is not { Collectible: { } piece } stack
      || ListedJobs() is not { } listed
    )
      return null;
    Cut? held = _cut;
    if (
      held is not null
      && held.Piece == piece
      && held.Diagram == _diagram
      && held.Listed == listed
    )
      return held;
    return _cut = LookUp(stack, listed);
  }

  private Cut LookUp(ItemStack stack, Listed listed) {
    Offer[] offered = [];
    Offer? current = null;
    MachineKindStep? at = null;
    foreach (MachineKindStep step in listed.Kind.Steps) {
      offered = Offers(stack, listed, step.Step);
      if (offered.Length == 0)
        continue;
      current =
        offered.Length == 1
          ? offered[0]
          : offered.FirstOrDefault(o => SameCode(o.Job.Fixture, _diagram))
            ?? offered.FirstOrDefault(o => o.Job.Fixture is null)
            ?? offered[0];
      at = step;
      break;
    }
    string? made = listed
      .All.FirstOrDefault(j => j.Cut.Clip is not null && j.Job.Makes(stack))
      ?.Cut.Clip;
    return new Cut(
      stack.Collectible,
      _diagram,
      listed,
      offered,
      current,
      at,
      made
    );
  }

  // The jobs of one step that take the piece and whose stacks and material resolve for it.
  private Offer[] Offers(ItemStack stack, Listed listed, string step) {
    if (stack.Collectible.Code?.ToString() is not { } code)
      return [];
    var offers = new List<Offer>();
    foreach (MachineJob on in listed.All)
      if (
        SameCode(on.Cut.Step, step)
        && on.Job.Takes(stack)
        && MachiningJobs.Resolved(on.Cut, code, listed.World, Materials)
          is { } job
      )
        offers.Add(new Offer(on, job));
    return [.. offers];
  }

  private (MachiningJob? Job, MachineKindStep? Step) CurrentJob() =>
    MountedCut() is { } cut ? (cut.Current?.Job, cut.Step) : (null, null);

  private static bool SameCode(string? a, string? b) =>
    a is not null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

  private bool DiagramMet(MachiningJob? job) =>
    job?.Fixture is null
    || SameCode(job.Fixture, _diagram)
    || MountedCut()?.Offered.Length == 1;

  private bool FixDiagram(string playerUid) {
    if (_diagram is not null || MountedCut() is not { Offered.Length: > 1 } cut)
      return false;
    string? held = Api
      .World.PlayerByUid(playerUid)
      ?.Entity?.LeftHandItemSlot?.Itemstack?.Collectible?.Code?.ToString();
    if (
      held is null
      || cut.Offered.FirstOrDefault(o => SameCode(o.Job.Fixture, held))
        is not { } pick
    )
      return false;
    _diagram = pick.Job.Fixture;
    _joules = 0d;
    _turns = 0d;
    _turned = false;
    return true;
  }

  /// <summary>The names of the diagrams one of which the player must hold in the off hand for the mounted piece's cut to begin.</summary>
  /// <returns>The names, one per job; empty when the work slot is empty, the piece has no job here, one job or a job already fixed.</returns>
  public IReadOnlyList<string> DiagramsNeeded() =>
    _diagram is null && MountedCut() is { Offered.Length: > 1 } cut
      ?
      [
        .. cut
          .Offered.Where(o => o.Job.Fixture is not null)
          .Select(o =>
            Stack(o.Job.Fixture!, 1) is { } fixture
              ? ForeignAsk.NameOf(fixture)
              : o.Job.Fixture!
          ),
      ]
      : [];

  private MachineToolSpec? ToolSpec() =>
    FittedTool is { } tool
    && MachineTool.TryParse(
      tool.Collectible.Attributes?[MachineTool.AttributeKey],
      out MachineToolSpec spec,
      out _
    )
      ? spec
      : null;

  /// <summary>The tool seat: <see cref="ToolSlot"/>, fitted by a stack whose machine-tool attribute parses. The cut,
  /// the block info and the drawing all read it, so a stack that is no tool is neither worked with nor drawn.</summary>
  protected ToolMount Tooling { get; } =
    new(
      ToolSlot,
      stack =>
        MachineTool.TryParse(
          stack.Collectible.Attributes?[MachineTool.AttributeKey],
          out MachineToolSpec _,
          out _
        )
    );

  /// <summary>The fitted tool, or null when the tool slot is empty or holds no tool.</summary>
  public ItemStack? FittedTool => Tooling.Fitted(Inventory);

  /// <summary>Whether a tool is fitted; what the cut, the info and the drawing all go by.</summary>
  public bool HasTool => Tooling.IsFitted(Inventory);

  private MachineCutVerdict Evaluate(
    MachiningJob? job,
    MachineKind kind,
    MachineKindStep? step,
    float speed,
    float driveNm
  ) {
    if (AwaitsTurn)
      return MachineCutVerdict.TurnDue;
    MachineCutVerdict verdict = MachineCut.Verdict(
      job,
      kind,
      ToolSpec(),
      DiagramMet(job),
      job is null || ChipsAccept(job.Byproducts),
      speed
    );
    return verdict == MachineCutVerdict.NoDrive && driveNm > 0f
      ? MachineCutVerdict.Overloaded
      : verdict;
  }

  // Takes the verdict of the mounted piece against the drive; true when it changed. A node on no run keeps the last.
  private bool Judge(MpRunReading drive) {
    if (drive == MpRunReading.None || Kind is not { } kind)
      return false;
    (MachiningJob? job, MachineKindStep? step) = CurrentJob();
    MachineCutVerdict verdict = Evaluate(
      job,
      kind,
      step,
      MathF.Abs(drive.SpeedRadS),
      drive.DriveNm
    );
    if (verdict == _verdict)
      return false;
    _verdict = verdict;
    return true;
  }

  private bool SyncPiece() {
    string? piece = Inventory[WorkSlot]
      .Itemstack?.Collectible?.Code?.ToString();
    string? step = CurrentJob().Step?.Step;
    if (piece == _piece && step == _step)
      return false;
    _piece = piece;
    _step = step;
    _diagram = null;
    _joules = 0d;
    _turns = 0d;
    _turned = false;
    ForgetAngle();
    if (
      Api?.Side == EnumAppSide.Server
      && Inventory[WorkSlot].Itemstack is { } mounted
    )
      Resume(mounted);
    return true;
  }

  private void OnSlotModified(int slot) {
    if (slot == WorkSlot ? SyncPiece() : slot is ToolSlot or ChipsSlot)
      MarkDirty(true);
  }

  /// <summary>Runs on the server at the start of every cut tick of a machine ready to produce, held or not, before
  /// lapsed holds drop and before any credit.</summary>
  /// <param name="dt">Seconds since the last tick, about 0.25.</param>
  /// <returns>False to credit nothing this tick: the holds and the run stay, and <see cref="IsCutting"/> reads
  /// false.</returns>
  protected virtual bool BeforeCut(float dt) => true;

  // The drive as block info and the client read it, synced when what they show of it changes. _driveNm is the torque
  // to spare on a turning run and the drive's own on a standing one.
  private void ReadDriveForInfo() {
    MpRunReading drive = ReadDrive();
    bool driven = drive.SpeedRadS != 0f;
    float driveRadS = MathF.Abs(drive.SpeedRadS);
    float driveNm = driven ? drive.AvailableTorqueNm : drive.DriveNm;
    if (
      driven != _driven
      || MathF.Round(Rpm(driveRadS)) != MathF.Round(Rpm(_driveRadS))
      || MathF.Round(driveNm) != MathF.Round(_driveNm)
    ) {
      _driven = driven;
      _driveRadS = driveRadS;
      _driveNm = driveNm;
      MarkDirty();
    }
  }

  // Drops the lapsed holds of a held kind; false with none left, the machine then disengaged.
  private bool KeepsHold(MachineKind kind) {
    if (kind.Feed != MachineFeed.Held)
      return true;
    DropLapsedHolds();
    if (_holds.Count > 0)
      return true;
    ForgetAngle();
    if (_running || _cutting) {
      _running = false;
      _cutting = false;
      _rate = 0f;
      MarkDirty();
    }
    return false;
  }

  private void OnIdleCutTick() {
    if (Kind is not { } kind)
      return;
    RestoreAngle();
    ReadDriveForInfo();
    ForgetAngle();
    if (SetCutting(false))
      MarkDirty();
    KeepsHold(kind);
  }

  private void OnCutTick(float dt, double gameSeconds) {
    if (Kind is not { } kind)
      return;
    RestoreAngle();
    ReadDriveForInfo();
    if (!BeforeCut(dt)) {
      ForgetAngle();
      bool told = SetCutting(false);
      if (_running)
        told |= Judge(ReadDrive());
      if (told)
        MarkDirty();
      return;
    }
    if (!KeepsHold(kind))
      return;
    if (!_running)
      return;
    bool changed = SyncPiece();
    bool redraw = changed;

    MpRunReading reading = ReadDrive();
    if (reading == MpRunReading.None) {
      ForgetAngle();
      changed |= SetCutting(false);
      if (changed)
        MarkDirty(redraw);
      return;
    }
    float speed = MathF.Abs(reading.SpeedRadS);

    (MachiningJob? job, MachineKindStep? step) = CurrentJob();
    changed |= Judge(reading);
    bool cutting = false;
    if (_verdict == MachineCutVerdict.Ready) {
      float? turnAt = _turned ? null : job!.TurnAt;
      float energy = MachineCut.GameEnergy(job!, step!, Materials);
      if (energy <= 0f) {
        changed |= SetCutting(false);
        if (changed)
          MarkDirty(redraw);
        return;
      }
      if (job!.Strokes is int strokes) {
        bool first = double.IsNaN(_lastAngle) || reading.Step < _lastStep;
        double now = reading.DrawnAngleRad;
        double from = StrokePlace(first ? now : _lastAngle, kind);
        double to = StrokePlace(now, kind);
        double stroked = Math.Abs(to - from);
        _lastAngle = now;
        _angleDue = false;
        _lastStep = reading.Step;
        int before = (int)Math.Floor(_turns);
        _turns = StrokeCount.Advance(_turns, from, to, kind.Stroke.Index);
        cutting = stroked > 0d;
        _rate = cutting ? (float)(stroked / strokes / dt) : 0f;
        changed |= cutting && (int)Math.Floor(_turns) != before;
        double goal = strokes * (double)(turnAt ?? 1f);
        if (_turns >= goal) {
          if (turnAt is null)
            Complete(job!);
          else {
            _turns = goal;
            ForgetAngle();
            OnTurnDue(job!);
          }
          changed = true;
        }
      } else {
        double goal = energy * (double)(turnAt ?? 1f);
        double remaining = goal - _joules;
        double credit = MachineCut.Credit(
          MachineCut.LoadTorque(kind, step, true),
          speed,
          gameSeconds,
          remaining
        );
        _joules += credit;
        cutting = credit > 0d;
        _rate = cutting ? (float)(credit / energy / dt) : 0f;
        changed |= cutting;
        if (credit >= remaining) {
          if (turnAt is null)
            Complete(job!);
          else {
            _joules = goal;
            OnTurnDue(job!);
          }
          changed = true;
        }
      }
    } else {
      ForgetAngle();
    }
    changed |= SetCutting(cutting);
    if (changed)
      MarkDirty(redraw);
  }

  private void Complete(MachiningJob job) {
    ItemStack? result = Stack(job.Output, job.Count);
    if (result is null) {
      Api.Logger.Warning(
        "[exlib] {0} job output '{1}' names no item or block; the cut produced nothing.",
        Block?.Code?.Path ?? "machine tool",
        job.Output
      );
      _joules = 0d;
      _turns = 0d;
      ForgetAngle();
      return;
    }
    if (Inventory[WorkSlot].Itemstack is { } blank) {
      ExItems.CarryHeat(Api.World, blank, result);
      Grades.Carry(blank, result);
    }
    Inventory[WorkSlot].Itemstack = result;
    Inventory[WorkSlot].MarkDirty();
    foreach (MachiningByproduct byproduct in job.Byproducts)
      if (Stack(byproduct.Code, byproduct.Count) is { } chips)
        PutInChips(chips);
    if (MachineToolWear.Apply(Inventory[ToolSlot], job.Wear) is { } spent)
      PutInChips(spent);
    _piece = result.Collectible.Code.ToString();
    _step = CurrentJob().Step?.Step;
    _diagram = null;
    _joules = 0d;
    _turns = 0d;
    _turned = false;
    ForgetAngle();
    OnJobDone(job);
  }

  /// <summary>Called on the server once a job's output is in the work slot, after its byproducts, the tool's wear and
  /// the piece, step and diagram state are settled, and before the tick marks the entity dirty. The base does
  /// nothing.</summary>
  /// <param name="job">The job that finished.</param>
  protected virtual void OnJobDone(MachiningJob job) { }

  /// <summary>Called on the server once the cut reaches its job's <see cref="MachiningJob.TurnAt"/> with the piece not
  /// turned over, before the tick marks the entity dirty. The base does nothing.</summary>
  /// <param name="job">The job that stopped.</param>
  protected virtual void OnTurnDue(MachiningJob job) { }

  /// <summary>How far along the mounted job's clip the machine is drawn, for the pose of the element a piece's anchor
  /// names as its <see cref="MachineAnchor.Parent"/>. The base reads the synced progress; a machine that draws the clip
  /// at another frame answers that one.</summary>
  /// <returns>0 to 1, the clip's first frame to its last.</returns>
  protected virtual float PieceFraction => MountClip?.Fraction ?? 0f;

  /// <summary>The frames of a clip of the machine's shape.</summary>
  /// <param name="clip">Animation code.</param>
  /// <returns>0 when the block's shape cannot be read or has no such clip.</returns>
  protected int ClipFrames(string clip) {
    if (_framesOf != Block) {
      _frames.Clear();
      _framesOf = Block;
    }
    if (_frames.TryGetValue(clip, out int frames))
      return frames;
    frames = MachineMotion()?.Frames(clip) ?? 0;
    if (frames > 0)
      _frames[clip] = frames;
    return frames;
  }

  private readonly ConcurrentDictionary<string, int> _frames = new();
  private Block? _framesOf;

  private ShapeMotion? MachineMotion() =>
    Block?.Shape?.Base is { } location
      ? ShapeMotion.Of(location, ShapeAt)
      : null;

  /// <summary>The selection box of the mounted piece for the kind's <see cref="MachineKind.PieceControl"/>: the
  /// hull of the piece's shape under its mount's anchor, or the mount's <see cref="MachineMount.Box"/>, moved as the
  /// mounted job's clip poses the anchor's <see cref="MachineAnchor.Parent"/> element at
  /// <see cref="PieceFraction"/>.</summary>
  /// <param name="controlId">The control's id.</param>
  /// <returns>Voxels of the block's north frame; empty for any other control, a kind with no piece control, an empty
  /// work slot, a piece with no mount entry or a shape that does not resolve.</returns>
  public IReadOnlyList<Cuboidf> ControlBoxesOf(string controlId) {
    if (
      Kind is not { PieceControl: { } control }
      || !string.Equals(control, controlId, StringComparison.Ordinal)
      || Inventory[WorkSlot].Itemstack is not { Collectible: { } } piece
      || Api is null
    )
      return [];
    if (
      MountingOf(Inventory[WorkSlot].Itemstack) is not { } mounting
      || AnchorOf(mounting.Seat) is not { } anchor
    )
      return [];
    Cuboidf[] boxes =
      mounting.Boxes is { } declared
        ?
        [
          .. declared.Select(b => new Cuboidf(
            b[0],
            b[1],
            b[2],
            b[3],
            b[4],
            b[5]
          )),
        ]
      : PieceBox(piece, anchor, mounting.Turn, null) is { } hull ? [hull]
      : [];
    if (mounting.Boxes is not null && MirrorAxis is { } axis)
      for (int i = 0; i < boxes.Length; i++)
        boxes[i] = MachineAnchors.Reflected(boxes[i], axis);
    if (
      anchor.Parent is { } parent
      && MountClip is { } mounted
      && MachineMotion() is { } motion
    ) {
      Matrix4x4 pose = motion.Pose(
        MotionState.At(
          mounted.Clip,
          DrivePose.ProgressFrame(PieceFraction, motion.Frames(mounted.Clip))
        ),
        parent
      );
      for (int i = 0; i < boxes.Length; i++)
        boxes[i] = MovingBoxes.Posed(
          Block!,
          (Block as BlockFilledMegastructure)?.StructureAngle ?? 0,
          pose,
          boxes[i]
        );
    }
    return boxes;
  }

  private Cuboidf? PieceBox(
    ItemStack piece,
    MachineAnchor anchor,
    Vector3 rotation,
    Cuboidf? own
  ) {
    string[] hide = HiddenOn(piece);
    return MachinePieceBox.Of(
      hide.Length > 0
        ? MachineToolRenderer.PieceMeshKey(piece, hide)
        : piece.Collectible.Code.ToString(),
      anchor,
      rotation,
      own,
      () =>
        hide.Length > 0 && PieceShape(piece) is { } shape
          ? ExShapeElements.Without(shape, hide)
          : PieceShape(piece)
    );
  }

  private Shape? MachineShape() =>
    Block?.Shape?.Base is { } location ? ShapeAt(location) : null;

  private Shape? PieceShape(ItemStack piece) =>
    (
      piece.Class == EnumItemClass.Item ? piece.Item?.Shape : piece.Block?.Shape
    )?.Base
      is { } location
      ? ShapeAt(location)
      : null;

  private Shape? ShapeAt(AssetLocation location) =>
    Shape.TryGet(
      Api,
      location
        .Clone()
        .WithPathPrefixOnce("shapes/")
        .WithPathAppendixOnce(".json")
    );

  private ItemStack? Stack(string code, int count) {
    var location = new AssetLocation(code);
    CollectibleObject? collectible =
      (CollectibleObject?)Api.World.GetItem(location)
      ?? Api.World.GetBlock(location);
    return collectible is null ? null : new ItemStack(collectible, count);
  }

  private bool ChipsAccept(IReadOnlyList<MachiningByproduct> byproducts) {
    if (byproducts.Count == 0)
      return true;
    string code = byproducts[0].Code;
    if (
      byproducts.Any(b =>
        !string.Equals(b.Code, code, StringComparison.OrdinalIgnoreCase)
      ) || Stack(code, 1) is not { } one
    )
      return false;
    return ChipsRoom(one, byproducts.Sum(b => b.Count));
  }

  private bool ChipsRoom(ItemStack stack, int count) {
    ItemStack? held = Inventory[ChipsSlot].Itemstack;
    if (held is null)
      return count <= stack.Collectible.MaxStackSize;
    return held.Collectible.Equals(stack.Collectible)
      && held.StackSize + count <= held.Collectible.MaxStackSize;
  }

  private void PutInChips(ItemStack stack) {
    ItemSlot chips = Inventory[ChipsSlot];
    if (!ChipsRoom(stack, stack.StackSize)) {
      Api.World.SpawnItemEntity(stack, Pos.ToVec3d().Add(0.5, 1.0, 0.5));
      return;
    }
    if (chips.Empty)
      chips.Itemstack = stack;
    else
      chips.Itemstack.StackSize += stack.StackSize;
    chips.MarkDirty();
  }

  #endregion

  #region Block info

  private static string NameOf(string key, string fallback) =>
    Lang.GetIfExists(key + fallback) ?? fallback;

  private bool MadeHere(ItemStack piece) =>
    MachineJobs.Any(j => j.Makes(piece));

  /// <summary>The lang key of the info line for a finished piece, which takes the piece's name as <c>{0}</c>.</summary>
  protected virtual string DoneInfoKey => "exlib:machine-tool-info-done";

  /// <summary>The lang key of the info line for a piece waiting to be turned over, which takes the piece's name as
  /// <c>{0}</c>.</summary>
  protected virtual string TurnInfoKey => "exlib:machine-tool-info-turn";

  /// <summary>The lang key of the info line for a chips slot that has no room for the job's byproducts; it takes no
  /// values.</summary>
  protected virtual string ChipsInfoKey => "exlib:machine-tool-info-chips";

  /// <summary>The lang key of the info line for a chips slot that holds another item than the job's byproducts, which
  /// takes that item's name as <c>{0}</c>.</summary>
  protected virtual string OtherChipsInfoKey =>
    "exlib:machine-tool-info-chips-other";

  private (string Key, object[] Args) ChipsEntry(MachiningJob job) =>
    Inventory[ChipsSlot].Itemstack is { Collectible: not null } held
    && Stack(job.Byproducts[0].Code, 1) is { } own
    && !held.Collectible.Equals(own.Collectible)
      ? (OtherChipsInfoKey, [ForeignAsk.NameOf(held)])
      : (ChipsInfoKey, []);

  /// <summary>The block-info line for the mounted piece: the step and its percent, or its stroke count on a stroke job, that it waits to be turned over, why the machine will not cut it, that it is a finished piece to take out, or that no job takes it here.
  /// A machine not cutting is judged against the drive of the last cut tick: a missing drive reads as no drive, a standing one that gives torque as overloaded.
  /// With the work slot empty and the drive turning at the last cut tick, it names what the machine waits for: a piece, a tool
  /// when none is fitted, and the feed control held on a held kind.</summary>
  /// <returns>The line, or null when the block names no kind, the work slot is empty and the drive stands, the piece's
  /// item does not resolve, or the block's <c>infoLines</c> do not declare the line's key.</returns>
  public string? InfoLine() =>
    InfoEntry() is { } entry && InfoLines.Writes(this, entry.Key)
      ? Lang.Get(entry.Key, entry.Args)
      : null;

  private (string Key, object[] Args)? InfoEntry() {
    if (Kind is not { } kind)
      return null;
    ItemStack? held = Inventory[WorkSlot].Itemstack;
    if (held is null)
      return WaitsFor() is { } wants
        ? (
          "exlib:machine-tool-info-empty",
          [string.Join(", ", wants.Select(want => Lang.Get(want)))]
        )
        : null;
    // A piece whose item did not resolve has no name to print.
    if (held.Collectible is null)
      return null;

    (MachiningJob? job, MachineKindStep? step) = CurrentJob();
    if (job is null || step is null)
      return (
        MadeHere(held) ? DoneInfoKey : "exlib:machine-tool-info-nojob",
        [ForeignAsk.NameOf(held)]
      );

    MachineCutVerdict verdict = _running
      ? _verdict
      : Evaluate(job, kind, step, _driven ? 1f : 0f, _driveNm);
    return verdict switch {
      MachineCutVerdict.NoTool => ("exlib:machine-tool-info-notool", []),
      MachineCutVerdict.WrongTool => (
        "exlib:machine-tool-info-wrongtool",
        [NameOf("exlib:machine-tool-kind-", step.Tooling)]
      ),
      MachineCutVerdict.TierShort => (
        "exlib:machine-tool-info-tier",
        [job.MinTier]
      ),
      MachineCutVerdict.NoFixture => (
        "exlib:machine-tool-info-nofixture",
        [string.Join(" / ", DiagramsNeeded())]
      ),
      MachineCutVerdict.ChipsFull => ChipsEntry(job),
      MachineCutVerdict.NoDrive => ("exlib:machine-tool-info-nodrive", []),
      MachineCutVerdict.Overloaded => ("exlib:machine-tool-info-overload", []),
      MachineCutVerdict.TurnDue => (TurnInfoKey, [ForeignAsk.NameOf(held)]),
      _ => (
        (
          _running ? "exlib:machine-tool-info-cutting"
          : kind.Feed == MachineFeed.Held ? "exlib:machine-tool-info-held"
          : "exlib:machine-tool-info-stopped"
        )
          + (
            job.Strokes is null ? ""
            : job.Teeth is null ? "-strokes"
            : "-teeth"
          ),
        job.Strokes is int strokes
          ?
          [
            NameOf("exlib:machine-step-", step.Step),
            job.Teeth is int teeth
              ? StrokesDone * teeth / strokes
              : StrokesDone,
            job.Teeth ?? strokes,
          ]
          : [NameOf("exlib:machine-step-", step.Step), (int)(Progress * 100d)]
      ),
    };
  }

  /// <summary>What the machine waits for while its work slot is empty and its drive turned at the last cut tick.</summary>
  /// <returns>The lang keys of a piece, of a tool when none is fitted and of the feed control held on a held kind, in
  /// that order; null when the work slot holds a piece, the drive stands or the block names no kind.</returns>
  internal IReadOnlyList<string>? WaitsFor() {
    if (!_driven || !Inventory[WorkSlot].Empty || Kind is not { } kind)
      return null;
    List<string> wants = ["exlib:machine-tool-wait-piece"];
    if (!HasTool)
      wants.Add("exlib:machine-tool-wait-tool");
    if (kind.Feed == MachineFeed.Held)
      wants.Add("exlib:machine-tool-wait-hold");
    return wants;
  }

  /// <summary>The block-info line of the drive at the last cut tick: its speed and the torque the rest of the run
  /// has to spare.</summary>
  /// <returns>The line, or null when the drive stood at the last cut tick, the block names no kind, or the block's
  /// <c>infoLines</c> do not declare the line's key.</returns>
  internal string? DriveLine() =>
    _driven
    && Kind is not null
    && InfoLines.Writes(this, ExlibLang.MachineToolInfoDrive)
      ? Lang.Get(
        ExlibLang.MachineToolInfoDrive,
        ExMeasure.Speed(_driveRadS),
        MathF.Round(_driveNm)
      )
      : null;

  private static float Rpm(float radPerSecond) => radPerSecond * 30f / MathF.PI;

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    string? line = InfoLine();
    if (line != null)
      dsc.AppendLine(line);
    string? drive = DriveLine();
    if (drive != null)
      dsc.AppendLine(drive);
  }

  #endregion
}
