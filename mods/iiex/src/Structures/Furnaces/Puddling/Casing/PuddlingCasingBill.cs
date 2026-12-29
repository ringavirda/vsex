using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;

/// <summary>The iron the puddling furnace's walls and stack foot take once their cells are laid.</summary>
internal static class PuddlingCasingBill {
  /// <summary>The plates, buckstay lengths, bands and bolts of one furnace, each code once. The bands of the walls at
  /// one length and height are run through together and take the bolts of one.</summary>
  internal static IReadOnlyList<BillInput> Inputs() {
    (PuddlingCasingLayout.Row Row, FurnaceCasing.Kind Kind)[] walls =
    [
      .. PuddlingCasingLayout.Rows.Select(r =>
        (r, FurnaceCasing.KindOf(r.Kind))
      ),
    ];
    FurnaceCasing.Kind[] cells =
    [
      .. walls.Select(w => w.Kind),
      .. StackFoot.Rows.Select(r => StackFoot.KindOf(r.Kind)),
    ];
    int rodBolts = walls
      .Where(w => w.Kind.Rod)
      .GroupBy(w => (w.Row.Cell.X, w.Row.Cell.Y))
      .Sum(g => g.Max(w => w.Kind.RodBolts));
    return
    [
      new(CasingFit.CodeOf(FurnaceCasing.PlatesFit), cells.Sum(k => k.Plates)),
      new(CasingFit.CodeOf(FurnaceCasing.StayFit), cells.Count(k => k.Stay)),
      new(CasingFit.CodeOf(FurnaceCasing.RodFit), cells.Count(k => k.Rod)),
      new(
        CasingFit.BoltCode,
        cells.Sum(k => k.PlateBolts + k.StayBolts) + rodBolts
      ),
    ];
  }
}
