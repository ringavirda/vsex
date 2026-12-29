using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Registries;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockNetworkPipe.BlockEntities;

/// <summary>A pipe indicator's block entity: the gauge cock's state, and block info that reads the instrument looked at.</summary>
[BlockEntityRegister]
public class BlockEntityIndicator : BlockEntityPipe {
  [Persist("cockShut")]
  private bool _cockShut;

  /// <summary>Whether the gauge cock is shut, venting the gauge so that it reads zero.</summary>
  public bool CockShut => _cockShut;

  /// <summary>Turns the gauge cock a quarter, shutting it or opening it.</summary>
  public void TurnCock() {
    _cockShut = !_cockShut;
    MarkDirty();
    ApplyGauges();
  }

  #region Gauge animation (readings held on the pressure and temperature clips)

  private const float HoldSpeed = 0.001f;
  private const float HoldEase = 6000f;
  private const float CockEase = 6f;

  private ToggleAnimator? _gauges;
  private int _posedPressure = -1;
  private int _posedTemperature = -1;
  private bool _posedCockShut;

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (api.Side != EnumAppSide.Client)
      return;
    _gauges = new ToggleAnimator(this, BuildAnimator);
    _gauges.Initialize(ApplyGauges);
  }

  private void BuildAnimator(BEBehaviorAnimatable animatable) {
    MeshData mesh = animatable.animUtil.CreateMesh(
      Block.Code.Path,
      null,
      out Shape resolvedShape,
      null,
      new TesselationMetaData()
    );
    animatable.animUtil.InitializeAnimator(
      Block.Code.Path,
      mesh,
      resolvedShape,
      new Vec3f(Block.Shape.rotateX, Block.Shape.rotateY, Block.Shape.rotateZ)
    );
  }

  /// <summary>Holds the pressure and temperature clips at the frames the readings give and the cock clip at its
  /// pose; a clip whose frame has not moved is left running.</summary>
  private void ApplyGauges() {
    _gauges?.Pose(util => {
      int pressure = IndicatorGauge.PressureFrame(Pressure, _cockShut);
      if (pressure != _posedPressure) {
        HoldAt(util, "pressure", pressure);
        _posedPressure = pressure;
      }
      int temperature = IndicatorGauge.TemperatureFrame(Temperature);
      if (temperature != _posedTemperature) {
        HoldAt(util, "temperature", temperature);
        _posedTemperature = temperature;
      }
      if (_cockShut != _posedCockShut) {
        if (_cockShut)
          util.StartAnimation(
            new AnimationMetaData {
              Animation = "cockshut",
              Code = "cockshut",
              AnimationSpeed = 1f,
              EaseInSpeed = CockEase,
              EaseOutSpeed = CockEase,
            }.Init()
          );
        else
          util.StopAnimation("cockshut");
        _posedCockShut = _cockShut;
      }
    });
  }

  private static void HoldAt(
    BlockEntityAnimationUtil util,
    string clip,
    int frame
  ) {
    if (!util.activeAnimationsByAnimCode.ContainsKey(clip))
      util.StartAnimation(
        new AnimationMetaData {
          Animation = clip,
          Code = clip,
          AnimationSpeed = HoldSpeed,
          EaseInSpeed = HoldEase,
          EaseOutSpeed = HoldEase,
          StartFrameOnce = frame,
        }.Init()
      );
    if (util.animator?.GetAnimationState(clip) is { } state) {
      state.CurrentFrame = frame;
      state.EasingFactor = 1f;
    }
  }

  /// <summary>Rebuilds the animator and restores the poses: a wrench rotation exchanges the block but keeps this
  /// entity.</summary>
  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    if (Api is not ICoreClientAPI)
      return;
    _posedPressure = _posedTemperature = -1;
    _posedCockShut = false;
    _gauges?.Rebuild();
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    if (Api?.Side == EnumAppSide.Client)
      ApplyGauges();
  }

  #endregion

  /// <summary>Block info for the control <paramref name="forPlayer"/> looks at: a gauge or manometer gives its pressure
  /// reading, the thermometer its temperature, the cock its state; the body gives the pipe's own lines.</summary>
  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    ControlHit hit = ControlHit.LookedAt(Block, Api.World, Pos, forPlayer);
    switch (hit.Id) {
      case "gauge" or "manometer":
        dsc.AppendLine(
          Lang.Get(
            "iiex:indicator-pressure",
            ExMeasure.Pressure(_cockShut ? 0f : Pressure)
          )
        );
        break;
      case "thermometer":
        dsc.AppendLine(
          Lang.Get(
            "iiex:indicator-temperature",
            ExMeasure.Temperature(Temperature, "F1")
          )
        );
        break;
      case "cock":
        dsc.AppendLine(
          Lang.Get(
            "iiex:indicator-cock",
            Lang.Get(
              _cockShut
                ? "iiex:indicator-cock-shut"
                : "iiex:indicator-cock-open"
            )
          )
        );
        break;
      default:
        base.GetBlockInfo(forPlayer, dsc);
        break;
    }
  }
}
