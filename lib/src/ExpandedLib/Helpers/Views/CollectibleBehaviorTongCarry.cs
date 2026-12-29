using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;

namespace ExpandedLib.Helpers;

// Ends a long item's two-handed carry while it is hot and the left hand holds tongs, on the game's condition for
// drawing a piece in them.
[CollectibleBehaviorRegister("ExTongCarry", PrefixModId = false)]
internal sealed class CollectibleBehaviorTongCarry(CollectibleObject collObj)
  : CollectibleBehavior(collObj) {
  public override string GetHeldTpIdleAnimation(
    ItemSlot activeHotbarSlot,
    Entity forEntity,
    EnumHand hand,
    ref EnumHandling bhHandling
  ) {
    if (
      activeHotbarSlot.Itemstack is { } stack
      && forEntity is EntityAgent agent
      && agent.LeftHandItemSlot?.Itemstack?.ItemAttributes?.IsTrue(
        "heatResistant"
      ) == true
      && stack.Collectible.GetTemperature(forEntity.World, stack)
        > GlobalConstants.TooHotToTouchTemperature
    ) {
      bhHandling = EnumHandling.PreventDefault;
      return null!;
    }
    return base.GetHeldTpIdleAnimation(
      activeHotbarSlot,
      forEntity,
      hand,
      ref bhHandling
    );
  }
}
