using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Structures;

/// <summary>The order a megablock is placed and refused in.</summary>
internal static class MegablockPlacing {
  /// <summary>Places <paramref name="held"/>: the hand-assembly gate, the lift, the variant
  /// <see cref="MegablockStands.Shown"/> names for the lifted cell and the ask held for
  /// <paramref name="player"/>, the <see cref="IMegablockFootprint.PlacingCell"/> of that variant, its <see cref="IMegablockPlacement.SiteRefusal"/>,
  /// <see cref="IMegablockFootprint.StandAllowed"/> and <c>CanPlaceBlock</c>, then its
  /// <c>DoPlaceBlock</c>. Takes the ask, placed or not.</summary>
  /// <param name="world">The world placed in.</param>
  /// <param name="player">The placing player.</param>
  /// <param name="held">The block asked to be placed; it answers <see cref="MegablockFootprint.Of"/>.</param>
  /// <param name="stack">The stack the placement is made with; it may be an item's.</param>
  /// <param name="selection">The placement selection, offset across the aimed face and not lifted.</param>
  /// <param name="failureCode">Why the placement was refused.</param>
  /// <param name="askBehaviours">Whether the held block's other behaviours decide the placement first, as
  /// <c>Block.TryPlaceBlock</c> asks them; false for a caller that is itself one of them.</param>
  /// <returns>What <c>DoPlaceBlock</c> returned; false when the placement is refused and
  /// <see cref="MegablockFootprint.GiveBack"/> run for its seat, with <c>__ignore__</c> where <see cref="LeavesToOutline"/> holds for a block that is turned.</returns>
  public static bool Try(
    IWorldAccessor world,
    IPlayer player,
    Block held,
    ItemStack stack,
    BlockSelection selection,
    ref string failureCode,
    bool askBehaviours = false
  ) {
    MegablockStandAsk? asked = MegablockStands.Take(
      world,
      player,
      selection.Position
    );
    if (
      Placed(
        world,
        player,
        held,
        stack,
        selection,
        asked,
        ref failureCode,
        askBehaviours
      )
    )
      return true;
    BlockSelection placing = CollectibleBehaviorMegablockPreview.Lifted(
      world,
      held,
      selection
    );
    if (MegablockStands.Shown(world, player, held, placing, asked) is { } shown)
      MegablockFootprint.GiveBack(
        world,
        shown,
        CollectibleBehaviorMegablockPreview
          .Seated(world, held, shown, placing)
          .Position
      );
    return false;
  }

  private static bool Placed(
    IWorldAccessor world,
    IPlayer player,
    Block held,
    ItemStack stack,
    BlockSelection selection,
    MegablockStandAsk? asked,
    ref string failureCode,
    bool askBehaviours
  ) {
    if (
      LeavesToOutline(world, player, selection)
      && MegablockStands.Of(world, held, selection.Position).Count > 0
    ) {
      failureCode = "__ignore__";
      return false;
    }
    if (
      HandAssemblyGate.Refuses(world, player, stack, selection, ref failureCode)
    )
      return false;
    BlockSelection placing = CollectibleBehaviorMegablockPreview.Lifted(
      world,
      held,
      selection
    );
    if (
      HandAssemblyGate.PlacesFirst(
        world,
        player,
        stack,
        placing,
        ref failureCode,
        out bool placedFirst
      )
    )
      return placedFirst;
    if (
      askBehaviours
      && Decided(world, player, held, stack, placing, ref failureCode)
        is { } decided
    )
      return decided;

    Block? variant = MegablockStands.Shown(world, player, held, placing, asked);
    if (variant == null) {
      // A null from the block's own PlacedBlock is no missing state.
      if (
        held.GetBehavior<BlockBehaviorExOrientable>()
          is { IsNetworkOriented: false } turn
        && turn.OrientedBlock(world, player, placing) == null
      )
        turn.ReportMissing(world, player, placing);
      failureCode = "cantplace";
      return false;
    }
    placing = CollectibleBehaviorMegablockPreview.Seated(
      world,
      held,
      variant,
      placing
    );
    if (
      (variant as IMegablockPlacement)?.SiteRefusal(world, placing) is { } site
    ) {
      failureCode = site;
      return false;
    }
    if (!MegablockFootprint.Of(held)!.StandAllowed(world, variant, placing)) {
      failureCode = "exlib-noorientation";
      return false;
    }
    return variant.CanPlaceBlock(world, player, placing, ref failureCode)
      && variant.DoPlaceBlock(world, player, placing, stack);
  }

  /// <summary>Whether a placement leaves the click to the aimed block: the player makes the outline gesture and
  /// the aimed cell, the one behind the placing cell where the selection is offset, belongs to an unfinished
  /// multiblock.</summary>
  public static bool LeavesToOutline(
    IWorldAccessor world,
    IPlayer player,
    BlockSelection selection
  ) =>
    BlockBehaviorMultiblockStructure.IsProjectionGesture(player)
    && BlockBehaviorMultiblockStructure.ResolveIncompleteAnchor(
      world,
      selection.DidOffset
        ? selection.Position.AddCopy(selection.Face.Opposite)
        : selection.Position
    ) != null;

  /// <summary>Why the footprint of <paramref name="block"/> cannot stand at <paramref name="pos"/>. A claimed cell
  /// tells <paramref name="player"/> whose claim it is, as <c>Block.CanPlaceBlock</c> does for the principal's.</summary>
  /// <returns><c>claimed</c> where a filler cell is in a claim that shuts the player out, <c>notenoughspace</c>
  /// where a cell is taken, <c>entityintersecting</c> where a player or creature stands in one, else null.</returns>
  public static string? Refusal(
    IWorldAccessor world,
    Block block,
    IMegablockFootprint footprint,
    BlockPos pos,
    IPlayer? player
  ) {
    if (!footprint.HasRoomAt(world, pos, player)) {
      if (
        StructureFillers.ClaimedCells(
          world,
          footprint.ReservedCellsAt(world, pos),
          player
        )
        is not [var claimed, ..]
      )
        return "notenoughspace";
      world.Claims.TryAccess(
        player,
        claimed,
        EnumBlockAccessFlags.BuildOrBreak
      );
      return "claimed";
    }
    return
      StructureFillers.EntityInTheWay(
        world,
        block,
        pos,
        footprint.ReservedCellsAt(world, pos)
      ) != null
      ? "entityintersecting"
      : null;
  }

  // The orientation behaviour would place again, from the cell already lifted.
  private static bool? Decided(
    IWorldAccessor world,
    IPlayer player,
    Block held,
    ItemStack stack,
    BlockSelection placing,
    ref string failureCode
  ) {
    bool result = true;
    bool decided = false;
    foreach (BlockBehavior behavior in held.BlockBehaviors) {
      if (behavior is BlockBehaviorExOrientable)
        continue;
      EnumHandling handling = EnumHandling.PassThrough;
      bool answer = behavior.TryPlaceBlock(
        world,
        player,
        stack,
        placing,
        ref handling,
        ref failureCode
      );
      if (handling == EnumHandling.PassThrough)
        continue;
      result &= answer;
      decided = true;
      if (handling == EnumHandling.PreventSubsequent)
        break;
    }
    return decided ? result : null;
  }
}
