using ExpandedLib.Registries;

namespace IronIndustryExpanded.BlockStructures.Engine.BlockEntities;

/// <summary>
/// The Watt engine: the cheap, iron-buildable, low-pressure tier. Runs on the 2-4 atm
/// band a Cornish boiler supplies, draws a fixed 30 L/s of steam while running, and has
/// no control rods. Behavior lives in <see cref="BlockEntityEngine"/>.
/// </summary>
[BlockEntityRegister]
public class BlockEntityEngineWatt : BlockEntityEngine {
  // This art wraps the front cover in "Cube2"; "Cube21" is a bare leaf under it.
  protected override string[] BrokenHiddenElements => ["Cube2", "Piston"];

  protected override float MaxPowerValue => IiexValues.WattEngineMaxPower;
  protected override float EngagePressure =>
    IiexValues.WattEngineEngagePressure;
  protected override float BreakPressure => IiexValues.WattEngineBreakPressure;
  protected override float RunSteamRate => IiexValues.WattEngineSteamRate;
  protected override float RunPower => IiexValues.WattEngineMaxPower;
  protected override float RunWaterOutput => IiexValues.WattEngineWaterRate;
}
