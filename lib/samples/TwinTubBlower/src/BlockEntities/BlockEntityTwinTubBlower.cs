using System.Text;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace TwinTubBlower.BlockEntities;

/// <summary>Mechanically driven pair of bellows that pushes cold ambient air into the network it
/// stands in; a <see cref="ExpandedLib.Industry.Pipes.BlockPipe"/> node driven by a
/// <see cref="BEBehaviorMPFillerPort"/> on the footprint's upper-rear cell.</summary>
[BlockEntityRegister]
public class BlockEntityTwinTubBlower : BlockEntityPipe {
  /// <summary>Structure-local cell hosting the mechanical-power port: the upper-rear cell of the
  /// 1x2x3 footprint, facing west.</summary>
  private static readonly Vec3i MpPortCell = new(0, 1, 0);

  /// <summary>Shortest interval between bellows-note plays, at least the clip length (~1.41s).</summary>
  private const long BellowsSoundIntervalMs = 1500;

  // Axle speed sampled on the last blow tick; server writes it, client reads it for the HUD.
  [Persist("blowerSpeed")]
  private float _lastSpeed;

  private long _lastBellowsSoundMs;

  // Frames of the shape's cycle clip, one clip to an axle turn.
  private const int CycleFrames = 60;

  /// <summary>The placed rotation, read from the block.</summary>
  private int Angle =>
    (Block as Blocks.BlockTwinTubBlower)?.StructureAngle ?? 0;

  /// <summary>True once the player has finished all five construction stages.</summary>
  public bool IsConstructed =>
    GetBehavior<ExRightClickConstructable>()?.IsComplete ?? false;

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    // One blow per second, server-side; matches the network tick interval.
    if (api.Side == EnumAppSide.Server) {
      RegisterGameTickListener(OnBlowTick, 1000);
      return;
    }

    if (GetBehavior<BEBehaviorMotion>() is { } motion) {
      motion.Drive(new MotionSetup { State = Pumping });
      motion.WarmStages();
    }
  }

  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    GetBehavior<BEBehaviorMotion>()?.Refresh();
  }

  /// <summary>Samples the axle and pushes one second of air into the network, scaled by
  /// <see cref="SpeedFraction"/>.</summary>
  private void OnBlowTick(float dt) {
    if (!IsConstructed)
      return;

    float speed = PortSpeed();
    if (speed != _lastSpeed) {
      _lastSpeed = speed;
      MarkDirty();
    }
    if (SpeedFraction(speed) <= 0f)
      return;

    ExSounds.PlayThrottled(
      Api,
      Pos,
      ExSounds.Bellows,
      ref _lastBellowsSoundMs,
      BellowsSoundIntervalMs,
      0.5f,
      16f
    );
    if (ProduceAir(speed, dt) <= 0f && Block is Blocks.BlockTwinTubBlower block)
      ExParticles.GasLeak(Api.World, block.OutletCell(Pos), block.OutletFace);
  }

  /// <summary>Blows <paramref name="dt"/> seconds of air into this blower's own network at axle
  /// speed <paramref name="speed"/> and records the offer on it (<see cref="BlastMain.Blow"/>).</summary>
  /// <returns>Litres landed, or 0 below <see cref="TwinTubBlowerValues.TwinTubBlowerMinSpeed"/>,
  /// at the pressure ceiling, on a client, or with construction unfinished. A configured ceiling of
  /// 1 atm or under fills the line to 1 atm and offers nothing.</returns>
  public float ProduceAir(float speed, float dt) {
    if (!IsConstructed)
      return 0f;
    float fraction = SpeedFraction(speed);
    if (fraction <= 0f)
      return 0f;
    if (NetworkSystem?.GetNetworkAt(Pos) is not PipeNetwork net)
      return 0f;

    // Cold blast: the air enters at ambient temperature.
    return BlastMain.Blow(
      net,
      Pos,
      Pos,
      TwinTubBlowerValues.TwinTubBlowerOutputPerSecond * fraction * dt,
      dt,
      AmbientTemperature,
      GameMath.Max(1f, TwinTubBlowerValues.TwinTubBlowerMaxPressure)
    );
  }

  /// <summary>Ambient air temperature at the bellows in degrees Celsius, falling back to the configured
  /// world ambient where no climate is available.</summary>
  private float AmbientTemperature =>
    HeatBody.AmbientAt(Api?.World, Pos, ExlibValues.AmbientTemperature);

  /// <summary>Fraction of rated output at <paramref name="speed"/>: 0 at or below
  /// <see cref="TwinTubBlowerValues.TwinTubBlowerMinSpeed"/>, 1 at or above
  /// <see cref="TwinTubBlowerValues.TwinTubBlowerMaxSpeed"/>, linear between.</summary>
  public static float SpeedFraction(float speed) {
    float min = TwinTubBlowerValues.TwinTubBlowerMinSpeed;
    float max = TwinTubBlowerValues.TwinTubBlowerMaxSpeed;
    if (speed <= min)
      return 0f;
    if (max <= min)
      return 1f;
    return GameMath.Clamp((speed - min) / (max - min), 0f, 1f);
  }

  /// <summary>The mechanical-power port hosted on the footprint's upper-rear cell, or null if the
  /// filler entity has not loaded.</summary>
  private BEBehaviorMPFillerPort? Port() {
    BlockPos cell = ExOrientation.GlobalPos(
      Pos,
      MpPortCell.X,
      MpPortCell.Y,
      MpPortCell.Z,
      Angle
    );
    return Api
      .World.BlockAccessor.GetBlockEntity(cell)
      ?.GetBehavior<BEBehaviorMPFillerPort>();
  }

  /// <summary>The driving axle's speed, or 0 when no axle is coupled to the port cell.</summary>
  private float PortSpeed() =>
    Port() is { IsTurning: true } port ? port.Speed : 0f;

  /// <summary>The cycle clip held at the axle's angle while the bellows work, else the shape at rest.</summary>
  private MotionState? Pumping() =>
    SpeedFraction(_lastSpeed) > 0f && Port() is { } port
      ? new MotionState([
        new MotionClip(
          "cycle",
          MPAnim.FrameFromAngle(port.DrivenAngleRad, CycleFrames)
        ),
      ])
      : null;

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    // Pipe readout first (medium, throughput, pressure), then the bellows' own state.
    base.GetBlockInfo(forPlayer, dsc);

    float fraction = SpeedFraction(_lastSpeed);
    dsc.AppendLine(
      fraction <= 0f
        ? Lang.Get("twintubblower:blower-info-idle")
        : Lang.Get(
          "twintubblower:blower-info-blowing",
          ExMeasure.FlowRate(
            TwinTubBlowerValues.TwinTubBlowerOutputPerSecond * fraction
          ),
          (int)(fraction * 100f)
        )
    );
  }
}
