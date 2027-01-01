using System;
using ExpandedLib;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Registries;
using PipesAndPowerExpanded.BlockNetworkPipe.BlockEntities;
using PipesAndPowerExpanded.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace PipesAndPowerExpanded.BlockStructures.Engine.BlockEntities;

/// <summary>
/// Engine sub-machine: a water pump. The pump is not the source - the fluid intake is the
/// generator. While powered it makes an intake on the bottom (source) network produce water and
/// transfers the same volume into the left (water-line) network at a pressure proportional to the
/// engine's inlet steam. With no intake it still runs but moves nothing.
/// </summary>
[BlockEntityRegister]
public class BlockEntityEngineFluidPump : BlockEntityEngineSubmachine {
  /// <summary>True while the pump has an active intake on its source line and is moving water;
  /// synced to clients to drive the water-drawing loop sound.</summary>
  private bool _drawingWater;

  /// <summary>What kept the delivery run from taking water on the last work tick; synced.</summary>
  private DeliveryFault _deliveryFault;

  private readonly ExSoundLoop _waterSound = new(ExSounds.Watering, 0.6f);

  protected override string? OutputInfo(float power) =>
    _drawingWater && WaterLine.FaultKey(_deliveryFault) is { } fault
      ? Lang.Get(fault)
      : Lang.Get(
        _drawingWater
          ? "ppex:enginefluidpump-info-pumping"
          : "ppex:enginefluidpump-info-nointake",
        ExMeasure.FlowRate(PpexValues.PumpWaterPerSecond * power),
        ExMeasure.Pressure(
          ExMeasure.GaugeAtm(
            (Engine?.InletPressure ?? 0f) * PpexValues.SteamEngineEfficiency
          )
        )
      );

  protected override void DoWork(float power, float dt) {
    WaterLine.Hold(this, null, 0f);
    if (power <= 0f) {
      SetWork(false, DeliveryFault.None);
      return;
    }

    var ba = Api.World.BlockAccessor;
    PipeNetwork? bottomNet = ConnectedNetwork(BlockFacing.DOWN);
    PipeNetwork? leftNet = ConnectedNetwork(LeftFace);

    BlockEntityFluidIntake? intake = FindIntake(bottomNet);
    SetWork(intake != null, WaterLine.FaultOf(leftNet));
    if (intake == null)
      return;

    float pressure =
      (Engine?.InletPressure ?? 0f) * PpexValues.SteamEngineEfficiency;
    float amount = PpexValues.PumpWaterPerSecond * power * dt;

    float move = Math.Min(amount, WaterLine.Room(leftNet));
    float drawn = bottomNet?.TryConsumeLiquid(move, ba) ?? 0f;
    if (drawn > 0f)
      leftNet?.TryProduceLiquid(drawn, 20f, pressure, ba);
    WaterLine.Hold(this, leftNet, pressure);

    intake.ProduceWater(amount, 20f, ba);
  }

  protected override void OnIdleProductionTick(float dt) =>
    WaterLine.Hold(this, null, 0f);

  /// <summary>Updates the synced work state, syncing to clients only on change.</summary>
  private void SetWork(bool drawing, DeliveryFault fault) {
    if (drawing == _drawingWater && fault == _deliveryFault)
      return;
    _drawingWater = drawing;
    _deliveryFault = fault;
    MarkDirty();
  }

  /// <summary>The first fluid intake on <paramref name="net"/> that can currently draw water, or <c>null</c>.</summary>
  private BlockEntityFluidIntake? FindIntake(PipeNetwork? net) {
    if (net == null)
      return null;
    var ba = Api.World.BlockAccessor;
    foreach (var p in net.Nodes) {
      if (
        ba.GetBlockEntity(p) is BlockEntityFluidIntake intake
        && intake.CanIntake
      )
        return intake;
    }
    return null;
  }

  /// <summary>
  /// Runs a watering trickle loop while the pump is actually drawing water, on top of the
  /// shared piston-stroke sounds - the same loop the manual fluid pump uses.
  /// </summary>
  protected override void OnClientStateTick(float dt) =>
    _waterSound.Update(Api, Pos, _drawingWater);

  private void DisposeSounds() => _waterSound.Dispose();

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    tree.SetBool("drawingWater", _drawingWater);
    tree.SetInt("deliveryFault", (int)_deliveryFault);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    _drawingWater = tree.GetBool("drawingWater");
    _deliveryFault = (DeliveryFault)tree.GetInt("deliveryFault");
  }

  public override void OnBlockRemoved() {
    DisposeSounds();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    DisposeSounds();
    base.OnBlockUnloaded();
  }
}
