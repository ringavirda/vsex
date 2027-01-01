using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;

/// <summary>Tells the owner of a ring of courses when a player lays or breaks a brick of it, see
/// <see cref="CourseRing.Changed"/>.</summary>
internal sealed class CourseWatch : ModSystem {
  public override bool ShouldLoad(EnumAppSide forSide) =>
    forSide == EnumAppSide.Server;

  public override void StartServerSide(ICoreServerAPI api) {
    api.Event.DidPlaceBlock += (_, _, at, _) =>
      OnChanged(
        api.World,
        at.Position,
        api.World.BlockAccessor.GetBlock(at.Position)
      );
    api.Event.DidBreakBlock += (_, broken, at) =>
      OnChanged(api.World, at.Position, api.World.GetBlock(broken));
  }

  /// <summary>Answers a placed or broken <paramref name="block"/> at <paramref name="pos"/>; a block that is no
  /// brick is passed over before any ring is sought.</summary>
  internal static void OnChanged(
    IWorldAccessor world,
    BlockPos pos,
    Block? block
  ) {
    if (block?.Code != null && CourseRing.IsBrick(block))
      CourseRing.Changed(world, pos);
  }
}
