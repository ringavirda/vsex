using System;
using Vintagestory.API.Common;

namespace ExpandedLib.Industry.Machining;

/// <summary>The one wear rule of fitted tooling: machine cutters, drill bits, dies and patterns.</summary>
public static class MachineToolWear {
  /// <summary>The attribute that names what a worn-out tool leaves: <c>{ "spent": code, "count": n }</c>, the count 1
  /// when left out.</summary>
  public const string AttributeKey = "wear";

  /// <summary>Takes <paramref name="points"/> of durability from the tool in <paramref name="slot"/>; at 0 or
  /// less the tool is removed and the drop its <see cref="AttributeKey"/> attribute names is returned. A tool without
  /// that attribute is read for <c>machinetool.spent</c>. The slot is marked dirty when anything changed.</summary>
  /// <param name="slot">The slot the tool is fitted in. Null, empty, or holding an item without durability: nothing changes.</param>
  /// <param name="points">Durability to take. 0 or less changes nothing.</param>
  /// <returns>The spent drop when the tool wore out and names one that resolves in the slot's world; otherwise null.</returns>
  public static ItemStack? Apply(ItemSlot? slot, int points) {
    ItemStack? stack = slot?.Itemstack;
    if (
      slot == null
      || stack == null
      || points <= 0
      || stack.Collectible.Durability <= 0
    )
      return null;

    int left = stack.Collectible.GetRemainingDurability(stack) - points;
    if (left > 0) {
      stack.Attributes.SetInt("durability", left);
      slot.MarkDirty();
      return null;
    }

    (string? code, int count) = SpentOf(stack.Collectible);
    slot.Itemstack = null;
    slot.MarkDirty();
    if (string.IsNullOrWhiteSpace(code))
      return null;

    IWorldAccessor? world = slot.Inventory?.Api?.World;
    var location = new AssetLocation(code);
    CollectibleObject? drop =
      (CollectibleObject?)world?.GetItem(location) ?? world?.GetBlock(location);
    return drop == null ? null : new ItemStack(drop, count);
  }

  private static (string? Code, int Count) SpentOf(CollectibleObject tool) {
    if (tool.Attributes?[AttributeKey] is { Exists: true } wear)
      return (wear["spent"].AsString(), Math.Max(1, wear["count"].AsInt(1)));

    MachineTool.TryParse(
      tool.Attributes?[MachineTool.AttributeKey],
      out MachineToolSpec spec,
      out _
    );
    return (spec.SpentCode, spec.SpentCount);
  }
}
