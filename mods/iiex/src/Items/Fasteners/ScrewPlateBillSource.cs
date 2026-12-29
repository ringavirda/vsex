using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Items.Fasteners;

/// <summary>The threading of a blank with the screw plate in hand as a Bench edge, the plate kept.</summary>
internal sealed class ScrewPlateBillSource : IBillSource {
  public IEnumerable<BillEdge> Edges(IWorldAccessor world) =>
    ItemScrewPlate.Threadings.Select(t => new BillEdge(
      $"iiex:{t.Value.Product}",
      1,
      BillDepartment.Bench,
      [
        new BillInput($"iiex:{t.Key}", 1),
        new BillInput(
          $"iiex:{FastenerItemDefinitions.ScrewPlateCode}-*",
          1,
          BillUse.Kept
        ),
      ],
      [],
      "hand",
      "screw plate"
    ));
}
