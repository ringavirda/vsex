using System;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

internal static class StandingEntity {
  /// <summary>Stands a player, or an animal, in <paramref name="cell"/> of <paramref name="world"/>.</summary>
  /// <returns>Takes it away again.</returns>
  internal static Action In(TestWorld world, BlockPos cell, bool animal) {
    Entity entity = animal ? new EntityAgent() : new EntityPlayer();
    BlockPos at = cell.Copy();
    bool gone = false;
    world
      .World.GetIntersectingEntities(
        Arg.Any<BlockPos>(),
        Arg.Any<Cuboidf[]>(),
        Arg.Any<ActionConsumable<Entity>>()
      )
      .Returns(call =>
        !gone
        && call.ArgAt<BlockPos>(0).Equals(at)
        && call.ArgAt<ActionConsumable<Entity>>(2)(entity)
          ? [entity]
          : Array.Empty<Entity>()
      );
    return () => gone = true;
  }
}
