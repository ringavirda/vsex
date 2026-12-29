using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockStructures.Crafting.Blocks;

/// <summary>Clicks shared by the bench and the drawing table.</summary>
internal static class StationClick {
  /// <summary>True when the player is sneaking with a block in the active hand. The client tries to place
  /// that block first and sends the click to the station only when the placement failed, as it does against
  /// the station's own filler cells; the station then takes no verb, so the window stays shut.</summary>
  public static bool PlacesBlock(IPlayer byPlayer) =>
    byPlayer.Entity?.Controls.ShiftKey == true
    && byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Class
      == EnumItemClass.Block;
}
