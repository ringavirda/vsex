using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Networks.Energy.Shafts;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;

/// <summary>The water at a breast wheel's intake.</summary>
public enum IntakeWater {
  /// <summary>No liquid water, or the wheel takes none.</summary>
  None,

  /// <summary>Plain water that does not run.</summary>
  Standing,

  /// <summary>Running plain water only.</summary>
  Plain,

  /// <summary>Rapid water only.</summary>
  Rapid,

  /// <summary>Rapid water and running plain water.</summary>
  Mixed,
}

/// <summary>
/// Block entity for <see cref="BlockBreastWheel"/>: the producer of the drive law at the port filler on the "mpshaft"
/// run, with standing torque and inertia reflected by the rim gearing's ratio, on the physical scale (k = 1,000).
/// </summary>
[BlockEntityRegister]
public class BlockEntityBreastWheel
  : BlockEntity,
    IMpEnergyProducer,
    IMpEnergyStorage,
    IMpEnergyConsumer,
    IMpEnergySegment,
    IMotionSource {
  private const float Gravity = 9.81f;

  // Weight density of water, rho g (N/m^3).
  private const float WaterWeight = 9810f;

  private const int TickMs = 1000;

  /// <summary>The most of a bucket the water fills, the rest spilling: two-thirds.</summary>
  public const float BucketFillLimit = 2f / 3f;

  private const int TraceLimit = 256;

  /// <summary>Notches of the sluice from shut to full open.</summary>
  public const int SluiceNotches = 4;

  // Source cells' feeding wheels' positions, by world.
  private static readonly ConditionalWeakTable<
    IWorldAccessor,
    Dictionary<BlockPos, HashSet<BlockPos>>
  > Feeders = new();

  private readonly List<BlockPos> _sources = [];

  private int _springless;
  private int _plainRuns;
  private bool _standing;
  private string? _tail;

  // WheelRevs as CheckWater last marked it dirty, the client's copy.
  private float _sentRevs;
  private MpDriveShare _sentShare;
  private float _sentSettle = float.NaN;

  private bool _pinionJoined;

  private readonly BEBehaviorMotion _motion;
  private readonly ExSoundLoop _turn = LineSounds.WheelTurn();
  private readonly ExSoundLoop _water = LineSounds.WheelWater();
  private readonly BEBehaviorTurningParts _turning;

  private MpSegmentReading? _reading;

  /// <summary>True once the player has finished the construction stages.</summary>
  public bool IsConstructed => StructureStanding.Of(this).IsBuilt;

  /// <summary>True once the rim gearing stage is paid, which is when the port joins the pinion shaft to the
  /// run.</summary>
  public bool PinionFitted =>
    StructureStanding.Of(this).Reached(BreastwheelLayout.Stages.Pinion);

  public BlockEntityBreastWheel() {
    _turning = new BEBehaviorTurningParts(this);
    _turning.UseParts([]);
    Behaviors.Add(_turning);
    _motion = new BEBehaviorMotion(this);
    Behaviors.Add(_motion);
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    _motion.Drive(new MotionSetup { State = Turned });
    _motion.WarmStages();
    // A world can hold a wheel whose block this version does not register; it stands still.
    if (Block is not BlockBreastWheel)
      return;
    if (api.Side == EnumAppSide.Server && PinionFitted) {
      _pinionJoined = true;
      RebuildRun();
    }
    if (api.Side == EnumAppSide.Server)
      RegisterGameTickListener(_ => CheckWater(), TickMs);
    else {
      RebuildWater();
      RegisterGameTickListener(_ => Hear(), HearMs);
    }
  }

  private const int HearMs = 50;

  // The wheel's own turning by the speed of its rim, and the water by the sluice while it is let on; both from the
  // port's cell.
  private void Hear() {
    BlockPos hub = ((BlockBreastWheel)Block).PortCell(Pos);
    bool built = IsConstructed;
    _turn.Follow(
      Api,
      hub,
      built ? _turning.SpeedRadS(0) / Ratio : 0f,
      LineSounds.NominalRadS
    );
    _water.Volume = LineSounds.WheelWaterVolume * Sluice;
    _water.Update(Api, hub, built && WaterLetOn);
  }

  /// <summary>The angle in rad the <c>turn</c> clip is drawn at, as turns of the wheel over the turns in one cycle of the
  /// clip: the run's signed, unwrapped angle at the port over the rim gearing's ratio, signed so the clip advances while
  /// the wheel drives; 0 on the server.</summary>
  internal float ClipAngleRad() =>
    (float)(DriveSense * _turning.NodeAngleRad(0) / (Ratio * TurnsPerCycle));

  private int TurnsPerCycle => (Block as BlockBreastWheel)?.TurnsPerCycle ?? 1;

  // Frames of the turn clip to one turn of the wheel.
  private const int FramesPerTurn = 30;

  private const float SluiceFramesPerSecond = 30f;

  // The sluice clip's frame when the client last took a new notch, and the time then in ms.
  private float _sluiceFrom;
  private long _sluiceSince;

  private static readonly MotionState Rest = new([]);

  /// <summary>Rest: no box of the wheel moves.</summary>
  public MotionState? Motion => Rest;

  // What Turned answers, filled in place so a frame allocates nothing: main thread, read before the next call.
  private readonly MotionClip[] _clips = new MotionClip[2];
  private MotionState? _drawn;

  private MotionState Turned() {
    float cycles = ClipAngleRad() / GameMath.TWOPI;
    _clips[0] = new(
      BreastWheelClips.TurnClip,
      (cycles - MathF.Floor(cycles)) * TurnsPerCycle * FramesPerTurn
    );
    _clips[1] = new(BreastWheelClips.SluiceClip, SluiceFrame());
    return _drawn ??= new MotionState(_clips);
  }

  // Travels to the notch's keyframe; a wheel read before it is initialised stands there at once.
  private float SluiceFrame() {
    float to = BreastWheelClips.SluiceFrames[Notch];
    float travel =
      (Api.World.ElapsedMilliseconds - _sluiceSince)
      * SluiceFramesPerSecond
      / 1000f;
    return _sluiceFrom + Math.Clamp(to - _sluiceFrom, -travel, travel);
  }

  private void Unregister() {
    _turn.Dispose();
    _water.Dispose();
  }

  /// <summary>Streams the pentrough takes, 0 or more: each source cell of the water at its intake is one, up to the
  /// blocks of breadth holding rapid water; a source cell shared with other pentroughs counts 1/n and a plain
  /// run counts <see cref="IiexConfig.BreastWheelPlainRunShare"/>. Zero while the wheel is incomplete or its tail
  /// race is blocked.</summary>
  public float Streams { get; set; }

  /// <summary>The water standing at the intake, read by the last <see cref="CheckWater"/>; the client derives it
  /// from the synced tree.</summary>
  public IntakeWater Intake { get; private set; }

  /// <summary>Notch of the sluice, 0 (shut) to <see cref="SluiceNotches"/> (full open); a fresh wheel is
  /// shut.</summary>
  public int Notch { get; internal set; }

  /// <summary>Opening of the sluice, 0 (shut) to 1 (full open).</summary>
  public float Sluice => (float)Notch / SluiceNotches;

  /// <summary>True when every cell of the tail race's mouth is solid; read by the last <see cref="CheckWater"/>
  /// of a built wheel.</summary>
  public bool TailRaceBlocked { get; private set; }

  /// <summary>True while water is let on: streams reach the pentrough, the sluice is open and the tail race is
  /// clear. The client derives it from the synced tree.</summary>
  public bool WaterLetOn => Streams > 0f && Notch > 0 && !TailRaceBlocked;

  /// <summary>Element path of the water groups: the pool, the water sheet, the tail water and the spill. They are
  /// drawn in the chunk's liquid pass, never by the animator.</summary>
  public const string WaterElements = "Water/*";

  /// <summary>Height of the water standing at the intake above the pentrough row's floor, in voxels; 0 when the
  /// wheel is incomplete or no intake cell holds water; a blocked tail race leaves it standing. The client derives
  /// it from the synced tree.</summary>
  public float IntakeSurface { get; private set; }

  // What the water mesh was built for, null before the first build.
  private BreastWheelWaterMesh.Draw? _waterDrawn;

  private MeshData? _waterMesh;

  private BreastWheelWaterMesh.Draw WaterDraw =>
    new(Notch, WaterLetOn, IntakeSurface, Intake);

  private void RebuildWater() {
    if (Block is not BlockBreastWheel)
      return;
    BreastWheelWaterMesh.Draw draw = WaterDraw;
    _waterDrawn = draw;
    _waterMesh =
      (draw.LetOn || draw.Surface > 0f) && Api is ICoreClientAPI capi
        ? BreastWheelWaterMesh.Build(capi, Block, draw)
        : null;
  }

  /// <summary>Adds the water to the chunk's liquid pass: the pool while the intake holds a liquid, the rest while
  /// water is let on.</summary>
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tessThreadTesselator
  ) {
    if (_waterMesh is { } water)
      mesher.AddMeshData(water);
    return base.OnTesselation(mesher, tessThreadTesselator);
  }

  /// <summary>How many other wheels share the most shared source cell this wheel's streams trace to; 0 when none is
  /// shared.</summary>
  public int SharedWith { get; private set; }

  /// <summary>Turns of the wheel a second, from the run's speed at the port over the ratio; 0 at rest and while the
  /// wheel is not built.</summary>
  public float WheelRevs { get; private set; }

  /// <summary>Turns of the wheel a second the run is settling to, from its settling speed at the port over the ratio;
  /// NaN while the run has none to give, 0 with no port.</summary>
  public float SettleRevs { get; private set; } = float.NaN;

  /// <summary>Torque (N*m) at the port that this wheel bears of the run's load: all of it when nothing else drives the
  /// run, else its part of <see cref="LineShare"/>; 0 while the wheel is not built or its water gives nothing.</summary>
  public float PortLoadNm => LineShare.ShareNm;

  /// <summary>How the wheel and the run's other drives share its load, at the port; none while the wheel is not
  /// built.</summary>
  public MpDriveShare LineShare { get; private set; }

  /// <summary>The most torque (N*m) the wheel gives at the port at its present water: the stall plateau.</summary>
  public float MostTorqueNm => DriveTorque(0f);

  /// <summary>Moves the sluice <paramref name="steps"/> notches, within shut and full open.</summary>
  public void TurnSluice(int steps) {
    int notch = Math.Clamp(Notch + steps, 0, SluiceNotches);
    if (notch == Notch)
      return;
    Notch = notch;
    MarkDirty();
    if (Api is { Side: EnumAppSide.Server } api)
      ExSounds.PlayAt(
        api.World,
        Pos,
        LineSounds.SluiceNotchClip,
        null,
        false,
        LineSounds.OneShotRange,
        LineSounds.SluiceNotchVolume
      );
  }

  /// <summary>Reads the water at the intake: the source cells of the rapid water led to the pentrough, counted once
  /// each, and the tail race's mouth; lays tail water in the mouth's middle cell while water is let on. A wheel
  /// that is incomplete or whose mouth is solid on every cell takes no water. Runs every second on the
  /// server.</summary>
  internal void CheckWater() {
    string? tail = _tail;
    (
      float streams,
      bool blocked,
      int shared,
      float revs,
      float settle,
      IntakeWater intake,
      float surface
    ) = (
      Streams,
      TailRaceBlocked,
      SharedWith,
      _sentRevs,
      _sentSettle,
      Intake,
      IntakeSurface
    );
    ReadWater();
    KeepTail((BlockBreastWheel)Block, Api.World.BlockAccessor);
    SamplePort();
    if (
      streams != Streams
      || blocked != TailRaceBlocked
      || shared != SharedWith
      || intake != Intake
      || surface != IntakeSurface
      || tail != _tail
      || MathF.Abs(revs - WheelRevs) > 0.02f * MathF.Max(revs, WheelRevs)
      || float.IsNaN(settle) != float.IsNaN(SettleRevs)
      || MathF.Abs(settle - SettleRevs) > 0.02f * MathF.Max(settle, SettleRevs)
      || _sentShare.Others != LineShare.Others
      || _sentShare.Against != LineShare.Against
      || Differs(_sentShare.ShareNm, LineShare.ShareNm)
      || Differs(_sentShare.LoadNm, LineShare.LoadNm)
      || Differs(_sentShare.MostNm, LineShare.MostNm)
    ) {
      _sentShare = LineShare;
      _sentRevs = WheelRevs;
      _sentSettle = SettleRevs;
      MarkDirty();
    }
  }

  private static bool Differs(float sent, float now) =>
    MathF.Abs(sent - now) > 0.02f * MathF.Max(sent, now);

  private void ReadWater() {
    var wheel = (BlockBreastWheel)Block;
    IBlockAccessor accessor = Api.World.BlockAccessor;
    Streams = 0f;
    Intake = IntakeWater.None;
    IntakeSurface = 0f;
    SharedWith = 0;
    _springless = 0;
    _plainRuns = 0;
    _standing = false;
    if (!IsConstructed) {
      TailRaceBlocked = false;
      Share([]);
      return;
    }
    IReadOnlyList<BlockPos> mouth = wheel.MouthCells(Pos);
    TailRaceBlocked = mouth.All(c =>
      accessor.GetBlock(c, BlockLayersAccess.SolidBlocks).Id != 0
    );
    IntakeSurface = ReadSurface(wheel, accessor);
    if (TailRaceBlocked) {
      Share([]);
      return;
    }
    ReadIntake(wheel, accessor);
    float rapid =
      _springless
      + _sources.Sum(s => 1f / Feeders.GetOrCreateValue(Api.World)[s].Count);
    Streams = rapid + _plainRuns * IiexValues.BreastWheelPlainRunShare;
    Intake =
      rapid > 0f ? (_plainRuns > 0 ? IntakeWater.Mixed : IntakeWater.Rapid)
      : _plainRuns > 0 ? IntakeWater.Plain
      : _standing ? IntakeWater.Standing
      : IntakeWater.None;
    SharedWith =
      _sources.Count == 0
        ? 0
        : _sources.Max(s => Feeders.GetOrCreateValue(Api.World)[s].Count) - 1;
  }

  // The highest liquid at the intake: a back cell stands at 2 voxels a level, a top cell one block higher. A level
  // is vanilla's flat height for it (level/8 of a block, where water meets a block with no liquid).
  private float ReadSurface(BlockBreastWheel wheel, IBlockAccessor accessor) {
    IReadOnlyList<BlockPos> cells = wheel.IntakeCells(Pos);
    int breadth = cells.Count / 2;
    float top = 0f;
    for (int i = 0; i < cells.Count; i++) {
      Block fluid = accessor.GetBlock(cells[i], BlockLayersAccess.Fluid);
      if (!IsWater(fluid))
        continue;
      float height = (i < breadth ? 0 : 16) + 2 * fluid.LiquidLevel;
      top = MathF.Max(top, height);
    }
    return top == 0f ? 0f : Math.Clamp(top, MinSurface, MaxSurface);
  }

  private const float MinSurface = 2.1f;

  private const float MaxSurface = 17.9f;

  private static bool IsRapid(Block block) =>
    block.Code?.FirstCodePart() == "rapidwater";

  private void ReadIntake(BlockBreastWheel wheel, IBlockAccessor accessor) {
    var sources = new SortedSet<BlockPos>(SourceOrder.Instance);
    var visited = new HashSet<BlockPos>();
    foreach (BlockPos cell in wheel.IntakeCells(Pos)) {
      if (
        visited.Contains(cell)
        || !IsRapid(accessor.GetBlock(cell, BlockLayersAccess.Fluid))
      )
        continue;
      List<BlockPos> found = Trace(accessor, cell, visited);
      if (found.Count == 0)
        _springless++;
      sources.UnionWith(found);
    }
    int cap = RapidBreadth(wheel, accessor);
    _springless = Math.Min(_springless, cap);
    int room = cap - _springless;
    Share(sources.Take(room));
    CountPlain(wheel, accessor);
  }

  // Blocks of breadth whose back or top cell holds rapid water.
  private int RapidBreadth(BlockBreastWheel wheel, IBlockAccessor accessor) {
    IReadOnlyList<BlockPos> cells = wheel.IntakeCells(Pos);
    int breadth = cells.Count / 2;
    int blocks = 0;
    for (int i = 0; i < breadth; i++)
      if (
        IsRapid(accessor.GetBlock(cells[i], BlockLayersAccess.Fluid))
        || IsRapid(
          accessor.GetBlock(cells[i + breadth], BlockLayersAccess.Fluid)
        )
      )
        blocks++;
    return blocks;
  }

  private sealed class SourceOrder : IComparer<BlockPos> {
    public static readonly SourceOrder Instance = new();

    public int Compare(BlockPos? a, BlockPos? b) {
      int x = a!.X.CompareTo(b!.X);
      if (x != 0)
        return x;
      int y = a.Y.CompareTo(b.Y);
      return y != 0 ? y : a.Z.CompareTo(b.Z);
    }
  }

  private static bool IsPlain(Block block) =>
    block.Code?.FirstCodePart() is "water" or "realisticwater"
    && block.IsLiquid();

  private static bool IsWater(Block block) =>
    IsPlain(block) || (IsRapid(block) && block.IsLiquid());

  // One run for each block of breadth whose back or top cell holds running plain water and neither holds rapid.
  private void CountPlain(BlockBreastWheel wheel, IBlockAccessor accessor) {
    IReadOnlyList<BlockPos> cells = wheel.IntakeCells(Pos);
    int breadth = cells.Count / 2;
    for (int i = 0; i < breadth; i++) {
      Block back = accessor.GetBlock(cells[i], BlockLayersAccess.Fluid);
      Block top = accessor.GetBlock(
        cells[i + breadth],
        BlockLayersAccess.Fluid
      );
      _standing |= IsPlain(back) || IsPlain(top);
      if (IsRapid(back) || IsRapid(top))
        continue;
      if (IsRunning(back) || IsRunning(top))
        _plainRuns++;
    }
  }

  private static bool IsRunning(Block block) =>
    IsPlain(block) && block.Code.SecondCodePart() != "still";

  private static bool IsSourceCell(Block block) =>
    IsRapid(block) && block.LiquidLevel == 7;

  // Walks the rapid water connected to start, TraceLimit cells at most; returns every source cell found, a source
  // cell being rapid water at level 7.
  private static List<BlockPos> Trace(
    IBlockAccessor accessor,
    BlockPos start,
    HashSet<BlockPos> visited
  ) {
    var queue = new Queue<BlockPos>();
    var seen = 0;
    var sources = new List<BlockPos>();
    visited.Add(start);
    queue.Enqueue(start);
    while (queue.Count > 0 && seen < TraceLimit) {
      BlockPos at = queue.Dequeue();
      seen++;
      if (IsSourceCell(accessor.GetBlock(at, BlockLayersAccess.Fluid)))
        sources.Add(at);
      foreach (BlockFacing face in BlockFacing.ALLFACES) {
        BlockPos next = at.AddCopy(face);
        if (
          !visited.Contains(next)
          && IsRapid(accessor.GetBlock(next, BlockLayersAccess.Fluid))
        ) {
          visited.Add(next);
          queue.Enqueue(next);
        }
      }
    }
    return sources;
  }

  // Replaces this wheel's claim on source cells with sources.
  private void Share(IEnumerable<BlockPos> sources) {
    var feeders = Feeders.GetOrCreateValue(Api.World);
    foreach (BlockPos source in _sources)
      if (feeders.TryGetValue(source, out var wheels))
        wheels.Remove(Pos);
    _sources.Clear();
    foreach (BlockPos source in sources) {
      if (!feeders.TryGetValue(source, out var wheels))
        feeders[source.Copy()] = wheels = [];
      wheels.Add(Pos.Copy());
      _sources.Add(source.Copy());
    }
  }

  // Lays plain still water in the mouth's middle cell while water is let on and takes it away when it is let off,
  // with the neighbour update that starts the game's spreading; the cell stays the game's once laid.
  private void KeepTail(BlockBreastWheel wheel, IBlockAccessor accessor) {
    BlockPos cell = wheel.MouthMiddle(Pos);
    if (accessor.GetChunkAtBlockPos(cell) == null)
      return;
    bool want = Flow > 0f;
    if (_tail != null) {
      if (!want)
        TakeTail(accessor, cell);
      else if (!HoldsTail(accessor, cell))
        _tail = null;
      return;
    }
    if (!want)
      return;
    Block fluid = accessor.GetBlock(cell, BlockLayersAccess.Fluid);
    if (
      accessor.GetBlock(cell, BlockLayersAccess.SolidBlocks).Id != 0
      || (fluid.Id != 0 && (!IsWater(fluid) || fluid.LiquidLevel >= 7))
    )
      return;
    accessor.SetBlock(
      Api.World.GetBlock(new AssetLocation("game:water-still-7")).Id,
      cell,
      BlockLayersAccess.Fluid
    );
    accessor.TriggerNeighbourBlockUpdate(cell);
    _tail = "water";
  }

  // The game recodes a laid still-7 to a flowing code once it spreads, so the tail is told by its first code part
  // and level.
  private bool HoldsTail(IBlockAccessor accessor, BlockPos cell) {
    Block fluid = accessor.GetBlock(cell, BlockLayersAccess.Fluid);
    return fluid.Code?.FirstCodePart() == _tail && fluid.LiquidLevel == 7;
  }

  private void TakeTail(IBlockAccessor accessor, BlockPos cell) {
    if (HoldsTail(accessor, cell)) {
      accessor.SetBlock(0, cell, BlockLayersAccess.Fluid);
      accessor.TriggerNeighbourBlockUpdate(cell);
    }
    _tail = null;
  }

  private void SamplePort() {
    BEBehaviorBreastWheelPort? port = IsConstructed
      ? Api
        .World.BlockAccessor.GetBlockEntity(
          ((BlockBreastWheel)Block).PortCell(Pos)
        )
        ?.GetBehavior<BEBehaviorBreastWheelPort>()
      : null;
    if (port == null) {
      WheelRevs = 0f;
      SettleRevs = 0f;
      LineShare = MpDriveShare.None;
      return;
    }
    MpRunReading run = port.ReadRun();
    LineShare = MpRun.ReadDrives(
      port.NetworkSystem,
      NodeKey.Centre(port.Blockentity.Pos)
    );
    WheelRevs = WheelRevsAt(run.SpeedRadS);
    float settle = run.SettlingSpeedRadS;
    SettleRevs = float.IsFinite(settle) ? WheelRevsAt(settle) : float.NaN;
  }

  /// <summary>Turns of the wheel a second when the run at the port turns at <paramref name="portRadS"/>: the port
  /// speed over the rim gearing's ratio.</summary>
  /// <param name="portRadS">The run's speed at the port in rad/s, either sense.</param>
  public float WheelRevsAt(float portRadS) =>
    MathF.Abs(portRadS) / Ratio / MathF.Tau;

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    tree.SetInt(
      BreastWheelClips.SluiceKey,
      BreastWheelClips.SluiceFrames[Notch]
    );
    tree.SetFloat("streams", Streams);
    tree.SetInt("intakeWater", (int)Intake);
    tree.SetFloat("intakeSurface", IntakeSurface);
    tree.SetBool("tailBlocked", TailRaceBlocked);
    tree.SetInt("sharedWith", SharedWith);
    tree.SetFloat(BreastWheelClips.WheelRevsKey, WheelRevs);
    tree.SetFloat("settleRevs", SettleRevs);
    tree.SetFloat("portLoad", LineShare.ShareNm);
    tree.SetFloat("lineLoad", LineShare.LoadNm);
    tree.SetFloat("lineMost", LineShare.MostNm);
    tree.SetInt("lineOthers", LineShare.Others);
    tree.SetInt("lineAgainst", LineShare.Against);
    tree.SetFloat("portStrain", Strain);
    tree.SetString("tailWater", _tail ?? "");
    tree.SetBool("jammed", Jammed);
    if (_reading is { } reading)
      reading.WriteTo(tree);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    int frame = tree.GetInt(BreastWheelClips.SluiceKey);
    int notch = Array.IndexOf(
      BreastWheelClips.SluiceFrames,
      BreastWheelClips.SluiceFrames.MinBy(f => Math.Abs(f - frame))
    );
    if (Api is ICoreClientAPI && notch != Notch) {
      _sluiceFrom = SluiceFrame();
      _sluiceSince = Api.World.ElapsedMilliseconds;
    }
    Notch = notch;
    Streams = tree.GetFloat("streams");
    Intake = (IntakeWater)tree.GetInt("intakeWater");
    IntakeSurface = tree.GetFloat("intakeSurface");
    TailRaceBlocked = tree.GetBool("tailBlocked");
    SharedWith = tree.GetInt("sharedWith");
    WheelRevs = tree.GetFloat(BreastWheelClips.WheelRevsKey);
    SettleRevs = tree.GetFloat("settleRevs", float.NaN);
    LineShare = new MpDriveShare(
      tree.GetInt("lineOthers"),
      tree.GetInt("lineAgainst"),
      tree.GetFloat("portLoad"),
      tree.GetFloat("lineLoad"),
      tree.GetFloat("lineMost")
    );
    Strain = tree.GetFloat("portStrain");
    _tail = tree.GetString("tailWater") is { Length: > 0 } tail ? tail : null;
    Jammed = tree.GetBool("jammed");
    _reading = MpSegmentReading.TryReadFrom(tree, out var reading)
      ? reading
      : null;
    if (Api is ICoreClientAPI && _waterDrawn != WaterDraw) {
      RebuildWater();
      Api.World.BlockAccessor.MarkBlockDirty(Pos);
    }
  }

  /// <summary>The main-size port's size class on the "mpshaft" run.</summary>
  public MpShaftSize Size => MpShaftSize.Main;

  /// <summary>Working torque (N*m) the port carries without taking set: the cast main shaft's.</summary>
  public float RatingNm => IiexValues.ShaftRatingNm;

  // The wheel's standing torque is read once through IMpEnergyConsumer.
  float IMpEnergySegment.StandingNm => 0f;

  /// <summary>Torsional stiffness (N*m per rad) of the port to its neighbour: the cast main shaft's.</summary>
  public float StiffnessNmPerRad =>
    BlockEntityCastIronShaft.StiffnessNmPerRadValue;

  /// <summary>Accumulated permanent set of the port as a fraction of failure, 0 to 1; saved with the block.</summary>
  public float Strain { get; set; }

  /// <summary>Keeps the port's reading for the block info and sends it to the clients.</summary>
  public void StoreReading(MpSegmentReading reading) {
    _reading = reading;
    MarkDirty();
  }

  /// <summary>True while the port stands in a run held at rest by a ring that cannot turn; saved with the block and
  /// sent to clients.</summary>
  public bool Jammed { get; private set; }

  /// <summary>Keeps whether the run is jammed for the block info and sends it to the clients when it changed.</summary>
  public void StoreJammed(bool jammed) {
    if (jammed == Jammed)
      return;
    Jammed = jammed;
    MarkDirty();
  }

  private bool Large => Block?.Variant?["size"] == "large";

  private float Pick(float normal, float large) => Large ? large : normal;

  private float Diameter =>
    Pick(
      IiexValues.BreastWheelNormalDiameter,
      IiexValues.BreastWheelLargeDiameter
    );

  private float Ratio =>
    Pick(IiexValues.BreastWheelNormalRatio, IiexValues.BreastWheelLargeRatio);

  private float Mass =>
    Pick(IiexValues.BreastWheelNormalMass, IiexValues.BreastWheelLargeMass);

  /// <summary>Rated speed (rad/s) of the port: the rim speed over the wheel's radius, times the ratio.</summary>
  public float RatedPortSpeed =>
    Pick(
      IiexValues.BreastWheelNormalRimSpeed,
      IiexValues.BreastWheelLargeRimSpeed
    )
    / (Diameter / 2f)
    * Ratio;

  /// <summary>Water (m^3/s) the wheel takes: the streams the sluice lets on, up to what its breadth holds.</summary>
  public float Flow => FlowAt(Sluice);

  private float FlowAt(float sluice) =>
    MathF.Min(
      sluice * Streams * IiexValues.BreastWheelStreamFlow,
      Pick(
        IiexValues.BreastWheelNormalBreadth,
        IiexValues.BreastWheelLargeBreadth
      ) * IiexValues.BreastWheelStreamFlow
    );

  /// <summary>Streams the wheel's breadth holds.</summary>
  public float Capacity =>
    Pick(
      IiexValues.BreastWheelNormalBreadth,
      IiexValues.BreastWheelLargeBreadth
    );

  /// <summary>Fraction, 0 to <see cref="BucketFillLimit"/>, of the buckets the water let on fills at the wheel's rim
  /// speed: the flow over the bucket's depth, the clear breadth and the rim speed. The limit at rest with water let
  /// on.</summary>
  public float BucketsFull {
    get {
      float rim = WheelRevs * MathF.Tau * Diameter / 2f;
      return Flow <= 0f ? 0f
        : rim <= 0f ? BucketFillLimit
        : MathF.Min(BucketFillLimit, Flow / (BucketArea * rim));
    }
  }

  // Cross-section (m^2) of the water a full bucket ring carries past: the bucket's depth by its clear breadth.
  private float BucketArea =>
    Pick(
      IiexValues.BreastWheelNormalBucketDepth,
      IiexValues.BreastWheelLargeBucketDepth
    ) * (Capacity - IiexValues.BreastWheelBucketSideClearance);

  /// <summary>Power (W) at the port at the water's flow, after the wheel's useful effect and the rim gearing's
  /// mesh.</summary>
  public float DrivePower => PowerOf(Flow);

  private float PowerOf(float flow) =>
    IiexValues.BreastWheelEfficiency
    * IiexValues.BreastWheelMeshEfficiency
    * WaterWeight
    * flow
    * Pick(IiexValues.BreastWheelNormalFall, IiexValues.BreastWheelLargeFall);

  // Twice the rated torque, but no more than the torque of buckets two-thirds full: the power of the water they
  // carry at the rated rim speed over the rated port speed.
  private float StallTorque => StallTorqueAt(Flow);

  private float StallTorqueAt(float flow) =>
    MathF.Min(
      2f * PowerOf(flow) / RatedPortSpeed,
      PowerOf(
        BucketFillLimit
          * BucketArea
          * Pick(
            IiexValues.BreastWheelNormalRimSpeed,
            IiexValues.BreastWheelLargeRimSpeed
          )
      ) / RatedPortSpeed
    );

  /// <summary>-1 when the wheel's <c>side</c> is north or west, +1 when it is south or east, on both hands: the sign is
  /// that of the breast's side. The wheel turns as the water drives it, about the port's axis, and the run turns
  /// forward about +z or +x.</summary>
  public int DriveSense => Block?.Variant?["side"] is "n" or "w" ? -1 : 1;

  /// <summary>Drive torque (N*m) at the port at <paramref name="speed"/> (rad/s): constant power up to one and a
  /// half times the rated speed, then falling to zero at twice it, and nowhere above the stall torque. The stall
  /// torque is twice the rated torque, or the torque of buckets two-thirds full where that is less. Zero until the
  /// wheel is built.</summary>
  public float DriveTorque(float speed) {
    if (!IsConstructed)
      return 0f;
    return speed <= 0f
      ? StallTorque
      : MathF.Min(StallTorque, WaterTorque(speed));
  }

  // The torque the water's power gives at a speed above 0, the stall aside.
  private float WaterTorque(float speed) {
    float rated = RatedPortSpeed;
    float power = DrivePower;
    if (speed <= 1.5f * rated)
      return power / speed;
    if (speed < 2f * rated)
      return power / (1.5f * rated) * (2f * rated - speed) / (0.5f * rated);
    return 0f;
  }

  /// <summary>Slope of <see cref="DriveTorque"/> against speed (N*m per rad/s): zero on the stall plateau, then
  /// negative.</summary>
  public float DriveSlope(float speed) {
    if (!IsConstructed || speed <= 0f || WaterTorque(speed) >= StallTorque)
      return 0f;
    float rated = RatedPortSpeed;
    if (speed <= 1.5f * rated)
      return -DrivePower / (speed * speed);
    if (speed < 2f * rated)
      return -DrivePower / (0.75f * rated * rated);
    return 0f;
  }

  /// <summary>Rotational inertia (kg*m^2) at the port: 0.8 of the mass at the rim, reflected by the ratio squared. Zero
  /// until the wheel is built.</summary>
  public float Inertia {
    get {
      float radius = Diameter / 2f;
      return IsConstructed
        ? 0.8f * Mass * radius * radius / (Ratio * Ratio)
        : 0f;
    }
  }

  /// <summary>Standing torque (N*m) at the port: the wheel's weight on its journals, reflected by the ratio. Zero
  /// until the wheel is built.</summary>
  public float StandingNm =>
    IsConstructed
      ? IiexValues.BreastWheelJournalFriction
        * Mass
        * Gravity
        * Pick(
          IiexValues.BreastWheelNormalJournal,
          IiexValues.BreastWheelLargeJournal
        )
        / 2f
        / Ratio
      : 0f;

  /// <summary>The block info of a built wheel, the same on every box: the sluice, the water at the intake and a
  /// blocked tail race, the wheel's box adding its drive; from the rim gearing stage on the port first reads the
  /// shaft's torque and strain. Nothing before the wheel is built; a jammed run is named on every box.</summary>
  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    string? control = ControlHit.LookedAt(Block, Api.World, Pos, forPlayer).Id;
    if (control == BlockBreastWheel.PortControl) {
      if (PinionFitted && _reading is { } reading)
        ShaftReadingInfo.Append(dsc, reading);
    } else if (
        control != BlockBreastWheel.SluiceControl
        && control != BlockBreastWheel.PentroughControl
        && control != BlockBreastWheel.WheelControl
      )
      return;
    if (!IsConstructed)
      return;
    if (Jammed)
      dsc.Lang("iiex:shaft-jammed");
    SluiceInfo(dsc);
    if (TailRaceBlocked)
      dsc.Lang("iiex:breastwheel-tailblocked");
    else {
      PentroughInfo(dsc);
      if (control == BlockBreastWheel.WheelControl)
        WheelInfo(dsc);
    }
  }

  private void SluiceInfo(StringBuilder dsc) =>
    dsc.Lang("iiex:breastwheel-sluice", Notch, SluiceNotches);

  private void PentroughInfo(StringBuilder dsc) {
    switch (Intake) {
      case IntakeWater.None:
        dsc.Lang("iiex:breastwheel-nowater");
        return;
      case IntakeWater.Standing:
        dsc.Lang("iiex:breastwheel-intake-standing");
        return;
      case IntakeWater.Plain:
        dsc.Lang("iiex:breastwheel-intake-plain", Streams, Capacity);
        break;
      case IntakeWater.Mixed:
        dsc.Lang("iiex:breastwheel-intake-mixed", Streams, Capacity);
        break;
      default:
        dsc.Lang("iiex:breastwheel-intake-rapid", Streams, Capacity);
        break;
    }
    dsc.LangIf(SharedWith > 0, "iiex:breastwheel-shared", SharedWith);
    dsc.Lang("iiex:breastwheel-water", ExMeasure.FlowRate(Flow * 1000f));
  }

  private void WheelInfo(StringBuilder dsc) {
    float port = WheelRevs * MathF.Tau * Ratio;
    dsc.Lang(
      "iiex:breastwheel-speed",
      ExMeasure.Speed(WheelRevs * MathF.Tau),
      ExMeasure.Speed(port)
    );
    float settlePort = SettleRevs * MathF.Tau * Ratio;
    if (RunSettling.Shows(port, settlePort))
      dsc.Lang(
        "iiex:breastwheel-settling",
        ExMeasure.Speed(SettleRevs * MathF.Tau),
        ExMeasure.Speed(settlePort)
      );
    bool spills = Flow > 0f && BucketsFull >= BucketFillLimit;
    bool overloaded = DriveInfo(dsc, port, spills);
    if (!spills)
      dsc.Lang("iiex:breastwheel-fill", MathF.Round(BucketsFull * 100f));
    else if (
      !overloaded
      && RunSettling.Shows(port, settlePort)
      && MathF.Abs(settlePort) > MathF.Abs(port)
    )
      dsc.Lang("iiex:breastwheel-fill-gathering");
    else
      dsc.Lang("iiex:breastwheel-fill-spills");
  }

  // The wheel's own power and part of the load, then the line's where another drive turns it too. Overloaded is said of
  // all drives together, never of a helped or a dry wheel. Returns whether it was said; its advice is for spilling buckets.
  private bool DriveInfo(StringBuilder dsc, float port, bool spills) {
    MpDriveShare line = LineShare;
    bool shared = line.Others > 0;
    float most = MostTorqueNm;
    bool lineOver = shared && line.LoadNm > line.MostNm;
    bool wheelOver = !shared && most > 0f && line.LoadNm > most;
    dsc.LangIf(Notch == 0, "iiex:breastwheel-shut");
    if (lineOver)
      dsc.Lang(
        "iiex:breastwheel-line-overloaded",
        MathF.Round(line.LoadNm),
        MathF.Round(line.MostNm)
      );
    else {
      if (wheelOver)
        dsc.Lang(
          "iiex:breastwheel-drive-overloaded",
          MathF.Round(line.LoadNm),
          MathF.Round(most)
        );
      else if (most > 0f)
        dsc.Lang(
          "iiex:breastwheel-drive",
          ExMeasure.Power(DriveTorque(port) * port),
          MathF.Round(line.ShareNm),
          MathF.Round(most)
        );
      dsc.LangIf(
        shared,
        "iiex:breastwheel-line",
        MathF.Round(line.LoadNm),
        MathF.Round(line.MostNm)
      );
    }
    bool overloaded = lineOver || wheelOver;
    float atFullSluice =
      (shared ? line.MostNm : most) + StallTorqueAt(FlowAt(1f)) - StallTorque;
    if (overloaded && spills)
      dsc.Lang(
        atFullSluice >= line.LoadNm
          ? "iiex:breastwheel-overloaded-open"
          : "iiex:breastwheel-overloaded-full"
      );
    dsc.LangIf(line.Against > 0, "iiex:breastwheel-against");
    return overloaded;
  }

  /// <summary>The wheel puts no load on its run beyond its standing torque.</summary>
  public float LoadTorque(float speed) => 0f;

  public override void MarkDirty(
    bool redrawOnClient = false,
    IPlayer? skipPlayer = null
  ) {
    base.MarkDirty(redrawOnClient, skipPlayer);
    if (Api?.Side != EnumAppSide.Server || PinionFitted == _pinionJoined)
      return;
    _pinionJoined = PinionFitted;
    RebuildRun();
  }

  private void RebuildRun() =>
    Api!
      .ModLoader.GetModSystem<BlockNetworkModSystem>()
      .RebuildFromRoot(
        Api.World.BlockAccessor,
        ((BlockBreastWheel)Block).PortCell(Pos),
        "mpshaft"
      );

  public override void OnBlockRemoved() {
    if (_tail != null && Api?.Side == EnumAppSide.Server) {
      BlockPos cell = ((BlockBreastWheel)Block).MouthMiddle(Pos);
      IBlockAccessor accessor = Api.World.BlockAccessor;
      if (accessor.GetChunkAtBlockPos(cell) != null)
        TakeTail(accessor, cell);
    }
    Share([]);
    Unregister();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    Share([]);
    Unregister();
    base.OnBlockUnloaded();
  }
}
