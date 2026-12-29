using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;

namespace IronIndustryExpanded.Structures.Furnaces.Lining;

/// <summary>The refractory brick and mortar the trowel takes to line a furnace once its brick is laid.</summary>
internal static class LiningBill {
  /// <summary>The brick, of any tier the trowel takes, and the mortar of every course of
  /// <paramref name="furnaces"/> together, each course rounded up by itself.</summary>
  /// <param name="furnaces">The rows that line one furnace, its laid brick and its part.</param>
  internal static IReadOnlyList<BillInput> Inputs(
    params LiningFurnace[] furnaces
  ) {
    (int Bricks, int Mortar)[] courses =
    [
      .. furnaces.SelectMany(f => f.Levels.Select(y => f.Bill(f.CellsOf(y)))),
    ];
    return
    [
      new(
        "@(" + string.Join("|", LiningAct.BrickCodes) + ")",
        courses.Sum(c => c.Bricks)
      ),
      new(LiningAct.MortarCode, courses.Sum(c => c.Mortar)),
    ];
  }
}
