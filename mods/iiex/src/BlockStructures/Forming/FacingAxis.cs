using System.Linq;
using ExpandedLib.Networks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Forming;

/// <summary>
/// The four-facing orientation tokens (<c>n</c>, <c>e</c>, <c>s</c>, <c>w</c>) of a machine whose worked side lies
/// toward the named face: the turn from the token the drawing is authored in, and, for a machine whose shaft runs
/// along one axis, the faces its shaft ends are on.
/// </summary>
internal static class FacingAxis {
  /// <summary>Rotation in degrees applied to a footprint authored under one token to reach a placed token: 90 for
  /// each quarter turn along the cycle south, east, north, west.</summary>
  /// <param name="token">The placed orientation token; anything else counts as <c>s</c>.</param>
  /// <param name="authored">The token the shape and footprint are authored in.</param>
  /// <returns>0, 90, 180 or 270.</returns>
  public static int Angle(string? token, string authored) =>
    (QuarterTurns(token) - QuarterTurns(authored) + 4) % 4 * 90;

  private static int QuarterTurns(string? token) =>
    token switch {
      "e" => 1,
      "n" => 2,
      "w" => 3,
      _ => 0,
    };

  /// <summary>The faces a shaft running along the facing's own axis ends on.</summary>
  /// <param name="token">The orientation token; null when the block has none.</param>
  /// <returns>Both faces of the axis; null when <paramref name="token"/> is null.</returns>
  public static BlockFacing[]? AlongFacing(string? token) =>
    token switch {
      "n" or "s" => [BlockFacing.NORTH, BlockFacing.SOUTH],
      "e" or "w" => [BlockFacing.EAST, BlockFacing.WEST],
      _ => null,
    };

  /// <summary>The faces a shaft running across the facing's axis ends on.</summary>
  /// <param name="token">The orientation token; null when the block has none.</param>
  /// <returns>Both faces of the other horizontal axis; null when <paramref name="token"/> is null.</returns>
  public static BlockFacing[]? AcrossFacing(string? token) =>
    token switch {
      "n" or "s" => [BlockFacing.EAST, BlockFacing.WEST],
      "e" or "w" => [BlockFacing.NORTH, BlockFacing.SOUTH],
      _ => null,
    };

  /// <summary>The tokens whose shaft ends meet the network neighbours of a cell: every end must lie on no neighbour
  /// of the same network that offers no connector back, and, when any neighbour offers one, at least one end on such
  /// a neighbour.</summary>
  /// <param name="node">The block being placed.</param>
  /// <param name="world">The accessor to read the six neighbours from.</param>
  /// <param name="pos">The cell the block would fill.</param>
  /// <param name="type">The block's type, keying the tokens it allows.</param>
  /// <param name="endsOf">The shaft end faces of a token.</param>
  /// <returns>The allowed tokens that fit, in the order the type lists them; empty when the type lists none.</returns>
  public static string[] Fitting(
    BlockNetworkNode node,
    IBlockAccessor world,
    BlockPos pos,
    string type,
    System.Func<string?, BlockFacing[]?> endsOf
  ) {
    if (!node.AllowedOrientations.TryGetValue(type, out string[]? tokens))
      return [];

    string network = ((INetworkMember)node).NetworkTypeAt(world, pos);
    bool anyRequired = false;
    bool[] required = new bool[6];
    bool[] forbidden = new bool[6];
    foreach (BlockFacing face in BlockFacing.ALLFACES) {
      BlockPos at = pos.AddCopy(face);
      Block neighbour = world.GetBlock(at);
      if (
        !BlockNetworkModSystem.IsCompatibleNetworkBlockAt(
          world,
          at,
          neighbour,
          network
        ) || neighbour is not INetworkConnector connector
      )
        continue;
      if (
        ((INetworkMember)connector).DrawnConnectorAt(world, at, face.Opposite)
      ) {
        required[face.Index] = true;
        anyRequired = true;
      } else
        forbidden[face.Index] = true;
    }

    return
    [
      .. tokens.Where(t =>
      {
        BlockFacing[] ends = endsOf(t) ?? [];
        return !ends.Any(f => forbidden[f.Index])
          && (!anyRequired || ends.Any(f => required[f.Index]));
      }),
    ];
  }
}
