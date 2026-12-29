using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Structural;
using IronIndustryExpanded.BlockStructures.Structural.BlockEntities;
using IronIndustryExpanded.BlockStructures.Structural.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;

namespace IronIndustryExpanded.Items;

/// <summary>The raking railing: used on a stair it rails the side aimed at, and is spent. A cast-iron stair keeps the rail in its own block entity; any other upright stair gets a railing block in the cell above it. A stair inside another player's claim is left alone.</summary>
[ItemRegister]
public class ItemCastIronRakingRailing : Item {
  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    if (api is ICoreClientAPI capi)
      AimedPlacement.Preview(
        this,
        capi,
        (player, selection) =>
          RailingPlacement.OnStair(capi.World, player, selection)?.Ghost
      );
  }

  /// <summary>Rails the stair at <paramref name="blockSel"/>, or sets the other side of the railing standing on it.</summary>
  /// <param name="failureCode">Set to the refusal code when the block aimed at is no upright stair, its side already carries a rail, the cell above is occupied or <paramref name="player"/> may not build there; empty otherwise.</param>
  /// <param name="player">The player using it; null skips the claim.</param>
  /// <returns>True when the rail was set; false when it was refused.</returns>
  public static bool TrySetRail(
    IWorldAccessor world,
    BlockSelection blockSel,
    out string failureCode,
    IPlayer? player = null
  ) {
    RailingPlacement? aim = RailingPlacement.OnStair(world, player, blockSel);
    failureCode =
      aim == null ? BlockCastIronRakingRailing.NotStairCode : aim.Refusal ?? "";
    if (aim == null || failureCode != "")
      return false;
    if (aim.Placed is BlockCastIronStairs) {
      if (
        world.BlockAccessor.GetBlockEntity<BlockEntityCastIronStair>(aim.Cell)
        is not { } stair
      )
        return false;
      stair.Set(stair.Held.With(StairRails.PartKind.Rail, aim.Side));
    } else if (aim.Joins)
      world.BlockAccessor.ExchangeBlock(aim.Placed.BlockId, aim.Cell);
    else
      world.BlockAccessor.SetBlock(aim.Placed.BlockId, aim.Cell);
    world.BlockAccessor.MarkBlockDirty(aim.Cell);
    return true;
  }

  public override void OnHeldInteractStart(
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection blockSel,
    EntitySelection entitySel,
    bool firstEvent,
    ref EnumHandHandling handling
  ) {
    if (blockSel == null) {
      base.OnHeldInteractStart(
        slot,
        byEntity,
        blockSel,
        entitySel,
        firstEvent,
        ref handling
      );
      return;
    }
    if (HeldPress.Repeats(firstEvent, ref handling))
      return;
    IPlayer? player = (byEntity as EntityPlayer)?.Player;
    if (TrySetRail(byEntity.World, blockSel, out string failureCode, player)) {
      handling = EnumHandHandling.PreventDefault;
      if (
        (byEntity as EntityPlayer)?.Player?.WorldData.CurrentGameMode
        != EnumGameMode.Creative
      )
        slot.TakeOut(1);
      slot.MarkDirty();
    } else if (failureCode == RailingPlacement.ClaimedCode) {
      handling = EnumHandHandling.PreventDefault;
      // A refused TryAccess tells the player whose claim it is and resends the cell.
      _ =
        byEntity.World.Claims.TryAccess(
          player,
          blockSel.Position,
          EnumBlockAccessFlags.BuildOrBreak
        )
        && byEntity.World.Claims.TryAccess(
          player,
          blockSel.Position.UpCopy(),
          EnumBlockAccessFlags.BuildOrBreak
        );
    } else {
      handling = EnumHandHandling.PreventDefault;
      (byEntity.World.Api as ICoreClientAPI)?.TriggerIngameError(
        this,
        failureCode,
        Lang.Get("placefailure-" + failureCode)
      );
    }
  }
}
