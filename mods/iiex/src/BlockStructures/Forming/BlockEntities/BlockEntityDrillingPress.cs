using System;
using System.Linq;
using System.Numerics;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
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
/// Block entity of the drilling machine: a held-feed tool that drills while the lever is held and the drive turns,
/// read at the cell north of the principal. Its Motion behaviour turns spindle and belt, holds the job's clip at the
/// cut's progress, carries the piece and draws the chips as ChipPile1 to ChipPile3.
/// </summary>
[BlockEntityRegister]
public class BlockEntityDrillingPress : BlockEntityHeldTool, IMotionSource {
  /// <summary>The drive cone pair's pulley on the lower shaft, in shape voxels; the belt's driving end.</summary>
  internal static readonly BeltAnchor DrivePulley = new(
    new Vec3f(8f, 8f, -7f),
    4.05f
  );

  /// <summary>The head cone pair's pulley on the spindle shaft, in shape voxels; the belt's driven end.</summary>
  internal static readonly BeltAnchor HeadPulley = new(
    new Vec3f(8f, 33f, -7f),
    3.05f
  );

  /// <summary>Turns the drive cone pair makes while the drive node turns once, as the <c>cycle</c> clip keys it at
  /// <see cref="CycleFramesPerTurn"/>.</summary>
  internal const int DrivePulleyTurns = 1;

  /// <summary>Frames of the <c>cycle</c> clip the drive node's turn plays: the clip keys the drive cone pair 12 degrees a
  /// frame.</summary>
  internal const float CycleFramesPerTurn = 30f;

  /// <summary>Real seconds the mounted piece takes to turn over, during which the drill does not cut.</summary>
  internal const float TurnSeconds = 1f;

  /// <summary>Voxels the piece is drawn out to the south of its seat while it turns over, which clears the table, the bit
  /// and the head.</summary>
  internal const float TurnClearance = 14f;

  // Share of the turn-over spent sliding out, and the same again sliding back.
  private const float SlideShare = 0.3f;

  private static readonly AssetLocation StrapTexture = new(
    "game:block/leather/plain"
  );

  private BeltRenderer? _strap;

  /// <summary>The drive cell in the footprint's north frame, from the principal cell.</summary>
  protected override (int X, int Y, int Z) DriveOffset => (0, 0, -1);

  private bool _down;

  // World time of the turn-over, ms; null before one. Server side, not saved.
  private long? _turnedMs;

  // Share of the turn-over drawn, 0 to 1. Client side.
  private float _over = 1f;

  /// <summary>True while a finished piece is mounted: the job's output, which no job here takes as input.</summary>
  public bool IsDone =>
    Inventory[WorkSlot].Itemstack is { } piece
    && !Takes(piece)
    && MountClip is not null;

  /// <summary>True while the cut has nothing more to do as the piece lies: the piece is finished, or waits to be turned
  /// over.</summary>
  public bool IsStopped => IsDone || AwaitsTurn;

  /// <summary>True while the bit still stands down in a piece whose cut stopped: set when the cut stops, cleared by
  /// <see cref="Raise"/>. A piece finished before the state was kept reads as raised.</summary>
  public bool AwaitsRaise => _down && IsStopped;

  /// <summary>True while the bit has been raised out of a piece whose cut stopped: the clip runs back to its first
  /// frame.</summary>
  internal bool IsRaised => IsStopped && !_down;

  /// <summary>True for <see cref="TurnSeconds"/> after the piece was turned over. Server side.</summary>
  internal bool IsTurning =>
    _turnedMs is long at
    && Api.World.ElapsedMilliseconds - at < TurnSeconds * 1000f;

  /// <summary>Turns the piece over once the bit is raised, with a sound. Server side.</summary>
  /// <returns>False, with nothing changed, while the bit is down or the piece does not wait to be turned.</returns>
  public override bool TurnOver() {
    if (AwaitsRaise || !base.TurnOver())
      return false;
    _turnedMs = Api.World.ElapsedMilliseconds;
    HandFeedback.Play(Api.World, null, ExSounds.Ingot, Pos);
    return true;
  }

  /// <summary>Holds the cut while the piece turns over.</summary>
  protected override bool BeforeCut(float dt) => !IsTurning;

  /// <summary>Runs the bit up out of a piece whose cut stopped, which then can be taken or turned over. Needs no drive.
  /// Server side.</summary>
  /// <returns>False when no such piece waits with the bit down.</returns>
  public bool Raise() {
    if (!AwaitsRaise)
      return false;
    _down = false;
    MarkDirty();
    return true;
  }

