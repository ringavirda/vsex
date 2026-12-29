using System;
using System.Text;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockNetworkPipe.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkPipe.BlockEntities;

/// <summary>Block entity for the pressure-relief valve: spills gas or liquid above a player-set gate pressure
/// from the input face into the output face, or to atmosphere with no output network.</summary>
[BlockEntityRegister]
public class BlockEntityPressureValve : BlockEntityPipe {
  /// <summary>Lowest gate pressure the valve can be dialled to (atm, gauge).</summary>
  public const float MinGatePressure = 0f;

  /// <summary>The gate pressure (atm) a valve just laid is set to, its rating at most.</summary>
  public const float NewGatePressure = 1f;

  /// <summary>Amount each interaction raises or lowers the gate pressure (atm).</summary>
  public const float GatePressureStep = 0.25f;

  [Persist("lastVentVolume")]
  private float _lastVentVolume;

  [Persist("venting")]
  private bool _venting;

  // Defaults to 1 atm when the key is absent; a plain [Persist] float defaults 0f.
  private float _gatePressure = NewGatePressure;

  /// <summary>Pressure (atm, gauge) above which this valve starts venting.</summary>
  public float GatePressure => _gatePressure;

  /// <summary>The valve's material rating - the highest the gate may be set to.</summary>
  public float MaxGatePressure =>
    Block is BlockPressureValve v ? v.BurstPressure : 0f;

  public BlockEntityPressureValve() {
    Behaviors.Add(new BEBehaviorFastForward(this, OnTick, 1000));
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    // Clamp against the (possibly reconfigured) material rating on load.
    _gatePressure = GameMath.Clamp(
      _gatePressure,
      MinGatePressure,
      MaxGatePressure
    );
    ShowGate();
  }

  /// <summary>Steps the gate pressure by <see cref="GatePressureStep"/>, clamped to [<see cref="MinGatePressure"/>, <see cref="MaxGatePressure"/>].</summary>
  /// <returns>Whether the value actually changed.</returns>
  public bool AdjustGatePressure(bool increase) {
    float delta = increase ? GatePressureStep : -GatePressureStep;
    float next = GameMath.Clamp(
      _gatePressure + delta,
      MinGatePressure,
      MaxGatePressure
    );
    if (Math.Abs(next - _gatePressure) < 0.001f)
      return false;
    _gatePressure = next;
    ShowGate();
    MarkDirty(true);
    return true;
  }

  // Called on both sides from Initialize, the tree read and each step; only the client draws the target.
  private void ShowGate() =>
    GetBehavior<BEBehaviorClipActions>()
      ?.SetTarget("gate", GateShare(_gatePressure, MaxGatePressure));

  /// <summary>Where the weight stands on the lever, 0 to 1 of its travel, at a gate pressure (atm).</summary>
  internal static float GateShare(float pressure, float max) =>
    max > MinGatePressure
      ? (GameMath.Clamp(pressure, MinGatePressure, max) - MinGatePressure)
        / (max - MinGatePressure)
      : 0f;

  private void OnTick(float dt) {
    if (
      Block is not BlockPressureValve valve
      || string.IsNullOrEmpty(valve.Orientation)
      || valve.Orientation.Length < 2
    )
      return;

    // Input is orientation[0], output orientation[1]; a wrench flip swaps "ns" and "sn".
    BlockFacing inFace = BlockFacing.FromFirstLetter(valve.Orientation[0]);
    BlockFacing outFace = BlockFacing.FromFirstLetter(valve.Orientation[1]);

    // Requires a connector back at the valve's own face; an adjacent network not plumbed in is skipped.
    var ba = Api.World.BlockAccessor;
    var inNet =
      NetworkSystem?.GetConnectedNetworkAcross(ba, Pos, inFace) as PipeNetwork;
    var outNet =
      NetworkSystem?.GetConnectedNetworkAcross(ba, Pos, outFace) as PipeNetwork;

    float moved =
      OverflowGas(inNet, outNet, outFace)
      + OverflowLiquid(inNet, outNet, outFace);

    bool venting = moved > 0f;
    if (Math.Abs(_lastVentVolume - moved) > 0.01f || venting != _venting)
      MarkDirty();
    _lastVentVolume = moved;
    _venting = venting;
  }

