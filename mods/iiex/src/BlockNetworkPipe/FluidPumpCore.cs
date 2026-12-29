using ExpandedLib;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockNetworkPipe;

/// <summary>Shared water-transfer helpers for the engine and hand-cranked fluid pumps.</summary>
public static class FluidPumpCore {
  /// <summary>The first fluid intake on <paramref name="net"/> that can currently draw water, or <c>null</c>.</summary>
  public static BlockEntityFluidIntake? FindIntake(
    IBlockAccessor ba,
    PipeNetwork? net
  ) {
    if (net == null)
      return null;
    foreach (var p in net.Nodes) {
      if (
        ba.GetBlockEntity(p) is BlockEntityFluidIntake intake
        && intake.CanIntake
      )
        return intake;
    }
    return null;
  }

  /// <summary>Litres of water the output network can still accept.</summary>
  public static float OutputFreeCapacity(PipeNetwork? net) =>
    net == null
      ? 0f
      : net.Nodes.Count * IndustryValues.LitresPerPipe
        - (net.State?.Volume ?? 0f);
}
