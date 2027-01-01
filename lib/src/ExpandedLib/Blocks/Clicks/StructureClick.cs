using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Blocks;

/// <summary>One right-click on a machine, read once, as every handler of its <see cref="ClickPipeline"/> gets
/// it.</summary>
/// <param name="World">The world of the click; its <c>Side</c> tells the client's call from the server's.</param>
/// <param name="Player">The clicking player.</param>
/// <param name="PrincipalSelection">The selection moved to the principal's cell, box id kept.</param>
/// <param name="ClickedCell">The cell clicked: a footprint cell, or the principal's own for a direct
/// click.</param>
/// <param name="Id">The control id the handler was registered for; null for the body and for the handlers of
/// <see cref="ClickPipeline.Before"/> and <see cref="ClickPipeline.Rule"/>.</param>
/// <param name="Held">The stack in the player's active hotbar slot, or null for an empty hand.</param>
/// <param name="Shift">Whether the player holds the shift key.</param>
/// <param name="Ctrl">Whether the player holds the ctrl key.</param>
public sealed record StructureClick(
  IWorldAccessor World,
  IPlayer Player,
  BlockSelection PrincipalSelection,
  BlockPos ClickedCell,
  string? Id,
  ItemStack? Held,
  bool Shift,
  bool Ctrl
) {
  /// <summary>Whether the click offers a held block to the engine for placing: shift with a block in the
  /// active hand.</summary>
  internal bool PlacesBlock => Shift && Held?.Class == EnumItemClass.Block;

  /// <summary>Whether the click is meant for the next stage of an unfinished principal: the hand holds the tool
  /// the stage names, or the player is creative and holds Ctrl. The materials are not asked. A
  /// <see cref="ClickPipeline.Before"/> rule that refuses work on an unfinished machine passes such a click
  /// on.</summary>
  public bool PaysStage =>
    World
      .BlockAccessor.GetBlockEntity(PrincipalSelection.Position)
      ?.GetBehavior<ExRightClickConstructable>()
      ?.PaysByHand(Player) == true;
}
