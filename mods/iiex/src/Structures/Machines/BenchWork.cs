using IronIndustryExpanded.Structures.Crafting.Workbench;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Machines;

/// <summary>Tells a machine's refusal of a piece that no job takes from a refusal of a piece whose work is done at the
/// workbench.</summary>
internal static class BenchWork {
  /// <summary>Whether a vice route of the workbench takes the stack as its blank, in the vice or on the top.</summary>
  /// <param name="world">The world the routes resolve in.</param>
  /// <param name="stack">The stack a machine turned away; null for none.</param>
  /// <returns>False for null or a stack no vice route takes.</returns>
  internal static bool Takes(IWorldAccessor world, ItemStack? stack) =>
    ViceRoutes.Offered(world, stack).Count > 0;

  /// <summary>The refusal key for a piece a machine has no job for.</summary>
  /// <param name="world">The world the routes resolve in.</param>
  /// <param name="stack">The stack turned away.</param>
  /// <param name="noJob">The machine's own refusal key, such as <c>iiex-lathe-nojob</c>.</param>
  /// <returns><paramref name="noJob"/> with <c>-bench</c> appended when <see cref="Takes"/>, else <paramref name="noJob"/>.</returns>
  internal static string Refusal(
    IWorldAccessor world,
    ItemStack? stack,
    string noJob
  ) => Takes(world, stack) ? noJob + "-bench" : noJob;
}
