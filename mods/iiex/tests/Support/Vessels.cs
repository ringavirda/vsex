using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Tests;

/// <summary>Sets what a vessel of a molten holder keeps, without a pour.</summary>
internal static class Vessels {
  /// <summary>Makes <paramref name="units"/> of <paramref name="metal"/> the whole content of the hold in
  /// <paramref name="holder"/>'s field <paramref name="hold"/>; a null metal leaves the units bare.</summary>
  public static void Fill(
    object holder,
    string hold,
    ItemStack? metal,
    int units
  ) =>
    ((MoltenHold)ReflectionHelpers.GetField(holder, hold)!).Hold(metal, units);
}
