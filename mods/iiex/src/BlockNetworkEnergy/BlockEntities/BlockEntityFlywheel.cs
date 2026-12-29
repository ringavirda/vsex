using System;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;

/// <summary>
/// Block entity for <see cref="BlockFlywheel"/>: the storage of the main-size node its hub filler hosts on the
/// "mpshaft" run, the rim that strains and bursts past its limit, and the turning wheel drawn at the angle of that
/// run. <see cref="BlockEntityFlywheelLarge"/> is the same entity for the large wheel.
/// </summary>
[BlockEntityRegister]
public class BlockEntityFlywheel
  : BlockEntity,
    IMpEnergyStorage,
    IMpEnergyConsumer,
    IMpEnergyRim,
    IMpDriveHost,
    IMotionSource,
    IRenderer {
  /// <summary>Speed (rad/s) at which the rim of the normal wheel moves at 25 m/s.</summary>
  public const float RimLimit = 18.5f;

  private const int TickMs = 1000;

  // Frames in the cycle clip, one turn of the wheel.
  private const int ClipFrames = 30;

  private readonly MpDriveJoin _join;

  // The speed CheckSpeed last marked dirty, rad/s.
  private float _sentRadS;

  // The tree the server loaded, held for the hub nodes that join their run in the same load; dropped by the first
  // CheckSpeed.
  private ITreeAttribute? _loadedRun;

  private readonly BEBehaviorTurningParts _turning;

  private readonly BEBehaviorMotion _motion;

  // What DrawnMotion answers, filled in place so a frame allocates nothing: main thread, read before the next call.
  private readonly MotionClip[] _clip = new MotionClip[1];
  private MotionState? _drawn;

  private readonly ExSoundLoop _spin = LineSounds.Flywheel();

  /// <summary>True once the player has finished the four construction stages.</summary>
  public bool IsConstructed => StructureStanding.Of(this).IsBuilt;

  /// <summary>True once the axle stage is paid, which is when the hub joins the shafts at the wheel's ends into one
  /// run.</summary>
  public bool AxleFitted =>
    StructureStanding.Of(this).Reached(FlywheelLayout.Stages.Axle);

  bool IMpDriveHost.DriveOpen => AxleFitted;

  /// <summary>Rotational inertia this wheel adds to its run: the whole wheel once built, nothing before.</summary>
  public virtual float Inertia =>
    IsConstructed ? IiexValues.FlywheelInertiaNormal : 0f;

  /// <summary>Rotational inertia of the whole wheel in kg*m^2 once built, nothing before; the stored energy
  /// reads this, not the share one hub node adds to the run.</summary>
  public virtual float WheelInertia => Inertia;

  /// <summary>Journal friction of the whole wheel in N*m once built, nothing before; the friction line reads
  /// this, not the share one hub node adds to the run.</summary>
  public virtual float WheelStandingNm => StandingNm;

  /// <summary>Speed in rad/s, 0 or more, at which the hub's run turns as the server last sampled it; synced to the
  /// clients for the block info.</summary>
  public float SpeedRadS { get; set; }

  /// <summary>Energy in J that a wheel of <paramref name="inertia"/> (kg*m^2) holds at <paramref name="radS"/>
  /// (rad/s, either sense): half the inertia times the square of the speed.</summary>
  public static float StoredJoules(float inertia, float radS) =>
    0.5f * inertia * radS * radS;

  /// <summary>Journal friction this wheel adds to its run while it turns: the whole wheel once built, nothing
  /// before.</summary>
  public virtual float StandingNm =>
    IsConstructed ? IiexValues.FlywheelStandingNormalNm : 0f;

  /// <summary>A wheel does no work: it only stands against the turning.</summary>
  public float LoadTorque(float speed) => 0f;

  /// <inheritdoc/>
  public virtual float RimLimitRadS => RimLimit;

  /// <summary>Iron bits the wheel drops when its rim bursts.</summary>
  protected virtual int ScrapBits => 16;

  /// <summary>Height in cells of the lowest hub cell above the principal; the run is rebuilt from there when the
  /// axle is fitted.</summary>
  protected virtual int HubHeight => 1;

  /// <inheritdoc/>
  public float RimStrain { get; set; }

  public double RenderOrder => 0.0;

  public int RenderRange => 24;

  public BlockEntityFlywheel() {
    _turning = new BEBehaviorTurningParts(this);
    _turning.UseParts([]);
    Behaviors.Add(_turning);
    _join = new MpDriveJoin(this, () => Pos.UpCopy(HubHeight));
    _motion = new BEBehaviorMotion(this);
    Behaviors.Add(_motion);
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    _motion.Drive(new MotionSetup { State = DrawnMotion });
    _motion.WarmStages();
    _join.Sync();
    (api as ICoreClientAPI)?.Event.RegisterRenderer(
      this,
      EnumRenderStage.Before,
      "flywheel-cycle"
    );
    if (api.Side == EnumAppSide.Server)
      RegisterGameTickListener(_ => CheckSpeed(), TickMs);
  }

  /// <summary>Reads the speed of the hub's run and marks the block dirty when it is more than 2 % off the speed last
  /// sent or crossed to or from rest since. Runs every second on the server.</summary>
  internal void CheckSpeed() {
    _loadedRun = null;
    SpeedRadS = IsConstructed
      ? MathF.Abs(
        MpRun
          .Read(
            Api.ModLoader.GetModSystem<BlockNetworkModSystem>(),
            NodeKey.Centre(Pos.UpCopy(HubHeight))
          )
          .SpeedRadS
      )
      : 0f;
    if (
      (_sentRadS == 0f) == (SpeedRadS == 0f)
      && MathF.Abs(_sentRadS - SpeedRadS)
        <= 0.02f * MathF.Max(_sentRadS, SpeedRadS)
    )
      return;
    _sentRadS = SpeedRadS;
    MarkDirty();
  }

  /// <summary>Its speed in rpm and the energy the whole wheel holds, on a built wheel.</summary>
  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (!IsConstructed)
      return;
    if (SpeedRadS == 0f)
      dsc.Lang("iiex:flywheel-still");
    else
      dsc.Lang("iiex:flywheel-turning", ExMeasure.Speed(SpeedRadS));
    dsc.Lang(
      "iiex:flywheel-stored",
      ExMeasure.Energy(StoredJoules(WheelInertia, SpeedRadS))
    );
    dsc.Lang(
      "iiex:flywheel-friction",
      ExMeasure.Power(WheelStandingNm * SpeedRadS)
    );
  }

  /// <summary>The angle in rad of the run the wheel turns with; 0 on the server.</summary>
  public float AngleRad() => _turning.AngleRad(0);

  MotionState? IMotionSource.Motion => MotionState.At("cycle", CycleFrame());

  private float CycleFrame() => MPAnim.FrameFromAngle(AngleRad(), ClipFrames);

  private MotionState DrawnMotion() {
    _clip[0] = new MotionClip("cycle", CycleFrame());
    return _drawn ??= new MotionState(_clip);
  }

  public void OnRenderFrame(float dt, EnumRenderStage stage) {
    _spin.Follow(
      Api,
      Pos.UpCopy(HubHeight),
      IsConstructed ? _turning.SpeedRadS(0) : 0f,
      LineSounds.NominalRadS
    );
  }

  public void Dispose() { }

  /// <summary>The rim gives way: the wheel drops as scrap and the block is removed, taking its hub node and the
  /// wheel's inertia out of the run.</summary>
  public void Burst() {
    if (Api?.Side != EnumAppSide.Server)
      return;
    var scrap = new ItemStack(
      Api.World.GetItem(new AssetLocation("iiex:metalbit-castiron")),
      ScrapBits
    );
    Api.World.SpawnItemEntity(scrap, Pos.ToVec3d().Add(0.5, 0.5, 0.5));
    Api.World.BlockAccessor.SetBlock(0, Pos);
  }

  public override void MarkDirty(
    bool redrawOnClient = false,
    IPlayer? skipPlayer = null
  ) {
    base.MarkDirty(redrawOnClient, skipPlayer);
    _join.Sync();
  }

  /// <summary>Takes the run this wheel saved into the run its hub node at <paramref name="key"/> has joined on load,
  /// weighted by <see cref="Inertia"/>. Does nothing once the wheel's first speed check has run, when the save held no
  /// run, or while the node is on no "mpshaft" run.</summary>
  /// <param name="system">The network system the hub node registered with.</param>
  /// <param name="key">The hub node.</param>
  internal void RestoreRun(BlockNetworkModSystem system, NodeKey key) {
    if (_loadedRun != null)
      MpRun.TryRestoreRun(system, key, _loadedRun);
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
    _spin.Dispose();
    (Api as ICoreClientAPI)?.Event.UnregisterRenderer(
      this,
      EnumRenderStage.Before
    );
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    tree.SetFloat("rimStrain", RimStrain);
    tree.SetFloat("turnRadS", SpeedRadS);
    if (Api?.Side == EnumAppSide.Server && Inertia > 0f)
      MpRun.SaveRun(
        Api.ModLoader.GetModSystem<BlockNetworkModSystem>(),
        NodeKey.Centre(Pos.UpCopy(HubHeight)),
        tree,
        Inertia
      );
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    RimStrain = tree.GetFloat("rimStrain");
    SpeedRadS = tree.GetFloat("turnRadS");
    if (worldForResolving.Side == EnumAppSide.Server)
      _loadedRun = tree;
  }
}
