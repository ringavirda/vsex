using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Items.MachineParts;
using IronIndustryExpanded.Items.Stock;

namespace IronIndustryExpanded.Structures.Machines.Lathe;

/// <summary>
/// The lathe's two bench-made parts that its stages pay: the spindle set and the feed screw.
/// </summary>
public class LatheSetItemDefinitions : IExItemDefProvider {
  /// <summary>The spindle in its two brass bushes, without a domain.</summary>
  public const string SpindleSetCode = "assembly-lathespindle";

  /// <summary>The threaded guide and cross slide screw, without a domain.</summary>
  public const string FeedScrewCode = "feedscrew";

  /// <summary>Units of the spindle set: its turned rod and its two bushes.</summary>
  public const int SpindleSetUnits =
    MachinedRodItemDefinitions.Units
    + 2 * PlainBearingItemDefinitions.BushUnits;

  /// <summary>Units of the feed screw: the turned rod it is threaded from; the screw plate removes none.</summary>
  public const int FeedScrewUnits = MachinedRodItemDefinitions.Units;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Part(domain, SpindleSetCode, SpindleSetUnits),
      Part(domain, FeedScrewCode, FeedScrewUnits),
    ];

  private static ExItemDef Part(string domain, string code, int units) =>
    ExItemDef
      .Create(domain, code, $"machined/{code}")
      .Shape($"{domain}:item/{code}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7850)
      .Attribute("materialUnits", units)
      .Views(ItemViewKind.Bar)
      .CreativeCommon("*");
}
