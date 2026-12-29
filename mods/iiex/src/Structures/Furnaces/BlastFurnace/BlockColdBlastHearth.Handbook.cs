using ExpandedLib.Blocks;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Furnaces.BlastFurnace;

public partial class BlockColdBlastHearth : IHandBookPageCodeProvider {
  /// <summary>The page <paramref name="stack"/> would open with no brick colour: the one handbook page of the hearth,
  /// or for a variant with no page of its own the page the orientation behaviour finds.</summary>
  string IHandBookPageCodeProvider.HandbookPageCodeForStack(
    IWorldAccessor world,
    ItemStack stack
  ) {
    ItemStack bare = stack.Clone();
    bare.Attributes.RemoveAttribute(BrickKey);
    return
      GetBehavior<BlockBehaviorExOrientable>()
        is IHandBookPageCodeProvider orientable
      ? orientable.HandbookPageCodeForStack(world, bare)
      : GuiHandbookItemStackPage.PageCodeForStack(bare);
  }
}
