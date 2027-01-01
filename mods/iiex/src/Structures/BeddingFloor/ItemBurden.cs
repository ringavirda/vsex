using System;
using System.Text;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace IronIndustryExpanded.Structures.BeddingFloor;

/// <summary>Prepared furnace charge: crushed iron ore blended with lime flux, and no fuel. Made only
/// by the bedding floor, and carries its <see cref="BurdenMix"/> as stack attributes.</summary>
[ItemRegister]
public partial class ItemBurden : Item {
  public override int GetMergableQuantity(
    ItemStack sinkStack,
    ItemStack sourceStack,
    EnumMergePriority priority
  ) =>
    sinkStack.Collectible == sourceStack.Collectible
    && Burden.SameGrade(sinkStack, sourceStack)
    && sinkStack.StackSize < MaxStackSize
      ? Math.Min(MaxStackSize - sinkStack.StackSize, sourceStack.StackSize)
      : 0;

  public override void TryMergeStacks(ItemStackMergeOperation op) {
    ItemStack sink = op.SinkSlot.Itemstack;
    ItemStack source = op.SourceSlot.Itemstack;
    int sinkCount = sink.StackSize;
    base.TryMergeStacks(op);
    if (op.MovedQuantity > 0)
      Burden.Blend(sink, sinkCount, source, op.MovedQuantity);
  }

  public override void GetHeldItemInfo(
    ItemSlot inSlot,
    StringBuilder dsc,
    IWorldAccessor world,
    bool withDebugInfo
  ) {
    base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);

    BurdenMix mix = Burden.Read(inSlot.Itemstack);
    if (!mix.HasContent)
      return;

    // Iron and flux only; carbon is charged as separate fuel bands at the furnace.
    dsc.AppendLine(
      Lang.Get(
        "iiex:burden-composition",
        (int)Math.Round(mix.IronFrac * 100),
        (int)Math.Round(mix.FluxFrac * 100)
      )
    );
    dsc.AppendLine(Lang.Get(Burden.ProfileLangKey(mix)));
  }
}
