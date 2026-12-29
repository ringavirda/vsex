using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>The burn an entity takes from standing on hot charge or over a lit furnace's open top: vanilla's burning coal
/// pile, one fire damage a second and an eighth chance to ignite.</summary>
internal static class FurnaceBurn {
  /// <summary>Entity attribute vanilla's coal pile stamps with the time of its last burn; shared so a coal pile and a
  /// furnace never burn one entity twice in a second.</summary>
  public const string LastBurnKey = "lastCoalBurnTick";

  /// <summary>Chance a burn ignites the entity.</summary>
  public const double IgniteChance = 0.125;

  private const long IntervalMs = 1000;

  /// <summary>Burns <paramref name="entity"/> by 1 fire damage when its last burn was over a second ago, and sets it
  /// alight one time in eight. Server side only.</summary>
  /// <param name="world">The server world, whose clock and random stream are used.</param>
  /// <param name="entity">The entity standing on the heat.</param>
  /// <param name="pos">Block position recorded as the damage source.</param>
  /// <returns>True when the entity took the hit.</returns>
  public static bool Apply(IWorldAccessor world, Entity entity, BlockPos pos) {
    long now = world.ElapsedMilliseconds;
    long last = entity.Attributes.GetLong(LastBurnKey);
    bool hit = false;
    if (now - last > IntervalMs) {
      entity.ReceiveDamage(
        new DamageSource {
          DamageTier = 0,
          Source = EnumDamageSource.Block,
          SourcePos = pos.ToVec3d(),
          Type = EnumDamageType.Fire,
        },
        1f
      );
      entity.Attributes.SetLong(LastBurnKey, now);
      if (world.Rand.NextDouble() < IgniteChance)
        entity.Ignite();
      hit = true;
    }
    if (last > now)
      entity.Attributes.SetLong(LastBurnKey, now);
    return hit;
  }
}
