using System;
using System.Linq;
using ExpandedLib.Machines;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;

/// <summary>The bench's slots, some of which take nothing while the bench is locked.</summary>
/// <param name="specs">The slots in window order.</param>
/// <param name="lockedSlots">The indices of the slots that take no item while <paramref name="locked"/> holds.</param>
/// <param name="locked">Whether the locked slots take no item at this moment.</param>
internal sealed class BenchInventory(
  MachineSlotSpec[] specs,
  int[] lockedSlots,
  Func<bool> locked
) : MachineStationInventory(specs) {
  public override bool CanContain(ItemSlot sinkSlot, ItemSlot sourceSlot) =>
    !(locked() && lockedSlots.Contains(GetSlotId(sinkSlot)))
    && base.CanContain(sinkSlot, sourceSlot);
}
