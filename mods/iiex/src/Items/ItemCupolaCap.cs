using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Furnaces;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Items;

/// <summary>The cupola's cap in hand: aimed at the head of a built top it tints the cell the cap would take.
/// The click that sets it is the top's. It is too large for the hand and is not drawn there.</summary>
[ItemRegister]
public class ItemCupolaCap : Item {
  private ExCoursePreview? _preview;

  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    if (api is ICoreClientAPI capi)
      _preview = new ExCoursePreview(capi, "iiex:cap-preview-" + Code.Path);
  }

  public override void OnBeforeRender(
    ICoreClientAPI capi,
    ItemStack itemstack,
    EnumItemRenderTarget target,
    ref ItemRenderInfo renderinfo
  ) {
    base.OnBeforeRender(capi, itemstack, target, ref renderinfo);
    HeldFeed.Hide(target, renderinfo);
  }

  public override void OnHeldIdle(ItemSlot slot, EntityAgent byEntity) {
    base.OnHeldIdle(slot, byEntity);
    if (
      _preview == null
      || (byEntity as EntityPlayer)?.Player is not { } player
    )
      return;
    _preview.Drive(
      player,
      this,
      player.CurrentBlockSelection,
      sel => CapClick.Preview(byEntity.World, sel.Position)
    );
  }
}
