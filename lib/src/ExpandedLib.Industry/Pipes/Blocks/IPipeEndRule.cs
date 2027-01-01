using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Pipes;

/// <summary>
/// Implemented by a pipe node block that decides itself what shuts its open ends. The end of a node
/// block without it is shut by any block but air.
/// </summary>
public interface IPipeEndRule {
  /// <summary>Whether the end at <paramref name="face"/> is shut, so the run loses nothing through it. Asked each network
  /// step on the server, for a face no neighbour joins and no vent claims; never for a neighbour in an unloaded
  /// chunk. Must not change the world.</summary>
  /// <param name="blockAccessor">Reads the neighbour block.</param>
  /// <param name="pos">The node's position.</param>
  /// <param name="face">The face of the node whose end is open.</param>
  bool IsEndShut(IBlockAccessor blockAccessor, BlockPos pos, BlockFacing face);
}
