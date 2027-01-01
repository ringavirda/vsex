using IronIndustryExpanded.Structures.Machines.Shear;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Tests;

/// <summary>One cut at the shear as a player makes it.</summary>
internal static class ShearCuts {
  /// <summary>Lays a piece of <paramref name="stack"/> and pulls the clutch lever.</summary>
  /// <returns>The verdict on the piece; the lever is left alone when it is refused.</returns>
  internal static ShearDecision TryCrop(
    this BlockEntityShear shear,
    ItemStack? stack
  ) {
    ShearDecision laid = shear.TryLay(stack);
    return laid.Accepted ? laid with { Verdict = shear.PullLever() } : laid;
  }
}
