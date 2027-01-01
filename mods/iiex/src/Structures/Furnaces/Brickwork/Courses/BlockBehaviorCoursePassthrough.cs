using System.Collections.Generic;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;

/// <summary>Counts the irons of the courses a pipe passthrough joins when it is set, broken or blown up, see
/// <see cref="PaidIron"/>.</summary>
[BlockBehaviorRegister]
internal sealed class BlockBehaviorCoursePassthrough(Block block)
  : BlockBehavior(block) {
  private (BlockPos At, List<PaidIron.Course> Courses, bool Drops)? _broken;

  /// <inheritdoc/>
  public override bool DoPlaceBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ItemStack byItemStack,
    ref EnumHandling handling
  ) {
    handling = EnumHandling.PreventDefault;
    return PaidIron.Place(
      world,
      blockSel.Position,
      byPlayer,
      () => {
        world.BlockAccessor.SetBlock(
          block.BlockId,
          blockSel.Position,
          byItemStack
        );
        return true;
      }
    );
  }

  /// <summary>Notes the courses the passthrough stands in; <see cref="OnBlockRemoved"/> settles them. A break that
  /// leaves the passthrough standing is forgotten by the next tick.</summary>
  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier,
    ref EnumHandling handling
  ) {
    if (world.Side != EnumAppSide.Server)
      return;
    _broken = (
      pos.Copy(),
      PaidIron.Around(world, pos, []),
      PaidIron.Drops(byPlayer)
    );
    world.RegisterCallback(_ => _broken = null, 0);
  }

  /// <inheritdoc/>
  public override void OnBlockRemoved(
    IWorldAccessor world,
    BlockPos pos,
    ref EnumHandling handling
  ) {
    if (_broken is not { } noted || !noted.At.Equals(pos))
      return;
    _broken = null;
    PaidIron.Settle(world, noted.Courses, noted.At, noted.Drops);
  }

  /// <inheritdoc/>
  public override void OnBlockExploded(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos explosionCenter,
    EnumBlastType blastType,
    ref EnumHandling handling
  ) => PaidIron.Explode(world, pos);
}
