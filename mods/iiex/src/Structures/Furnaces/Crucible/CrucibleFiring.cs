using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Furnaces.Crucible;

/// <summary>
/// How many heats a steel crucible has left. The count lives on the itemstack, so the pot's stack
/// size is 1: two pots of different ages must never merge into one.
/// </summary>
public static class CrucibleFiring {
  /// <summary>The stack attribute the count lives under.</summary>
  public const string Key = "firings";

  /// <summary>Heats <paramref name="stack"/> has already been through; 0 for a new pot or a null.</summary>
  public static int Of(ItemStack? stack) =>
    stack?.Attributes?.GetInt(Key, 0) ?? 0;

  /// <summary>Stamps <paramref name="firings"/> onto <paramref name="stack"/>; call this on every
  /// stack transition or the count is lost.</summary>
  public static void Set(ItemStack? stack, int firings) =>
    stack?.Attributes?.SetInt(Key, firings < 0 ? 0 : firings);

  /// <summary>Whether a pot that has been through <paramref name="firings"/> heats is finished.</summary>
  public static bool IsSpent(int firings) =>
    firings >= IiexValues.CruciblePotFirings;

  /// <summary>Whether <paramref name="stack"/> is a pot with no heats left in it.</summary>
  public static bool IsSpent(ItemStack? stack) => IsSpent(Of(stack));
}