  /// <summary>Spills the input network's gas above the gate pressure into the output network, or to atmosphere with none.</summary>
  /// <returns>Litres actually moved.</returns>
  private float OverflowGas(
    PipeNetwork? inNet,
    PipeNetwork? outNet,
    BlockFacing outFace
  ) {
    var inState = inNet?.State;
    if (inState == null || inState.IsLiquid || inState.MaxVolume <= 0f)
      return 0f;

    float allowed = _gatePressure * inState.MaxVolume;
    if (inState.Volume <= allowed)
      return 0f;

    // Gas is not pushed into a run that carries water; the receiver rejects it.
    if (outNet?.State is { } os && os.IsLiquid)
      return 0f;

    float excess = inState.Volume - allowed;
    var ba = Api.World.BlockAccessor;
    float temp = inState.Temperature;
    string gasType = inState.MediumType;
    float inPressure = inState.Volume / inState.MaxVolume;

    if (outNet != null) {
      // Branches on the network, not State: a never-charged run has a null State, created lazily on
      // first production.
      bool leaking = outNet.State?.IsLeaking ?? false;

      // A leaking output is fed only the trickle its open ends shed; bypassLeakCap lifts the 1-atm cap.
      if (leaking) {
        float vent = outNet.ProduceGasMeasured(
          Math.Min(excess, IndustryValues.GasLeakRate),
          temp,
          gasType,
          ba,
          maxOutputPressure: float.MaxValue,
          bypassLeakCap: true
        );
        if (vent > 0f)
          inNet!.TryConsumeGas(vent, ba);
        return vent;
      }

      // Flow is downhill only: gas crosses only while the output run sits below the input pressure.
      float outMax = outNet.Nodes.Count * IndustryValues.LitresPerPipe;
      if (outMax <= 0f)
        return 0f;
      float outVol = outNet.State?.Volume ?? 0f;
      float outPressure = outVol / outMax;
      if (outPressure >= inPressure - 0.001f)
        return 0f;

      // Moves enough to equalise the two runs' pressures, capped at the excess above the gate.
      float equalise =
        (outMax * inState.Volume - inState.MaxVolume * outVol)
        / (inState.MaxVolume + outMax);
      float toMove = Math.Min(excess, equalise);
      if (toMove <= 0f)
        return 0f;

      float accepted = outNet.ProduceGasMeasured(
        toMove,
        temp,
        gasType,
        ba,
        maxOutputPressure: inPressure,
        bypassLeakCap: false
      );
      if (accepted > 0f)
        inNet!.TryConsumeGas(accepted, ba);
      return accepted;
    }

    // No output network: vents to atmosphere at the fixed open-end leak rate.
    float vented = inNet!.TryConsumeGas(
      Math.Min(excess, IndustryValues.GasLeakRate),
      ba
    );
    if (vented > 0f) {
      ExParticles.GasVent(Api.World, Pos, outFace, gasType);
      // The same swoosh a normal pipe's open end makes when it leaks gas.
      ExSounds.PlayAt(
        Api.World,
        Pos,
        ExSounds.Swoosh,
        range: 24f,
        volume: 0.6f
      );
    }
    return vented;
  }

  /// <summary>Spills the input network's water above the gate pressure into the output network, or sprayed out with none.</summary>
  /// <returns>Litres actually moved.</returns>
  private float OverflowLiquid(
    PipeNetwork? inNet,
    PipeNetwork? outNet,
    BlockFacing outFace
  ) {
    var inState = inNet?.State;
    if (
      inState == null
      || !inState.IsLiquid
      || inState.Volume <= 0f
      || inState.Pressure <= _gatePressure
    )
      return 0f;

    var ba = Api.World.BlockAccessor;
    float temp = inState.Temperature;
    float press = inState.Pressure;

    // Water is not drawn for a run that carries gas; it cannot be deposited there.
    if (outNet?.State is { } os && !os.IsLiquid && os.MediumType.Length > 0)
      return 0f;

    if (outNet != null) {
      float free =
        outNet.Nodes.Count * IndustryValues.LitresPerPipe
        - (outNet.State?.Volume ?? 0f);
      float move = Math.Min(inState.Volume, free);
      if (move <= 0f)
        return 0f;
      float drawn = inNet!.TryConsumeLiquid(move, ba);
      if (drawn > 0f)
        outNet.TryProduceLiquid(drawn, temp, press, ba);
      return drawn;
    }

    float spilled = inNet!.TryConsumeLiquid(
      Math.Min(inState.Volume, IndustryValues.LiquidLeakRate),
      ba
    );
    if (spilled > 0f) {
      ExParticles.WaterJet(Api.World, Pos, outFace);
      ExSounds.SplashSound(Api.World, Pos);
    }
    return spilled;
  }

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    dsc.AppendLine(
      Lang.Get(
        "iiex:gaspressurevalve-info-rating",
        ExMeasure.PressureRange(_gatePressure, MaxGatePressure)
      )
    );
    if (_lastVentVolume > 0f)
      dsc.AppendLine(Lang.Get("iiex:gaspressurevalve-info-overflow"));
  }

  protected override void DeclareState(ExBlockState state) =>
    state.Tree(
      "gatePressure",
      tree => tree.SetFloat("gatePressure", _gatePressure),
      // A save with no stored gate reads back as the 1 atm default.
      (tree, world) => {
        _gatePressure = tree.GetFloat("gatePressure", 1f);
        ShowGate();
      }
    );
}
