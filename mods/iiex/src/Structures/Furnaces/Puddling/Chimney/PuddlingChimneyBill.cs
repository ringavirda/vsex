using System.Collections.Generic;
using ExpandedLib.Bills;
using IronIndustryExpanded.Items.Forgings;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;

/// <summary>What the lowest chimney the puddling furnace works under takes over the cells of the hearth's layout:
/// the flue block of <see cref="PuddlingChimney.MinCourses"/> courses, the top and the chain. The one ring course a
/// chimney needs and the pull are in the layout.</summary>
internal static class PuddlingChimneyBill {
  // Cells from the pull up to the top's principal: the foot's two courses over the pull and the chimney's courses.
  private const int PullDrop = PuddlingChimney.MinCourses + 2;

  /// <summary>The flue block of every course, the chimney top and the lengths of chain from it to the pull, each
  /// code once.</summary>
  internal static IReadOnlyList<BillInput> Inputs() =>
    [
      new(
        $"iiex:flue-straight-tier1-{BrickFlueDefinitions.ItemOrientation}",
        PuddlingChimney.MinCourses
      ),
      new("iiex:furnace-puddlingtop-n", 1),
      new(
        $"iiex:{ChainItemDefinitions.ChainCode}",
        BlockEntityPuddlingTop.LengthsFor(PullDrop)
      ),
    ];
}
