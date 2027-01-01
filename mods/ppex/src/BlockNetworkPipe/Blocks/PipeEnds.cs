using System.Collections.Generic;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace PipesAndPowerExpanded.BlockNetworkPipe.Blocks;

/// <summary>What shuts an open end of a ppex pipe.</summary>
internal static class PipeEnds {
  /// <summary>First code parts of the machine blocks smex 0.10.1 and older ship without
  /// <see cref="IShutsPipeEnd"/>.</summary>
  private static readonly HashSet<string> UnmarkedSmexParts =
  [
    "blastfurnacedoor",
    "hopperbell",
    "hopperreinforced",
    "converter",
    "convertercontrol",
    "convertertransmission",
    "cowperstoveheatsink",
  ];

  /// <summary>Whether the block across <paramref name="face"/> of <paramref name="node"/> shuts its end: a
  /// machine's block, any cell of one the game itself lays over several, or its filler, the port of a fitting that does not carry the run on (a shut valve), or
  /// a block whose whole face toward the pipe is solid.</summary>
  public static bool IsShut(
    IBlockAccessor blockAccessor,
    BlockNetworkNode node,
    BlockPos pos,
    BlockFacing face
  ) {
    BlockPos neighbourPos = pos.AddCopy(face);
    Block neighbour = blockAccessor.GetBlock(neighbourPos);
    return IsMachine(neighbour)
      || neighbour is BlockMultiblock part
        && IsMachine(
          blockAccessor.GetBlock(neighbourPos.AddCopy(part.OffsetInv))
        )
      || MeetsPort(blockAccessor, node, neighbour, neighbourPos, face)
      || NetworkFaces.ClosesOpening(blockAccessor, neighbourPos, face.Opposite);
  }

  private static bool IsMachine(Block block) =>
    block is IShutsPipeEnd or IFillerHost or BlockStructureFiller
    || block.Code?.Domain == "smex"
      && UnmarkedSmexParts.Contains(block.FirstCodePart());

  private static bool MeetsPort(
    IBlockAccessor blockAccessor,
    BlockNetworkNode node,
    Block neighbour,
    BlockPos neighbourPos,
    BlockFacing face
  ) =>
    neighbour is BlockNetworkNode port
    && port.NetworkType == node.NetworkType
    && port.HasConnectorAt(blockAccessor, neighbourPos, face.Opposite)
    && port.AcceptsNeighbour(node)
    && node.AcceptsNeighbour(port);
}
