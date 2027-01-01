using System;
using System.Text;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Machines;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace BaggeBlower;

/// <summary>A three-cylinder blowing machine: a shaft on its "mpshaft" port turns it, and it blows the air into the
/// pipe main on its air cell. Its Motion behaviour draws the <c>cycle</c> clip at the shaft's angle, and each client
/// hears a puff at each turn of the shaft while the machine stands built.</summary>
[BlockEntityRegister]
public class BlockEntityBaggeBlower
  : BlockEntityProductionMachine,
    IMpDriveHost,
    IMpEnergyConsumer,
    IMotionSource {
  // Cells of the drawn hand's north frame, the ones its blocktype's fillerOffsets put the port and the pipe member on;
  // the mirrored hand has them at the opposite x.
  private static readonly Vec3i ShaftCell = new(5, 0, 1);
  private static readonly Vec3i AirCell = new(0, 4, 0);

  private const float LitresPerRadian = 124.6f;

  // Full speed of the shaft: 30 turns a minute.
  private const float FullRadPerSecond = 30f * GameMath.TWOPI / 60f;
  private const float CeilingKPa = 6.9f;
  private const float CeilingAtm =
    1f + CeilingKPa / BlastOperatingPoint.AtmosphereKPa;
  private const float Efficiency = 0.625f;
  private const float BeatVolume = 0.4f;
  private const float BeatRange = 16f;

  // One pass of the clip is one turn of the crank and three of the shaft, which it keys against the port's axle.
  private static readonly DriveClip Cycle = new(60, 3 * Math.Tau);
  private static readonly MotionState Rest = new([]);

  private readonly BEBehaviorMpDrive _drive;
  private readonly MpDriveJoin _join;
  private float _loadNm;

  // The shaft's rad/s, unsigned, at the last production tick; synced for the block info.
  [Persist("blowerSpeed")]
  private float _lastSpeed;

  // The main on the air cell, as the last production tick left it.
  private readonly PipeReadout _main;

  // Whole turns of the shaft as the client last drew it; null while the shaft stands or its run is not yet named.
  private long? _beat;
  private readonly BEBehaviorTurningParts _turning;

  // What Drawn answers, filled in place so a frame allocates nothing.
  private readonly MotionClip[] _clip = new MotionClip[1];
  private MotionState? _drawn;

  public BlockEntityBaggeBlower() {
    _drive = new BEBehaviorMpDrive(this, () => Cell(ShaftCell));
    Behaviors.Add(_drive);
    // Turns no parts of its own: it takes the run's angle for this cell.
    _turning = new BEBehaviorTurningParts(this);
    _turning.UseParts([]);
    Behaviors.Add(_turning);
    _main = new PipeReadout(this);
    _join = new MpDriveJoin(this, () => Cell(ShaftCell));
  }

  private bool Mirrored => Block is BlockBaggeBlower { Mirrored: true };

  private BlockPos Cell(Vec3i local) =>
    ExOrientation.GlobalPos(
      Pos,
      Mirrored ? -local.X : local.X,
      local.Y,
      local.Z,
      ((BlockFilledMegastructure)Block).StructureAngle
    );

  // The construction behaviour holds production until every stage is paid.
  protected override bool CanRunProduction => true;

  bool IMpDriveHost.DriveOpen =>
    StructureStanding.Of(this).Reached("driveshaft");

  float IMpEnergyConsumer.LoadTorque(float speed) => _loadNm;

  // No box of the machine moves.
  MotionState? IMotionSource.Motion => Rest;

  private MotionState Drawn() {
    _clip[0] = new MotionClip(
      "cycle",
      DrivePose.Frame(
        _turning.NodeAngleRad(0),
        DrivePose.Sense(DrawnAxis.X, Block.Shape.rotateY, keyedAgainst: true),
        Cycle
      )
    );
    return _drawn ??= new MotionState(_clip);
  }

  // One of the three pistons tops out at each whole turn of the shaft.
  private void OnClientTick(float dt) {
    if (_turning.SpeedRadS(0) == 0f) {
      _beat = null;
      return;
    }
    long beat = (long)Math.Floor(_turning.NodeAngleRad(0) / Math.Tau);
    if (_beat is { } last && last != beat && StructureStanding.Of(this).IsBuilt)
      ExSounds.PlayLocal(
        Api.World,
        Pos,
        ExSounds.Bellows,
        BeatVolume,
        BeatRange
      );
    _beat = beat;
  }

  protected override void OnProductionTick(float dt) {
    float speed = MathF.Abs(_drive.Read().SpeedRadS);
    if (speed != _lastSpeed) {
      _lastSpeed = speed;
      MarkDirty();
    }
    BlockPos air = Cell(AirCell);
    if (_drive.NetworkSystem?.GetNetworkAt(air) is not PipeNetwork main) {
      _loadNm = 0f;
      _main.Read(null);
      return;
    }

    // The air cell's node alone is an open connector, which loads nothing and shows no main. The gauge is read before
    // blowing.
    bool open = main.Nodes.Count < 2;
    float gauge = open ? 0f : BlastMain.GaugeKPa(main, 2f * dt);
    _loadNm =
      GameMath.Clamp(gauge, 0f, CeilingKPa)
      * 1000f
      * (LitresPerRadian / 1000f)
      / Efficiency;
    BlastMain.Blow(
      main,
      Pos,
      air,
      DeliveredPerSecond(speed) * dt,
      dt,
      HeatBody.AmbientAt(Api.World, Pos, ExlibValues.AmbientTemperature),
      CeilingAtm
    );
    _main.Read(open ? null : main.State);
  }

  // Litres of air a second at a shaft speed in rad/s.
  private static float DeliveredPerSecond(float speedRadS) =>
    speedRadS * LitresPerRadian;

  /// <summary>Appends the finished machine's readout: the main it blows into, as a pipe shows it, and its own work.</summary>
  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (!StructureStanding.Of(this).IsBuilt)
      return;
    _main.AppendTo(dsc);
    BlowerReadout.Append(
      dsc,
      "iiex",
      _main.Shown,
      DeliveredPerSecond(_lastSpeed),
      _lastSpeed / FullRadPerSecond,
      CeilingAtm
    );
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    _main.ToTree(tree);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    _main.FromTree(tree);
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    _join.Sync();
    if (api.Side == EnumAppSide.Client)
      RegisterGameTickListener(OnClientTick, 50);
    GetBehavior<BEBehaviorMotion>()!.Drive(new MotionSetup { State = Drawn });
  }

  public override void MarkDirty(
    bool redrawOnClient = false,
    IPlayer? skipPlayer = null
  ) {
    base.MarkDirty(redrawOnClient, skipPlayer);
    _join.Sync();
  }
}
