using System.Linq;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace SteelmakingExpanded.Tests;

/// <summary>Stops every break and every blast of its block, as a reinforcement does.</summary>
internal sealed class RefusingBehavior(Block block) : BlockBehavior(block) {
  /// <summary>A shallow copy of <paramref name="block"/> under the same code and id that refuses to go; the block
  /// itself, which other tests share, is left as it was.</summary>
  public static Block Guarded(Block block) {
    var copy = (Block)
      typeof(object)
        .GetMethod(
          nameof(MemberwiseClone),
          BindingFlags.Instance | BindingFlags.NonPublic
        )!
        .Invoke(block, null)!;
    Guard(copy);
    return copy;
  }

  /// <summary>Puts the behaviour on <paramref name="block"/> itself.</summary>
  public static void Guard(Block block) =>
    block.BlockBehaviors = [
      .. block.BlockBehaviors ?? [],
      new RefusingBehavior(block),
    ];

  /// <summary>Takes the behaviour off <paramref name="block"/> again.</summary>
  public static void Release(Block block) =>
    block.BlockBehaviors = [
      .. block.BlockBehaviors.Where(b => b is not RefusingBehavior),
    ];

  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier,
    ref EnumHandling handling
  ) => handling = EnumHandling.PreventDefault;

  public override void OnBlockExploded(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos explosionCenter,
    EnumBlastType blastType,
    ref EnumHandling handling
  ) => handling = EnumHandling.PreventDefault;
}
