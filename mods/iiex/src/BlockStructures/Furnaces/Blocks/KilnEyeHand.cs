using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces.Blocks;

/// <summary>Which jamb a placed draw eye's door hangs on, <c>left</c> or <c>right</c> seen from in front
/// of the eye.</summary>
internal static class KilnEyeHand {
  /// <summary>Where the door of an eye placed on <paramref name="cell"/> facing <paramref name="outward"/>
  /// hangs: on the outer jamb when one neighbour eye stands beside the cell, else on the side the aim fell
  /// on.</summary>
  /// <param name="world">Reads the eyes beside the cell.</param>
  /// <param name="cell">The cell the eye is placed in.</param>
  /// <param name="outward">The way the eye faces, away from the kiln.</param>
  /// <param name="hit">The hit in the placed cell's own frame, 0 to 1 on each axis.</param>
  public static string Pick(
    IBlockAccessor world,
    BlockPos cell,
    BlockFacing outward,
    Vec3d? hit
  ) {
    BlockFacing right = outward.GetCCW();
    bool onRight = IsEyeBeside(world, cell, right, outward);
    bool onLeft = IsEyeBeside(world, cell, right.Opposite, outward);
    if (onRight != onLeft)
      return onRight ? "left" : "right";

    double along = right.Axis == EnumAxis.X ? hit?.X ?? 0.5 : hit?.Z ?? 0.5;
    if (right.Normali.X + right.Normali.Z < 0)
      along = 1 - along;
    return along < 0.5 ? "left" : "right";
  }

  /// <summary>The click of a placement in the frame of the cell the block goes into.</summary>
  /// <param name="selection">The placement's selection; its hit is relative to the clicked block, which is the neighbour across <see cref="BlockSelection.Face"/> when <see cref="BlockSelection.DidOffset"/>.</param>
  /// <returns>The hit on each axis, clamped to 0 to 1; null when the selection carries no hit.</returns>
  public static Vec3d? HitInCell(BlockSelection selection) {
    if (selection.HitPosition is not { } hit)
      return null;
    Vec3i shift = selection.DidOffset
      ? selection.Face.Opposite.Normali
      : Vec3i.Zero;
    return new Vec3d(
      GameMath.Clamp(hit.X + shift.X, 0, 1),
      GameMath.Clamp(hit.Y + shift.Y, 0, 1),
      GameMath.Clamp(hit.Z + shift.Z, 0, 1)
    );
  }

  private static bool IsEyeBeside(
    IBlockAccessor world,
    BlockPos cell,
    BlockFacing toward,
    BlockFacing outward
  ) {
    Block beside = world.GetBlock(cell.AddCopy(toward));
    return beside.Variant?["type"] == "kilneye"
      && beside.Variant["side"]
        == ExpandedLib.Helpers.ExOrientation.TokenOf(outward, asLetter: true);
  }
}
