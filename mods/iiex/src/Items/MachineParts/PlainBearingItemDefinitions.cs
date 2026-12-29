using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Structures.CastIron;

namespace IronIndustryExpanded.Items.MachineParts;

/// <summary>
/// The plain bearing and its brass: the bush blank cast as a slug, the bush turned from it at the lathe or worked
/// at the vice, and the bearing assembled from the block casting, the bush and a bolt.
/// </summary>
public class PlainBearingItemDefinitions : IExItemDefProvider {
  /// <summary>The bush blank's code stem, without a domain; the <c>metal</c> variant follows.</summary>
  public const string BushBlankCode = "bushblank";

  /// <summary>The bush's code stem, without a domain; the <c>metal</c> variant follows.</summary>
  public const string BushCode = "bush";

  /// <summary>The plain bearing's code stem, without a domain; the <c>type</c> variant follows.</summary>
  public const string BearingCode = "bearing";

  /// <summary>The only metal of the bush and its blank.</summary>
  public const string Metal = "brass";

  /// <summary>The only type of bearing.</summary>
  public const string Plain = "plain";

  /// <summary>Units of brass in the bush blank: the cast slug's drawn mass, 107.5 vx3 at 2.5 u each.</summary>
  public const int BushBlankUnits = 269;

  /// <summary>Units of brass in the bush: its drawn mass, 30.1 vx3 at 2.5 u each.</summary>
  public const int BushUnits = 75;

  /// <summary>Units in the plain bearing: its block casting and its bush.</summary>
  public const int BearingUnits =
    StructuralCastItemDefinitions.BearingBlockUnits + BushUnits;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Brass(domain, BushBlankCode, "stock", BushBlankUnits),
      Brass(domain, BushCode, "machined", BushUnits),
      ExItemDef
        .Create(domain, BearingCode, $"machined/{BearingCode}")
        .Shape($"{domain}:item/{BearingCode}-{Plain}")
        .VariantGroup("type", Plain)
        .MaxStackSize(4)
        .MaterialDensity(7200)
        .Attribute("materialUnits", BearingUnits)
        .Views(ItemViewKind.Bulk)
        .CreativeCommon("*"),
    ];

  private static ExItemDef Brass(
    string domain,
    string code,
    string folder,
    int units
  ) =>
    ExItemDef
      .Create(domain, code, $"{folder}/{code}")
      .Shape($"{domain}:item/{code}-{Metal}")
      .VariantGroup("metal", Metal)
      .Texture("metal", "game:block/metal/plate/brass")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(8500)
      .Attribute("materialUnits", units)
      .Views(ItemViewKind.Lump)
      .CreativeCommon("*");
}
