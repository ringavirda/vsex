using System;
using ExpandedLib.Registries;
using IronIndustryExpanded.Structures.Machines;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

/// <summary>
/// The rabble and the paddle. While the local player holds the button on the hearth the bar works in the hole
/// and is not drawn in the hand.
/// </summary>
[ItemRegister]
public class ItemPuddlingTool : Item {
  public override void OnBeforeRender(
    ICoreClientAPI capi,
    ItemStack itemstack,
    EnumItemRenderTarget target,
    ref ItemRenderInfo renderinfo
  ) {
    base.OnBeforeRender(capi, itemstack, target, ref renderinfo);
    HeldFeed.Blank(target, Environment.TickCount64, renderinfo);
  }
}
