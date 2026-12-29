using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;

/// <summary>
/// Block entity for a <see cref="BlockDisengagingCoupling"/>: an overrunning 1:1 link between the "mpshaft" runs at its
/// two ports, thrown by the lever, with each half drawn on its run's angle. The first line that carries picks
/// the driver side, the claws' way (<see cref="BEBehaviorMpOverrun.TakesLine"/>) and the block's hand, none taken again while it stands, so a later reversal overruns.
/// </summary>
[BlockEntityRegister]
public class BlockEntityDisengagingCoupling
  : BlockEntity,
    IMotionSource,
    IMpEnergyStorage,
    IMpEnergySegment {
  /// <summary>The synced attribute that carries <see cref="Overrunning"/> to the client: <see cref="OverrunTurnsPerSecond"/>, 0 while not overrunning.</summary>
  public const string OverrunState = "couplingOverrun";

  /// <summary>The saved attribute that is true once the coupling has taken its hand from the line.</summary>
  public const string HandTakenState = "couplingHandTaken";

  private const string TakenFromState = "couplingTakenFrom";
  private const string TakenSenseState = "couplingTakenSense";

  /// <summary>Seconds the lever takes to travel between engaged and thrown out, either way.</summary>
  public const float ThrowSeconds = 0.4f;

  /// <summary>The value <see cref="OverrunState"/> holds while the driven face gains on the driver face.</summary>
  public const float OverrunTurnsPerSecond = 1f;

  private const int TickMs = 250;

  // The disengage clip's last frame, where a thrown lever stands.
  private const int ThrownFrame = 19;

  private const string DisengageClip = "disengage";
  private const string OverrunClip = "overrun";

  // Frames in the overrun clip, one degree of the driven half's gain each.
  private const int OverrunFrames = 360;

  private readonly BEBehaviorMpOverrun _overrun;
  private readonly BEBehaviorTurningParts _turning;
  private readonly BEBehaviorMotion _motion;

  // What DrawnMotion answers, filled in place so a frame allocates nothing: main thread, read before the next call.
  private readonly List<MotionClip> _clips = new(1);
  private readonly MotionOffset[] _offsets = new MotionOffset[2];
  private MotionState? _drawn;

  private float _rate;
  private bool _handTaken;
  private int _takenFromPort;
  private int _takenSense = 1;

  /// <summary>True while the lever has the coupling thrown out and it joins nothing.</summary>
  public bool Thrown => _overrun.Thrown;

  /// <summary>True while the driven face runs ahead of the driver face.</summary>
  public bool Overrunning => !Thrown && (_overrun.Overrunning || _rate > 0f);

  /// <summary>The link this coupling holds between its two faces.</summary>
  public IMpEnergyLink Link => _overrun;

  /// <summary>Inertia (kg*m^2) each side's port node carries: a main shaft cell's <see cref="IiexConfig.ShaftInertia"/>,
  /// so a thrown side coasts down as shafting does.</summary>
  public float Inertia => IiexValues.ShaftInertia;

  /// <summary>Standing torque (N*m) each side's port node carries: a main shaft cell's <see cref="IiexConfig.ShaftStandingNm"/>.</summary>
  public float StandingNm => IiexValues.ShaftStandingNm;

  /// <summary>The seats are main shaft class; they are unrated and never take set.</summary>
  public MpShaftSize Size => MpShaftSize.Main;

  /// <summary>Zero: the coupling's ends are unrated.</summary>
  public float RatingNm => 0f;

  /// <summary>A main shaft cell's stiffness, <see cref="BlockEntityCastIronShaft.StiffnessNmPerRadValue"/>.</summary>
  public float StiffnessNmPerRad =>
    BlockEntityCastIronShaft.StiffnessNmPerRadValue;

  /// <summary>Always 0: the coupling does not take set.</summary>
  public float Strain {
    get => 0f;
    set { }
  }

  public BlockEntityDisengagingCoupling() {
    _overrun = new BEBehaviorMpOverrun(this) { TakesLine = true };
    _turning = new BEBehaviorTurningParts(this);
    _turning.UseParts([]);
    Behaviors.Add(new Member(this));
    Behaviors.Add(_overrun);
    Behaviors.Add(_turning);
    _motion = new BEBehaviorMotion(this);
    Behaviors.Add(_motion);
  }

  public override void Initialize(ICoreAPI api) {
    ConnectClaws();
    base.Initialize(api);
    _motion.Drive(
      new MotionSetup { State = DrawnMotion, Sourced = ["Driver", "Driven"] }
    );
    ThrowLever(0f);
    if (api.Side == EnumAppSide.Server)
      RegisterGameTickListener(OnTick, TickMs);
  }

  private void ConnectClaws() {
    if (_handTaken) {
      _overrun.TakesLine = false;
      _overrun.Connect(
        NodeKey.Port(Pos, _takenFromPort),
        NodeKey.Port(Pos, 1 - _takenFromPort),
        _takenSense
      );
    } else
      _overrun.Connect(
        NodeKey.Port(Pos, 0),
        NodeKey.Port(Pos, 1),
        ClawSense(Block)
      );
  }

  private void ThrowLever(float seconds) =>
    _motion.MoveTo(DisengageClip, Thrown ? 1f : 0f, seconds);

  MotionState? IMotionSource.Motion {
    get {
      var offsets = new MotionOffset[2];
      var clips = new List<MotionClip>(2);
      Pose(clips, offsets, Thrown);
      if (Thrown)
        clips.Add(new MotionClip(DisengageClip, ThrownFrame));
      return new MotionState(clips, offsets);
    }
  }

  private MotionState DrawnMotion() {
    _clips.Clear();
    Pose(_clips, _offsets, Thrown || _motion.Played(DisengageClip) > 0f);
    return _drawn ??= new MotionState(_clips, _offsets);
  }

  // Each half on its run's angle and, while overrunning, the jaws riding on the gain between them. While
  // disengaging, the lever's own clip is all that shows on top.
  private void Pose(
    List<MotionClip> clips,
    MotionOffset[] offsets,
    bool disengaging
  ) {
    float turn = Block.Shape.rotateY is 0f or 90f ? 1f : -1f;
    float driver =
      _turning.AngleRad(NodeKey.PortBase) * GameMath.RAD2DEG * turn;
    float driven =
      _turning.AngleRad((byte)(NodeKey.PortBase + 1)) * GameMath.RAD2DEG * turn;
    float gained = 0f;
    if (OverrunClipShown(disengaging)) {
      float frame = MPAnim.FrameFromAngle(
        Hand(Block) * (driven - driver) * GameMath.DEG2RAD,
        OverrunFrames
      );
      clips.Add(new MotionClip(OverrunClip, frame));
      gained = Hand(Block) * frame;
    }
    offsets[0] = Turned("Driver", driver);
    offsets[1] = Turned("Driven", driven - gained);
  }

  private static MotionOffset Turned(string element, float deg) =>
    new(element, new Vector3(0f, 0f, deg), Vector3.Zero);

  /// <summary>Whether the overrun clip is drawn: only while the server's <see cref="OverrunState"/> is set and the
  /// lever has not thrown the coupling out; the drawn angle gap places the frame, it does not choose the clip.</summary>
  internal bool OverrunClipShown(bool disengaging) =>
    !disengaging && _rate > 0f;

  /// <summary>Throws the coupling out when engaged and engages it when thrown. Server only.</summary>
  public void ToggleThrown() {
    if (Api?.Side != EnumAppSide.Server)
      return;
    _overrun.Thrown = !_overrun.Thrown;
    MarkDirty(true);
  }

  // The sense the claws drive in on the shafts' drawn turn: the hand's, against it where the drawing is turned 180 or
  // 270 degrees (facing south or east).
  private static int ClawSense(Block block) => Hand(block) * FacingTurn(block);

  private static int Hand(Block block) =>
    block.Variant["hand"] == BlockDisengagingCoupling.MirrorHand ? -1 : 1;

  private static int FacingTurn(Block block) =>
    block.Variant["side"] is "s" or "e" ? -1 : 1;

  // The hand whose drawing shows the claws the line took: +1 drawn, -1 mirror. Port 0's sense is the claws'; a driver
  // at port 1 drives port 0 the other way.
  private int TakenHand() {
    int claws =
      _overrun.From.Slot == NodeKey.PortBase ? _overrun.Sense : -_overrun.Sense;
    return claws * FacingTurn(Block);
  }

  private void TakeHand() {
    _handTaken = true;
    _takenFromPort = _overrun.From.Slot == NodeKey.PortBase ? 0 : 1;
    _takenSense = _overrun.Sense;
    _overrun.TakesLine = false;
    if (TakenHand() != Hand(Block)) {
      string hand =
        TakenHand() < 0
          ? BlockDisengagingCoupling.MirrorHand
          : BlockDisengagingCoupling.DrawnHand;
      if (Api.World.GetBlock(Block.CodeWithVariant("hand", hand)) is { } other)
        Api.World.BlockAccessor.ExchangeBlock(other.BlockId, Pos);
    }
    MarkDirty(true);
  }

  private void OnTick(float dt) {
    if (!_handTaken && _overrun.Carried)
      TakeHand();
    float rate = !Thrown && _overrun.Overrunning ? OverrunTurnsPerSecond : 0f;
    if (rate == _rate)
      return;
    _rate = rate;
    MarkDirty(true);
  }

  /// <summary>Takes the other hand's block, keeping the taken driver; the client rebuilds the halves on the new
  /// drawing.</summary>
  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    _motion.Refresh();
  }

  /// <summary>True while the coupling stands in a run held at rest by a ring that cannot turn; saved with the block
  /// and sent to clients.</summary>
  public bool Jammed { get; private set; }

  /// <summary>Keeps whether the run is jammed for the block info and sends it to the clients when it changed.</summary>
  public void StoreJammed(bool jammed) {
    if (jammed == Jammed)
      return;
    Jammed = jammed;
    MarkDirty();
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    tree.SetBool("jammed", Jammed);
    tree.SetBool(HandTakenState, _handTaken);
    tree.SetInt(TakenFromState, _takenFromPort);
    tree.SetInt(TakenSenseState, _takenSense);
    tree.SetFloat(OverrunState, Thrown ? 0f : _rate);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    bool was = Thrown;
    base.FromTreeAttributes(tree, worldForResolving);
    if (was != Thrown && Api?.Side == EnumAppSide.Client)
      ThrowLever(ThrowSeconds);
    _handTaken = tree.GetBool(HandTakenState);
    _takenFromPort = tree.GetInt(TakenFromState) == 1 ? 1 : 0;
    _takenSense = tree.GetInt(TakenSenseState, 1) < 0 ? -1 : 1;
    _rate = tree.GetFloat(OverrunState);
    Jammed = tree.GetBool("jammed");
    // A paste reads the tree into a coupling already connected.
    if (Api?.Side == EnumAppSide.Server)
      ConnectClaws();
  }

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    string state =
      Thrown ? "thrown"
      : Overrunning ? "overrunning"
      : "engaged";
    dsc.AppendLine(Lang.Get($"iiex:disengagingcoupling-{state}"));
    if (Jammed)
      dsc.AppendLine(Lang.Get("iiex:shaft-jammed"));
  }

  /// <summary>The coupling's place on the "mpshaft" graph: port 0 on the north face and port 1 on the south face of
  /// the drawing, joined by the overrun link beside it.</summary>
  private sealed class Member : BEBehaviorNetworkMember, INetworkMember {
    private readonly BlockEntityDisengagingCoupling _owner;

    public Member(BlockEntityDisengagingCoupling owner)
      : base(owner) {
      _owner = owner;
      NetworkType = "mpshaft";
    }

    public override bool HasConnectorAt(
      IBlockAccessor world,
      BlockPos pos,
      BlockFacing face
    ) => face == PortFace(pos, 1) || face == PortFace(pos, -1);

    IReadOnlyList<byte> INetworkMember.Slots(
      IBlockAccessor world,
      BlockPos pos
    ) => [NodeKey.PortBase, (byte)(NodeKey.PortBase + 1)];

    IEnumerable<NodeCrossing> INetworkMember.Crossings(
      IBlockAccessor world,
      NodeKey key
    ) {
      yield return new NodeCrossing(
        PortFace(key.Pos, key.Slot == NodeKey.PortBase ? -1 : 1)
      );
    }

    private BlockFacing PortFace(BlockPos pos, int step) =>
      (_owner.Block as BlockDisengagingCoupling)?.PortFace(pos, step)
      ?? BlockFacing.FromVector(0, 0, step);
  }
}
