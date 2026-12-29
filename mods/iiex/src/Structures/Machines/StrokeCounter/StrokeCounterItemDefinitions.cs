using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Machines.StrokeCounter;

/// <summary>
/// The stroke counter and its parts: the one instrument every counted machine takes, its cast case and
/// its smithed wheel train.
/// </summary>
public class StrokeCounterItemDefinitions : IExItemDefProvider {
  /// <summary>The counter's code, without a domain.</summary>
  public const string Code = "strokecounter";

  /// <summary>Units of cast iron in the counter case: its union volume, 3.2 vx3, at 2.5 u per vx3.</summary>
  public const int CaseUnits = 8;

  /// <summary>Whether <paramref name="stack"/> is the iiex counter item; an item of the same path in another domain is not.</summary>
  public static bool IsCounter(ItemStack? stack) =>
    stack?.Collectible?.Code is { Domain: "iiex", Path: Code };

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [Counter(domain), Case(domain), Movement(domain)];

  private static ExItemDef Counter(string domain) =>
    ExItemDef
      .Create(domain, Code, $"counter/{Code}")
      .Class<ItemStrokeCounter>()
      .Shape($"iiex:item/{Code}")
      .MaxStackSize(16)
      .GroundTransform(0, 0.0825, 0, 0, 0, 90, 0.5, 0.0516, 0.5, 4.8)
      .CreativeCommon("*");

  private static ExItemDef Case(string domain) =>
    ExItemDef
      .Create(domain, "castcountercase", "counter/castcountercase")
      .Shape("iiex:item/castcountercase")
      .MaxStackSize(StackRule.Metal(CaseUnits))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", CaseUnits)
      .CreativeCommon("*");

  private static ExItemDef Movement(string domain) =>
    ExItemDef
      .Create(domain, "countermovement", "counter/countermovement")
      .Shape("iiex:item/countermovement")
      .MaxStackSize(16)
      .CreativeCommon("*");
}
