using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Items.Castings;

namespace IronIndustryExpanded.Structures.Machines.BellyHelve;

/// <summary>
/// The belly helve's castings once they are worked at the workbench vice: the helve, a standard, the cam ring,
/// the prop stand and the anvil. Each is worth the units of the casting it is worked from.
/// </summary>
public class HelveBenchItemDefinitions : IExItemDefProvider {
  /// <summary>The helve with its seats cut and its journals filed.</summary>
  public const string HelveCode = "bellyhelve-helve";

  /// <summary>A standard with its joint faces dressed and its four holes drilled.</summary>
  public const string StandardCode = "bellyhelve-standard";

  /// <summary>The cam ring with its keyway cut and its eye filed to the main.</summary>
  public const string CamringCode = "bellyhelve-camring";

  /// <summary>The prop stand with its eight holes drilled.</summary>
  public const string PropStandCode = "bellyhelve-propstand";

  /// <summary>The anvil with the seat for its pad cut and dressed.</summary>
  public const string AnvilCode = "bellyhelve-anvil";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Worked(
          domain,
          HelveCode,
          CastPartItemDefinitions.BellyHelveHelveUnits,
          ItemViewKind.Bar
        )
        .HiddenInHand(),
      Worked(
          domain,
          StandardCode,
          CastPartItemDefinitions.BellyHelveStandardUnits,
          ItemViewKind.Plate
        )
        .HiddenInHand(),
      Worked(
        domain,
        CamringCode,
        CastPartItemDefinitions.BellyHelveCamringUnits,
        ItemViewKind.Plate
      ),
      Worked(
        domain,
        PropStandCode,
        CastPartItemDefinitions.BellyHelvePropStandUnits,
        ItemViewKind.Lump
      ),
      Worked(
          domain,
          AnvilCode,
          CastPartItemDefinitions.BellyHelveAnvilUnits,
          ItemViewKind.Bulk
        )
        .HiddenInHand(),
    ];

  private static ExItemDef Worked(
    string domain,
    string code,
    int units,
    ItemViewKind kind
  ) =>
    ExItemDef
      .Create(domain, code, $"machined/{code}")
      .Shape($"iiex:item/{code}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .Attribute("materialUnits", units)
      .Views(kind)
      .CreativeCommon("*");
}