  /// <summary>Takes the piece out once the bit is raised; a piece whose cut stopped with the bit down stays.</summary>
  /// <returns>The piece, or null when the work slot is empty or the bit is still down in it.</returns>
  public override ItemStack? TakePiece() {
    if (AwaitsRaise)
      return null;
    _down = false;
    return base.TakePiece();
  }

  protected override void DeclareState(ExBlockState state) {
    base.DeclareState(state);
    state.Bool("drillDown", () => _down, v => _down = v);
  }

  protected override void OnJobDone(MachiningJob job) => _down = true;

  protected override void OnTurnDue(MachiningJob job) => _down = true;

  /// <summary>The line of a piece cut from one side names the raise while the bit is down in it.</summary>
  protected override string TurnInfoKey =>
    AwaitsRaise ? "iiex:drillpress-info-raiseturn" : base.TurnInfoKey;

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    bool waited = AwaitsTurn;
    base.FromTreeAttributes(tree, worldForResolving);
    if (waited && IsTurned)
      _over = 0f;
    else if (!IsTurned)
      _over = 1f;
  }

  /// <summary>The turn-over as drawn: the piece slides out south, turns half round and slides back.</summary>
  protected override (Vector3 Offset, float AngleRad) PieceTurn =>
    IsTurned ? TurnPose(_over) : (Vector3.Zero, 0f);

  /// <summary>Where the piece is drawn at <paramref name="share"/> of its turn-over.</summary>
  /// <param name="share">0 as it starts, 1 once it lies on its other side.</param>
  /// <returns>The offset in voxels of the block's north frame and the angle about the X axis, 0 to pi.</returns>
  internal static (Vector3 Offset, float AngleRad) TurnPose(float share) {
    float slid = Math.Min(Math.Min(share, 1f - share) / SlideShare, 1f);
    float turned = Math.Clamp(
      (share - SlideShare) / (1f - 2f * SlideShare),
      0f,
      1f
    );
    return (
      new Vector3(0f, 0f, TurnClearance * GameMath.SmoothStep(slid)),
      GameMath.PI * GameMath.SmoothStep(turned)
    );
  }

  /// <summary>The finished piece's line names the raise while the bit is down in it.</summary>
  protected override string DoneInfoKey =>
    AwaitsRaise ? "iiex:drillpress-info-raise" : base.DoneInfoKey;

  /// <summary>The fraction the job's clip is drawn at: the client's carried feed, the clip's first frame once the
  /// stopped piece's bit is raised, else the synced progress.</summary>
  protected override float PieceFraction =>
    OnClient ? FedFraction
    : IsRaised ? 0f
    : base.PieceFraction;

  /// <summary>The pose of the bed: the mounted piece's job clip at the fraction drawn; rest, with no clip, with
  /// nothing mounted. Never null, so the box lookups do not ask <see cref="DrawnMotion"/>.</summary>
  public MotionState? Motion =>
    MountClip is { Clip: var clip }
      ? MotionState.At(
        clip,
        HeldToolPose.JobFrame(PieceFraction, ClipFrames(clip))
      )
      : Rest;

  private static readonly MotionState Rest = new([]);

  protected override MotionState DrawnMotion() {
    MotionClip cycle = Cycled(
      (float)DriveAngleRad,
      (Block as BlockFilledMegastructure)?.StructureAngle ?? 0,
      ClipFrames(HeldToolPose.Cycle)
    );
    if (MountClip is not { Clip: var clip }) {
      _cycle[0] = cycle;
      return _cycling ??= new MotionState(_cycle);
    }
    _bed[0] = cycle;
    _bed[1] = new MotionClip(
      clip,
      HeldToolPose.JobFrame(PieceFraction, ClipFrames(clip))
    );
    return _feeding ??= new MotionState(_bed);
  }

  // What DrawnMotion answers, filled in place so a frame allocates nothing: main thread, read before the next call.
  private readonly MotionClip[] _cycle = new MotionClip[1];
  private readonly MotionClip[] _bed = new MotionClip[2];
  private MotionState? _cycling;
  private MotionState? _feeding;

  /// <summary>The clips drawn: <see cref="HeldToolPose.Cycle"/> at the drive's angle, then the bed's.</summary>
  /// <param name="angleRad">The drive node's signed, unwrapped angle, radians.</param>
  /// <param name="structureAngleDeg">The block's structure angle, a multiple of 90 degrees.</param>
  /// <param name="cycleFrames">Frames in <see cref="HeldToolPose.Cycle"/>.</param>
  /// <param name="fed">The mounted job's clip, as <see cref="Motion"/>; null or rest with nothing mounted.</param>
  internal static MotionState DrawnClips(
    float angleRad,
    float structureAngleDeg,
    int cycleFrames,
    MotionState? fed
  ) =>
    new([
      Cycled(angleRad, structureAngleDeg, cycleFrames),
      .. fed?.Clips ?? [],
    ]);

  private static MotionClip Cycled(
    float angleRad,
    float structureAngleDeg,
    int cycleFrames
  ) =>
    new(
      HeldToolPose.Cycle,
      HeldToolPose.CycleFrame(
        angleRad,
        1,
        structureAngleDeg,
        EnumAxis.Z,
        CycleFramesPerTurn,
        cycleFrames
      )
    );

  /// <summary>The bit's element, drawn while a bit is fitted.</summary>
  protected override string[] ToolElements => FittedElements;

  /// <summary>The bit's elements, drawn once one is fitted.</summary>
  internal static readonly string[] FittedElements = ["DrillBit"];

  /// <summary>The clip besides the cycle and its frame, read from synced state: the mounted piece's job clip at
  /// the cut's progress, kept while the lever is released, and <see cref="HeldToolPose.Idle"/> with nothing
  /// mounted.</summary>
  /// <param name="clipFrames">Frames in the mounted job's clip, 1 or more.</param>
  internal HeldToolPose RestPose(int clipFrames) =>
    MountClip is { } mount
      ? HeldToolPose.Of(mount.Clip, mount.Fraction, clipFrames)
      : HeldToolPose.Of(null, 0d, clipFrames);

  /// <summary>Adds the mounted piece and the chips lying on the foot to the block info, below the cut's own line.</summary>
  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (
      Inventory[WorkSlot].Itemstack is { } piece
      && InfoLine()?.Contains(piece.GetName()) != true
    )
      dsc.AppendLine(Lang.Get("iiex:drillpress-info-work", piece.GetName()));
    if (Inventory[ChipsSlot].Itemstack is { } chips)
      dsc.AppendLine(
        Lang.Get("iiex:drillpress-info-chips", chips.GetName(), chips.StackSize)
      );
  }

  /// <summary>The strap's texture lengths per radian of the drive node's angle, in the shape's frame for a structure
  /// turned by <paramref name="structureAngleDeg"/>.</summary>
  /// <param name="structureAngleDeg">The block's structure angle, a multiple of 90 degrees.</param>
  internal static float StrapTravelPerNodeRad(float structureAngleDeg) =>
    HeldToolPose.SideSign(structureAngleDeg, EnumAxis.Z)
    * DrivePulleyTurns
    * BeltMesh.TravelPerRad(EnumAxis.Z, DrivePulley, HeadPulley);

  public override void OnRenderFrame(float deltaTime, EnumRenderStage stage) {
    SoundCut();
    if (_over < 1f && FedFraction <= 0f)
      _over = Math.Min(
        1f,
        _over + ClientFrame.Dt(Api, deltaTime) / TurnSeconds
      );
    FeedFraction(ClientFrame.Dt(Api, deltaTime), IsRaised || _over < 1f);
    SyncStrap();
  }

  private void SyncStrap() {
    if (Api is not ICoreClientAPI capi)
      return;
    if (!IsConstructed || Block is not BlockDrillingPress) {
      DisposeStrap();
      return;
    }
    if (_strap != null)
      return;
    _strap = new BeltRenderer(capi, Pos.Copy(), StrapTexture) {
      BlockRotationDeg = new Vec3f(0f, Block.Shape?.rotateY ?? 0f, 0f),
    };
    capi.Event.RegisterRenderer(_strap, EnumRenderStage.Opaque);
    _strap.SetMesh(BeltMesh.Build(EnumAxis.Z, DrivePulley, HeadPulley));
    _strap.Drive(
      () => (float)DriveAngleRad,
      StrapTravelPerNodeRad(
        (Block as BlockFilledMegastructure)?.StructureAngle ?? 0
      )
    );
  }

  private void DisposeStrap() {
    _strap?.Dispose();
    _strap = null;
  }

  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    DisposeStrap();
  }

  public override void OnBlockRemoved() {
    DisposeStrap();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    DisposeStrap();
    base.OnBlockUnloaded();
  }
}
