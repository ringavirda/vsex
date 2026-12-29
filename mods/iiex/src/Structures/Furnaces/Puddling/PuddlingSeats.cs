using System;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

/// <summary>The seats of the puddling furnace's hearth, firebox and roof against each other.</summary>
internal static class PuddlingSeats {
  // Each part's principal in the drawn frame of the hearth; where two standing parts disagree the first counts.
  private static readonly (Type Part, Vec3i Cell)[] Parts =
  [
    (typeof(BlockPuddlingHearth), new Vec3i(0, 0, 0)),
    (typeof(BlockPuddlingFirebox), PuddlingCasingLayout.FirePrincipal),
    (typeof(BlockPuddlingRoof), BlockPuddlingRoof.SeatFromHearth),
  ];

  /// <summary>Whether <paramref name="stand"/> may be placed: at its seat on another standing part only in that
  /// part's side and hand, elsewhere in any.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="stand">A variant of the hearth, firebox or roof.</param>
  /// <param name="at">The cell its principal is placed in.</param>
  public static bool Allows(IWorldAccessor world, Block stand, BlockPos at) =>
    FrameAt(world.BlockAccessor, stand, at) is not { } frame
    || PuddlingFrame.Of(stand) == frame;

  // The frame of the first standing part that has its seat for `part` at the cell; null away from every seat.
  private static PuddlingFrame? FrameAt(
    IBlockAccessor blocks,
    Block part,
    BlockPos at
  ) {
    Vec3i own = Array.Find(Parts, p => p.Part.IsInstanceOfType(part)).Cell;
    foreach ((Type other, Vec3i cell) in Parts) {
      if (other.IsInstanceOfType(part))
        continue;
      var toOther = new Vec3i(cell.X - own.X, cell.Y - own.Y, cell.Z - own.Z);
      foreach (bool mirrored in new[] { false, true })
        for (int angle = 0; angle < 360; angle += 90) {
          var frame = new PuddlingFrame(angle, mirrored);
          Block standing = blocks.GetBlock(frame.At(at, toOther));
          if (
            other.IsInstanceOfType(standing)
            && PuddlingFrame.Of(standing) == frame
          )
            return frame;
        }
    }
    return null;
  }
}
