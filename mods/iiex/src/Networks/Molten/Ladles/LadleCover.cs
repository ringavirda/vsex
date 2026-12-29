using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Networks.Molten.Ladles;

/// <summary>
/// The charcoal or coke cover laid on a ladle's bath: a state of the bath, named by its fuel, that multiplies the
/// bath's cooldown speed by <c>IiexConfig.LadleCoverCooldownFactor</c> until the bath is poured out.
/// </summary>
public static class LadleCover {
  /// <summary>The cover's fuel for charcoal.</summary>
  public const string Charcoal = "charcoal";

  /// <summary>The cover's fuel for coke.</summary>
  public const string Coke = "coke";

  /// <summary>Key of the cover in a carried ladle's <c>blockEntityAttributes</c> and in a ladle's saved state.</summary>
  public const string Key = "cover";

  /// <summary>The cover fuel a stack lays, <see cref="Charcoal"/> or <see cref="Coke"/>.</summary>
  /// <param name="stack">The stack in hand; may be <c>null</c>.</param>
  /// <returns>The fuel, or <c>null</c> when the stack is neither <c>game:charcoal</c> nor <c>game:coke</c>.</returns>
  public static string? FuelOf(ItemStack? stack) =>
    stack?.Collectible?.Code?.ToString() switch {
      "game:charcoal" => Charcoal,
      "game:coke" => Coke,
      _ => null,
    };

  /// <summary>The stacks that lay a cover, for an interaction hint.</summary>
  /// <param name="world">The world the items resolve in.</param>
  /// <returns>One stack each of charcoal and coke the world has.</returns>
  public static ItemStack[] Stacks(IWorldAccessor world) {
    var stacks = new List<ItemStack>();
    foreach (string code in new[] { "game:charcoal", "game:coke" })
      if (world.GetItem(new AssetLocation(code)) is { } item)
        stacks.Add(new ItemStack(item));
    return [.. stacks];
  }

  /// <summary>The multiplier a cover puts on the bath's cooldown speed.</summary>
  /// <param name="cover">The bath's cover fuel, or <c>null</c> for a bare bath.</param>
  /// <returns>1 for a bare bath, else <c>IiexConfig.LadleCoverCooldownFactor</c>.</returns>
  public static float Factor(string? cover) =>
    cover == null ? 1f : IiexValues.LadleCoverCooldownFactor;

  /// <summary>Takes the pieces a cover needs from <paramref name="slot"/>; a Creative player's slot is left whole.</summary>
  /// <param name="byPlayer">The player laying the cover; told when the slot holds too few.</param>
  /// <param name="slot">The slot of the fuel.</param>
  /// <param name="items">Pieces the cover takes.</param>
  /// <returns>Whether the cover was paid; false when the slot holds fewer than <paramref name="items"/>.</returns>
  public static bool Pay(IPlayer? byPlayer, ItemSlot slot, int items) {
    if (slot.StackSize < items) {
      (byPlayer as IServerPlayer)?.SendIngameError(
        "iiex-ladlecover",
        null,
        items
      );
      return false;
    }
    if (byPlayer?.WorldData.CurrentGameMode != EnumGameMode.Creative) {
      slot.TakeOut(items);
      slot.MarkDirty();
    }
    return true;
  }

  /// <summary>Refuses a click on a bare bath with a fuel that is no cover, such as black coal, naming what a cover
  /// takes.</summary>
  /// <param name="byPlayer">The player, told on the server.</param>
  /// <param name="stack">The stack in hand; may be <c>null</c>.</param>
  /// <param name="items">Pieces the cover takes.</param>
  /// <returns>True when the stack is an item that burns and lays no cover; the click is then spent.</returns>
  public static bool Refuse(IPlayer byPlayer, ItemStack? stack, int items) {
    if (
      stack?.Collectible is not Item { CombustibleProps.BurnTemperature: > 0 }
      || FuelOf(stack) != null
    )
      return false;
    (byPlayer as IServerPlayer)?.SendIngameError(
      "iiex-ladlecover",
      null,
      items
    );
    return true;
  }

  /// <summary>The cover a carried ladle stack holds.</summary>
  /// <returns>The fuel, or <c>null</c> when the stack holds no cover.</returns>
  public static string? Of(ItemStack stack) =>
    (stack.Attributes["blockEntityAttributes"] as ITreeAttribute)?.GetString(
      Key
    );

  /// <summary>Writes <paramref name="cover"/> onto a carried ladle stack that holds metal; a stack with no
  /// <c>blockEntityAttributes</c> is left as it is.</summary>
  /// <param name="stack">The carried ladle.</param>
  /// <param name="cover">The fuel, or <c>null</c> to clear it.</param>
  public static void Set(ItemStack stack, string? cover) {
    if (stack.Attributes["blockEntityAttributes"] is not ITreeAttribute tree)
      return;
    if (cover == null)
      tree.RemoveAttribute(Key);
    else
      tree.SetString(Key, cover);
  }
}
