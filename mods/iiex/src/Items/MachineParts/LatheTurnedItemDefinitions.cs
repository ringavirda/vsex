using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;

namespace IronIndustryExpanded.Items.MachineParts;

/// <summary>
/// The cast iron the lathe turns between centres: the five rolls of the mill's sets, each turned from a
/// roller blank, and the cast shaft with its journals turned round.
/// </summary>
public class LatheTurnedItemDefinitions : IExItemDefProvider {
  /// <summary>Codes of the five rolls, without a domain: the top and bottom of the flat and the grooved set,
  /// and the one wide roll that pairs with itself.</summary>
  public static readonly string[] RollCodes =
  [
    "roll-flat-top",
    "roll-flat-bottom",
    "roll-grooved-top",
    "roll-grooved-bottom",
    "roll-flatwide",
  ];

  /// <summary>Units of cast iron in the narrow flat set's upper roll.</summary>
  public const int FlatTopUnits = 2645;

  /// <summary>Units of cast iron in the narrow flat set's lower roll.</summary>
  public const int FlatBottomUnits = 2957;

  /// <summary>Units of cast iron in the grooved set's upper roll.</summary>
  public const int GroovedTopUnits = 2440;

  /// <summary>Units of cast iron in the grooved set's lower roll.</summary>
  public const int GroovedBottomUnits = 2775;

  /// <summary>Units of cast iron in the wide roll.</summary>
  public const int FlatWideUnits = 2556;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Roll(domain, "roll-flat-top", FlatTopUnits),
      Roll(domain, "roll-flat-bottom", FlatBottomUnits),
      Roll(domain, "roll-grooved-top", GroovedTopUnits),
      Roll(domain, "roll-grooved-bottom", GroovedBottomUnits),
      Roll(domain, "roll-flatwide", FlatWideUnits),
    ];

  private static ExItemDef Roll(string domain, string code, int units) =>
    ExItemDef
      .Create(domain, code, $"machined/{code}")
      .HiddenInHand()
      .Shape($"iiex:item/{code}")
      .MaxStackSize(1)
      .MaterialDensity(7200)
      .Attribute("materialUnits", units)
      .Views(ItemViewKind.Bar)
      .CreativeCommon("*");
}
