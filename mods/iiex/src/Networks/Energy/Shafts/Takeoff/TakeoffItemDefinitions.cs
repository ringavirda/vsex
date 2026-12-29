using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Structures.Casting.Patterns;

namespace IronIndustryExpanded.Networks.Energy.Shafts.Takeoff;

/// <summary>
/// Code-first itemtypes for the vanilla take-off's parts: the sole plate, the frame standard and the pit wheel as they
/// leave the pour and as the bench works them, and the bundle of wooden cogs.
/// </summary>
public class TakeoffItemDefinitions : IExItemDefProvider {
  /// <summary>Units of cast iron in one full sole plate, 384.0 vx3 at 2.5 u a vx3.</summary>
  public const int SoleUnits = 960;

  /// <summary>Units of cast iron in one half sole plate, 192.0 vx3 at 2.5 u a vx3; the lathe's bed takes six.</summary>
  public const int SoleHalfUnits = 480;

  /// <summary>Units of cast iron in one take-off standard as poured, 1665 u by the drawn union.</summary>
  public const int StandardCastUnits = 1665;

  /// <summary>Units of cast iron left in a take-off standard once its bores and foot holes are worked.</summary>
  public const int StandardUnits = 1385;

  /// <summary>Units of cast iron in the pit wheel as poured, mortises cored, 927 u by the drawn union.</summary>
  public const int PitWheelCastUnits = 927;

  /// <summary>Units of cast iron left in the pit wheel once its eye is bored and keyed.</summary>
  public const int PitWheelUnits = 785;

  /// <summary>Cogs in one bundle.</summary>
  public const int CogsPerBundle = 12;

  /// <summary>The full sole plate casting's code, without a domain.</summary>
  public const string SoleCode = "castsoleplate-full";

  /// <summary>The half sole plate casting's code, without a domain.</summary>
  public const string SoleHalfCode = "castsoleplate-half";

  /// <summary>The take-off standard's code, worked, without a domain.</summary>
  public const string StandardCode = "takeoff-standard";

  /// <summary>The cast take-off standard's code, without a domain.</summary>
  public const string StandardCastCode = "cast-takeoff-standard";

  /// <summary>The pit wheel's code, worked, without a domain.</summary>
  public const string PitWheelCode = "takeoff-pitwheel";

  /// <summary>The cast pit wheel's code, without a domain.</summary>
  public const string PitWheelCastCode = "cast-takeoff-pitwheel";

  /// <summary>The cog bundle's code before its wood, without a domain.</summary>
  public const string CogCode = "cog";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Iron(domain, SoleCode, $"castiron/item/{SoleCode}", SoleUnits, "stock"),
      Iron(
        domain,
        SoleHalfCode,
        $"castiron/item/{SoleHalfCode}",
        SoleHalfUnits,
        "stock"
      ),
      Iron(
          domain,
          StandardCastCode,
          $"castiron/item/{StandardCastCode}",
          StandardCastUnits,
          "stock"
        )
        .HiddenInHand()
        .Views(ItemViewKind.Lump),
      Iron(
          domain,
          PitWheelCastCode,
          $"castiron/item/{PitWheelCastCode}",
          PitWheelCastUnits,
          "stock"
        )
        .Views(ItemViewKind.Lump),
      Iron(
          domain,
          StandardCode,
          $"item/{StandardCode}",
          StandardUnits,
          "machined"
        )
        .HiddenInHand()
        .Views(ItemViewKind.Lump),
      Iron(
          domain,
          PitWheelCode,
          $"item/{PitWheelCode}",
          PitWheelUnits,
          "machined"
        )
        .Views(ItemViewKind.Lump),
      ExItemDef
        .Create(domain, CogCode, $"machined/{CogCode}")
        .Shape($"{domain}:item/{CogCode}")
        .MaxStackSize(16)
        .VariantGroup("wood", PatternItemDefinitions.PatternWoods)
        .Texture("wood", "game:block/wood/planks/{wood}1")
        .CreativeCommon("*"),
    ];

  private static ExItemDef Iron(
    string domain,
    string code,
    string shape,
    int units,
    string group
  ) =>
    ExItemDef
      .Create(domain, code, $"{group}/{code}")
      .Shape($"{domain}:{shape}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .Attribute("materialUnits", units)
      .CreativeCommon("*");
}
