using System.Collections.Generic;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Items.Stock;

/// <summary>
/// The turned rod and the slide bar, wrought iron rod finished by a machine tool: the turned rod at the lathe
/// or the vice, the slide bar planed true at the planer.
/// </summary>
public class MachinedRodItemDefinitions : IExItemDefProvider {
  /// <summary>The turned rod's code, without a domain.</summary>
  public const string TurnedRodCode = "turnedrod-iron";

  /// <summary>The slide bar's code, without a domain.</summary>
  public const string SlideBarCode = "slidebar-iron";

  /// <summary>Material units of a turned rod or a slide bar: the rod's 100 u less the 25 u the machine removes.</summary>
  public const int Units = 75;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Rod(domain, TurnedRodCode, "turnedrod"),
      Rod(domain, SlideBarCode, "slidebar"),
    ];

  private static ExItemDef Rod(string domain, string code, string shape) =>
    ExItemDef
      .Create(domain, code, $"machined/{code}")
      .Shape($"{domain}:item/{shape}")
      .Texture("metal", "game:block/metal/plate/iron")
      .MaxStackSize(StackRule.Metal(Units))
      .MaterialDensity(7850)
      .Attribute("materialUnits", Units)
      .CreativeCommon("*");
}
