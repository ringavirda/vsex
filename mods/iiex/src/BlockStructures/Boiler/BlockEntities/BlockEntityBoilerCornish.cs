using ExpandedLib.Registries;

namespace IronIndustryExpanded.BlockStructures.Boiler.BlockEntities;

/// <summary>The Cornish boiler: the cheap, iron-buildable entry tier, capped at 5 atm.</summary>
[BlockEntityRegister]
public class BlockEntityBoilerCornish : BlockEntityBoiler {
  protected override float Capacity => IiexValues.CornishBoilerCapacity;
  protected override float MinBoilWater => IiexValues.CornishBoilerMinBoilWater;
  protected override float MaxBoilWater => IiexValues.CornishBoilerMaxBoilWater;
  protected override float SteamPerSecond =>
    IiexValues.CornishBoilerSteamPerSecond;

  protected override float MaxOutputPressure =>
    IiexValues.CornishBoilerMaxOutputPressure;
  protected override int ExplosionRadius =>
    IiexValues.CornishBoilerExplosionRadius;
}
