using ExpandedLib.Industry.MechanicalPower;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkEnergy;

/// <summary>The turn sense of a part drawn turning about its local +Z axis on a block that takes one of the four side
/// rotations.</summary>
internal static class RunTurn {
  private static readonly BlockFacing[] ZEndBySteps =
  [
    BlockFacing.SOUTH,
    BlockFacing.EAST,
    BlockFacing.NORTH,
    BlockFacing.WEST,
  ];

  /// <summary>The sign that turns such a part with a vanilla axle on the face the block's rotation puts its +Z end on.</summary>
  /// <param name="rotateY">The shape's rotation about Y in degrees, a multiple of 90.</param>
  /// <returns>+1 or -1; multiply the run's angle by it.</returns>
  public static int Sign(float rotateY) =>
    MPAnim.FaceSign(ZEndBySteps[((int)(rotateY / 90f) % 4 + 4) % 4]);
}
