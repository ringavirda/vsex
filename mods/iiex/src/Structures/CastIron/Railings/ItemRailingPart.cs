using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.CastIron.Stairs;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.CastIron.Railings;

/// <summary>A railing or a newel post: used on a floor, a grating, a beam or a railing cell it adds the part to the cell above or to that cell, where the aimed edge or corner is free; a newel used on a railed stair goes on the stair. Held, it shows the ghost of what the click adds.</summary>
[ItemRegister]
public class ItemRailingPart : Item {
  /// <summary>What this item places.</summary>
  public RailingCell.PartKind Kind =>
    Code.Path == "castnewel"
      ? RailingCell.PartKind.Newel
      : RailingCell.PartKind.Straight;

  /// <inheritdoc/>
  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    if (api is ICoreClientAPI capi)
      AimedPlacement.Preview(
        this,
        capi,
        (player, selection) =>
          RailingPartGhost.Of(capi, player, selection, Kind)
      );
  }

  /// <inheritdoc/>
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
        blockSel!,
        entitySel,
        firstEvent,
        ref handling
      );
      return;
    }
    if (HeldPress.Repeats(firstEvent, ref handling))
      return;
    IWorldAccessor world = byEntity.World;
    IPlayer? player = (byEntity as EntityPlayer)?.Player;
    if (
      Kind == RailingCell.PartKind.Newel
      && StairNewelPlacement.Holder(world.BlockAccessor, blockSel.Position)
        != null
    ) {
      handling = EnumHandHandling.PreventDefault;
      Finish(
        slot,
        player,
        StairNewelPlacement.Place(
          world,
          player,
          blockSel,
          world.Side == EnumAppSide.Server
        ),
        world
      );
      return;
    }
    (BlockPos cell, double x, double z) = RailingCellPlacement.Aim(
      world.BlockAccessor,
      blockSel,
      RailingPartGhost.Eye(byEntity),
      RailingPartGhost.Look(byEntity)
    );
    handling = EnumHandHandling.PreventDefault;
    Finish(
      slot,
      player,
      RailingCellPlacement.Place(
        world,
        player,
        cell,
        Kind,
        x,
        z,
        world.Side == EnumAppSide.Server
      ),
      world
    );
  }

  private void Finish(
    ItemSlot slot,
    IPlayer? player,
    string? failure,
    IWorldAccessor world
  ) {
    if (failure == null) {
      if (player?.WorldData.CurrentGameMode != EnumGameMode.Creative)
        slot.TakeOut(1);
      slot.MarkDirty();
    } else if (world.Api is Vintagestory.API.Client.ICoreClientAPI capi)
      capi.TriggerIngameError(
        this,
        failure,
        Lang.Get("placefailure-" + failure)
      );
  }
}
