using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Items.MachineParts;
using IronIndustryExpanded.Items.Stock;

namespace IronIndustryExpanded.Structures.Machines.Shaper;

/// <summary>The shaper's bench-made crank set, which its third stage pays.</summary>
public class ShaperCrankItemDefinitions : IExItemDefProvider {
  /// <summary>The crank pin in its two brass bushes, without a domain.</summary>
  public const string CrankSetCode = "assembly-shapercrank";

  /// <summary>Units of the crank set: its turned rod and its two bushes.</summary>
  public const int CrankSetUnits =
    MachinedRodItemDefinitions.Units
    + 2 * PlainBearingItemDefinitions.BushUnits;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    LooseKits.Hidden([
      ExItemDef
        .Create(domain, CrankSetCode, $"machined/{CrankSetCode}")
        .Shape($"{domain}:item/{CrankSetCode}")
        .MaxStackSize(StackRule.Metal(CrankSetUnits))
        .MaterialDensity(7850)
        .Attribute("materialUnits", CrankSetUnits)
        .Views(ItemViewKind.Lump)
        .CreativeCommon("*"),
    ]);
}
