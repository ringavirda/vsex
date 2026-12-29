using System.Collections.Generic;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Items.MachineParts;

/// <summary>
/// The pinion, the lesser wheel of a gear pair, cut from the pinion blank at the workbench vice.
/// Pairs with <see cref="SpurGearItemDefinitions"/>.
/// </summary>
public class PinionItemDefinitions : IExItemDefProvider {
  /// <summary>Material units a pinion is worth for remelt and scrap. Below the spur gear's 810.</summary>
  public const int GearUnits = 200;

  /// <summary>The pinion's code.</summary>
  public const string Code = "pinion";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, Code, "machined/pinion")
        .Shape("iiex:item/gearpinion")
        .MaxStackSize(StackRule.Metal(GearUnits))
        .MaterialDensity(7200)
        .Attribute("materialUnits", GearUnits)
        .CreativeCommon("*"),
    ];
}
