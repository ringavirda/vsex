using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;

/// <summary>
/// The vanilla face of the take-off: the iron-to-vanilla link on the footprint cell where the vanilla axles meet the
/// block, taking its axis from the cell's connector face as the structure's orientation has placed it.
/// </summary>
[BlockEntityBehaviorRegister]
public class BEBehaviorTakeoffPort(BlockEntity blockentity)
  : BEBehaviorMpTakeoff(blockentity),
    IFillerHostedBehavior {
  /// <inheritdoc/>
  public void ConfigureFromFiller(
    BlockPos? principal,
    BlockFacing? connectorFace,
    JsonObject? properties
  ) {
    if (connectorFace == null)
      return;
    Configure(
      properties?["ratio"].AsFloat(DefaultRatio) ?? DefaultRatio,
      properties?["ratedNm"].AsFloat(DefaultRatedNm) ?? DefaultRatedNm,
      connectorFace,
      connectorFace.Opposite
    );
  }
}
