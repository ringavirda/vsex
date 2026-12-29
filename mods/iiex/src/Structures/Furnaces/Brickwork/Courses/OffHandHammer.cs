using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;

/// <summary>The hammer a hoop or a band is driven with.</summary>
public static class OffHandHammer {
  /// <summary>Whether <paramref name="byEntity"/> may drive a hoop or a band: a hammer in the off hand, or a creative player holding Ctrl.</summary>
  /// <param name="creative">Whether the player is in creative mode.</param>
  public static bool Held(EntityAgent byEntity, bool creative) =>
    (creative && byEntity.Controls.CtrlKey)
    || byEntity.LeftHandItemSlot?.Itemstack?.Collectible?.Tool
      == EnumTool.Hammer;
}
