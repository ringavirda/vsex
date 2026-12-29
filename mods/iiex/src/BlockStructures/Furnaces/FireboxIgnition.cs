using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>The flame-holding rules of a firebox block, answered for the furnace it feeds.</summary>
internal static class FireboxIgnition {
  /// <summary>Seconds a flame is held on a bed before it catches, as at a vanilla firepit.</summary>
  public const float HoldSeconds = 3f;

  /// <summary>A held flame catches a bed holding any fuel once held for <see cref="HoldSeconds"/>. Not ignitable, with the default hold suppressed as on a coal pile, when <paramref name="furnace"/> is null, lit, incomplete, choked, unbuilt or no source of heat; a furnace refusing for a reason other than lit or no heat sends it to the player as an in-game error, once a hold.</summary>
  public static EnumIgniteState Try(
    EntityAgent byEntity,
    BlockEntityFireboxFurnace? furnace,
    float secondsIgniting
  ) {
    if (furnace is not { CanIgnite: true }) {
      FlameRefusal.Say(byEntity, furnace?.IgniteRefusal);
      return EnumIgniteState.NotIgnitablePreventDefault;
    }
    return secondsIgniting >= HoldSeconds
      ? EnumIgniteState.IgniteNow
      : EnumIgniteState.Ignitable;
  }

  /// <summary>Lights <paramref name="furnace"/> on the server once the hold has run.</summary>
  public static void Over(
    IWorldAccessor world,
    BlockEntityFireboxFurnace? furnace,
    float secondsIgniting,
    ref EnumHandling handling
  ) {
    if (secondsIgniting < HoldSeconds - 0.05f)
      return;
    handling = EnumHandling.PreventDefault;
    if (world.Side == EnumAppSide.Server)
      furnace?.TryIgnite();
  }

  /// <summary>A lit furnace lights a held torch after two seconds, as a burning coal pile does.</summary>
  public static EnumIgniteState Stack(
    BlockEntityFireboxFurnace? furnace,
    float secondsIgniting
  ) {
    if (furnace is not { Lit: true })
      return EnumIgniteState.NotIgnitable;
    return secondsIgniting > 2f
      ? EnumIgniteState.IgniteNow
      : EnumIgniteState.Ignitable;
  }
}
