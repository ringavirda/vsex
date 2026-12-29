using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Industry.Forming;
using IronIndustryExpanded.Structures.Casting;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Machines.RollingMill;

/// <summary>What feeds the rolling mill and the shear beside their jobs, as Mill edges: an admitted
/// item as the stock piece it enters as.</summary>
internal sealed class MillFeedBillSource : IBillSource {
  private const string Mill = "iiex:forming-rollingmill-*";

  public IEnumerable<BillEdge> Edges(IWorldAccessor world) {
    foreach (
      (string offered, string stock) in StockFormRegistry.Shared.Feedstock
    )
      yield return new BillEdge(
        stock,
        1,
        BillDepartment.Mill,
        [new BillInput(offered, 1)],
        [],
        Mill,
        "feedstock"
      );
  }
}

/// <summary>The drying of a green sand core as a Bench edge: the dry core is what the green one
/// turns into, and the casting that takes a core asks for the dry one.</summary>
internal sealed class CoreDryBillSource : IBillSource {
  public IEnumerable<BillEdge> Edges(IWorldAccessor world) =>
    CoreItemDefinitions.Kinds.Select(core => new BillEdge(
      $"iiex:{CoreItemDefinitions.DryPrefix}{core}",
      1,
      BillDepartment.Bench,
      [new BillInput($"iiex:{CoreItemDefinitions.GreenPrefix}{core}", 1)],
      [],
      "hand",
      "drying"
    ));
}
