using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;

namespace IronIndustryExpanded.Networks.Energy.Belts;

/// <summary>
/// The leather belt cut from two leathers at the workbench.
/// </summary>
public class BeltItemDefinitions : IExItemDefProvider {
  /// <summary>The belt's code.</summary>
  public const string Code = "belt";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, Code, "stock/belt")
        .Class<ItemBelt>()
        .Shape("iiex:item/belt")
        .MaxStackSize(64)
        .Views(ItemViewKind.Lump)
        .CreativeCommon("*"),
    ];
}
