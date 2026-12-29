using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Networks.Energy.Shafts.Gears;

/// <summary>
/// The line gears of the shaft lines: wheel 16 and wheel 21 with 24 and 32 teeth, and wheel 11 with 16, each cut
/// from its cast blank at the vice and bored to the main shaft.
/// </summary>
public class LineGearItemDefinitions : IExItemDefProvider {
  /// <summary>The line gear's code stem, without a domain.</summary>
  public const string Code = "linegear";

  /// <summary>The only bore the line gears are made in.</summary>
  public const string MainBore = "main";

  /// <summary>The wheels a line gear is made in, named by their pitch diameter in voxels.</summary>
  public static readonly int[] Wheels = [16, 21, 11];

  /// <summary>The item code of a line gear, without a domain.</summary>
  /// <param name="wheel">16, 21 or 11.</param>
  /// <param name="bore">The bore, <see cref="MainBore"/>.</param>
  public static string CodeOf(int wheel, string bore) =>
    $"{Code}-{wheel}-{bore}";

  /// <summary>Units of cast iron in the finished L16, 710.4 vx3 of its drawing at 2.5 u a vx3.</summary>
  public const int Wheel16Units = 1776;

  /// <summary>Units of cast iron in the finished L21, 980.0 vx3 of its drawing at 2.5 u a vx3.</summary>
  public const int Wheel21Units = 2450;

  /// <summary>Units of cast iron in the finished L11, 441.4 vx3 of its drawing at 2.5 u a vx3.</summary>
  public const int Wheel11Units = 1103;

  /// <summary>Reads the wheel and bore of <paramref name="stack"/> when it is an iiex line gear.</summary>
  /// <param name="stack">The stack to read; null is no line gear.</param>
  /// <param name="wheel">The wheel, 0 when <paramref name="stack"/> is none.</param>
  /// <param name="bore">The bore, empty when <paramref name="stack"/> is none.</param>
  /// <returns>True when the stack is a line gear of a known wheel and bore; an item of the same path in another domain is not.</returns>
  public static bool TryRead(ItemStack? stack, out int wheel, out string bore) {
    wheel = 0;
    bore = "";
    if (stack?.Collectible?.Code is not { Domain: "iiex", Path: { } path })
      return false;
    string[] parts = path.Split('-');
    if (
      parts.Length != 3
      || parts[0] != Code
      || !int.TryParse(parts[1], out int parsed)
      || System.Array.IndexOf(Wheels, parsed) < 0
      || parts[2] != MainBore
    )
      return false;
    wheel = parsed;
    bore = parts[2];
    return true;
  }

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, Code, "machined/linegear")
        .VariantGroup(
          "wheel",
          [.. System.Array.ConvertAll(Wheels, w => w.ToString())]
        )
        .VariantGroup("bore", MainBore)
        .ShapeByType("*-16-*", "iiex:item/linegear-16-main")
        .ShapeByType("*-21-*", "iiex:item/linegear-21-main")
        .ShapeByType("*-11-*", "iiex:item/linegear-11-main")
        .AttributeByType("itemViewsByType", "*-16-*", new { held = "hidden" })
        .AttributeByType("itemViewsByType", "*-21-*", new { held = "hidden" })
        .Behavior<CollectibleBehaviorGearStrain>()
        .MaterialDensity(7200)
        .RootKeyByType(
          "maxstacksizeByType",
          "*-16-*",
          StackRule.Metal(Wheel16Units)
        )
        .RootKeyByType(
          "maxstacksizeByType",
          "*-21-*",
          StackRule.Metal(Wheel21Units)
        )
        .RootKeyByType(
          "maxstacksizeByType",
          "*-11-*",
          StackRule.Metal(Wheel11Units)
        )
        .AttributeByType("materialUnitsByType", "*-16-*", Wheel16Units)
        .AttributeByType("materialUnitsByType", "*-21-*", Wheel21Units)
        .AttributeByType("materialUnitsByType", "*-11-*", Wheel11Units)
        .Views(ItemViewKind.Plate)
        .CreativeCommon("*"),
    ];
}
