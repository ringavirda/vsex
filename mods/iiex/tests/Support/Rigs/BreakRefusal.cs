using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

/// <summary>A block behaviour that refuses every break and blast, as a reinforcement does, and counts how often it was
/// asked.</summary>
internal sealed class BreakRefusal(Block block) : BlockBehavior(block) {
  /// <summary>Breaks refused so far.</summary>
  public int Asked { get; private set; }

  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier,
    ref EnumHandling handling
  ) {
    Asked++;
    handling = EnumHandling.PreventDefault;
  }

  public override void OnBlockExploded(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos explosionCenter,
    EnumBlastType blastType,
    ref EnumHandling handling
  ) {
    Asked++;
    handling = EnumHandling.PreventDefault;
  }
}
