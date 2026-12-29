using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Items.MachineParts;
using IronIndustryExpanded.Items.Stock;

namespace IronIndustryExpanded.Structures.Machines.DrillingPress;

/// <summary>
/// The drilling machine's bench-made part that its stages pay: the spindle set.
/// </summary>
public class DrillSetItemDefinitions : IExItemDefProvider {
  /// <summary>The spindle in its two brass bushes, without a domain.</summary>
  public const string SpindleSetCode = "assembly-drillspindle";

  /// <summary>Units of the spindle set: its turned rod and its two bushes.</summary>
  public const int SpindleSetUnits =
    MachinedRodItemDefinitions.Units
    + 2 * PlainBearingItemDefinitions.BushUnits;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, SpindleSetCode, $"machined/{SpindleSetCode}")
        .Shape($"{domain}:item/{SpindleSetCode}")
        .MaxStackSize(StackRule.Metal(SpindleSetUnits))
        .MaterialDensity(7850)
        .Attribute("materialUnits", SpindleSetUnits)
        .Views(ItemViewKind.Bar)
        .CreativeCommon("*"),
    ];
}
