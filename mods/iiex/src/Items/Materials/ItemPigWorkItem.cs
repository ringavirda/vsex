using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Items.Materials;

/// <summary>The anvil work item a pig becomes while it is being helve-broken
/// (<c>iiex:pigworkitem-iron</c>). Separate from <c>game:workitem-iron</c>, keeping other mods'
/// iron-work-item patches off the pig.</summary>
[ItemRegister]
public class ItemPigWorkItem : ItemWorkItem, IAnvilWorkable, IExItemDefProvider {
  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, "pigworkitem", "workitems/pigworkitem")
        .Class<ItemPigWorkItem>()
        // The metal variant drives the vanilla voxel render via the ingot-pile "iron" texture.
        .VariantGroup("metal", "iron")
        .RootKey("texture", new { @base = "game:block/metal/ingot/iron" })
        .Shape("iiex:item/pigworkitem")
        .MaxStackSize(1)
        .StorageFlags(5)
        .MaterialDensity(7000)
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
