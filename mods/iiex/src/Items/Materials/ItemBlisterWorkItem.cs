using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Items.Materials;

/// <summary>The anvil work item a cold blister-steel ingot becomes while it is being crushed
/// (<c>iiex:blisterworkitem-blistersteel</c>). The <c>metal</c> variant must spell
/// <c>blistersteel</c>: the base class reads it to name the ingot a cancelled work item returns to.</summary>
[ItemRegister]
public class ItemBlisterWorkItem
  : ItemWorkItem,
    IAnvilWorkable,
    IExItemDefProvider {
  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, "blisterworkitem", "workitems/blisterworkitem")
        .Class<ItemBlisterWorkItem>()
        // The metal variant drives the vanilla voxel render via the ingot-pile "blistersteel" texture.
        .VariantGroup("metal", "blistersteel")
        .RootKey(
          "texture",
          new { @base = "game:block/metal/ingot/blistersteel" }
        )
        .Shape("iiex:item/metalchunk")
        .Texture("iron", "game:block/metal/ingot/blistersteel")
        .MaxStackSize(1)
        .StorageFlags(5)
        .MaterialDensity(7720)
        // Workable at any temperature; the base CanWork reads this attribute. No creative entry: a
        // transient anvil work item, never held or crafted directly.
        .Attribute("workableTemperature", 0),
    ];

  // IAnvilWorkable is re-implemented; the anvil picks this up in place of the base method.
  public new EnumHelveWorkableMode GetHelveWorkableMode(
    ItemStack stack,
    BlockEntityAnvil beAnvil
  ) => EnumHelveWorkableMode.FullyWorkable;
}
