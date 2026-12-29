using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Items.Castings;

namespace IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;

/// <summary>
/// The breast wheel's castings once their teeth are cut at the workbench vice: the ring shroud of each size and the
/// shuttle with its racks. Each is worth the units of the casting it is cut from.
/// </summary>
public class BreastWheelItemDefinitions : IExItemDefProvider {
  /// <summary>The normal wheel's ring shroud, teeth cut.</summary>
  public const string RingShroudCode = "breastwheel-ringshroud";

  /// <summary>The normal wheel's shuttle, rack teeth filed.</summary>
  public const string ShuttleCode = "breastwheel-shuttle";

  /// <summary>The large wheel's ring shroud, teeth cut.</summary>
  public const string LargeRingShroudCode = "breastwheellarge-ringshroud";

  /// <summary>The large wheel's shuttle, rack teeth filed.</summary>
  public const string LargeShuttleCode = "breastwheellarge-shuttle";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Worked(
        domain,
        RingShroudCode,
        CastPartItemDefinitions.BreastWheelRingShroudUnits
      ),
      Worked(
        domain,
        ShuttleCode,
        CastPartItemDefinitions.BreastWheelShuttleUnits
      ),
      Worked(
        domain,
        LargeRingShroudCode,
        CastPartItemDefinitions.BreastWheelLargeRingShroudUnits
      ),
      Worked(
        domain,
        LargeShuttleCode,
        CastPartItemDefinitions.BreastWheelLargeShuttleUnits
      ),
    ];

  private static ExItemDef Worked(string domain, string code, int units) =>
    ExItemDef
      .Create(domain, code, $"machined/{code}")
      .Shape($"iiex:item/{code}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .Attribute("materialUnits", units)
      .Views(ItemViewKind.Plate)
      .CreativeCommon("*");
}
