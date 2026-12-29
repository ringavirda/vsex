using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Items.Castings;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Networks.Energy.Belts;

/// <summary>
/// The belt pulleys of the free-belt line, faced and bored to a shaft: size 1 (1 m) and size 2 (2 m), each bored
/// to the main shaft. A pulley is fitted to a placed cast shaft cell and taken back from it as the same item.
/// </summary>
public class PulleyItemDefinitions : IExItemDefProvider {
  /// <summary>The pulley's code stem, without a domain.</summary>
  public const string Code = "pulley";

  /// <summary>The only bore the pulleys are made in.</summary>
  public const string MainBore = "main";

  /// <summary>The sizes a pulley is made in.</summary>
  public static readonly int[] Sizes = [1, 2];

  /// <summary>Units of cast iron in the finished size 1 pulley, 276.4 vx3 of its drawing at 2.5 u a vx3.</summary>
  public const int Size1Units = 691;

  /// <summary>The radius the strap's inner face wraps at, in blocks: 0.2537 voxels under the drawn rim's outer corners
  /// at each size, so the corners stand flush with the strap's outer face. On size 1 it is the rim's outer flat face; on
  /// size 2 the strap stands 0.15 voxels clear of that face mid-segment.</summary>
  /// <param name="size">1 or 2.</param>
  /// <returns>7.7463 voxels for size 1, 15.7463 for size 2, as blocks.</returns>
  /// <exception cref="System.ArgumentOutOfRangeException"><paramref name="size"/> is not a size in <see cref="Sizes"/>.</exception>
  public static float DrawnRimRadius(int size) =>
    size switch {
      1 => 7.7463f / 16f,
      2 => 15.7463f / 16f,
      _ => throw new System.ArgumentOutOfRangeException(nameof(size)),
    };

  /// <summary>The item code of a pulley, without a domain.</summary>
  /// <param name="size">1 or 2.</param>
  /// <param name="bore">The bore, <see cref="MainBore"/>.</param>
  public static string CodeOf(int size, string bore) => $"{Code}-{size}-{bore}";

  /// <summary>Reads the size and bore of <paramref name="stack"/> when it is an iiex pulley.</summary>
  /// <param name="stack">The stack to read; null is no pulley.</param>
  /// <param name="size">The pulley's size, 0 when <paramref name="stack"/> is none.</param>
  /// <param name="bore">The pulley's bore, empty when <paramref name="stack"/> is none.</param>
  /// <returns>True when the stack is a pulley of a known size and bore; an item of the same path in another domain is not.</returns>
  public static bool TryRead(ItemStack? stack, out int size, out string bore) {
    size = 0;
    bore = "";
    if (stack?.Collectible?.Code is not { Domain: "iiex", Path: { } path })
      return false;
    string[] parts = path.Split('-');
    if (
      parts.Length != 3
      || parts[0] != Code
      || !int.TryParse(parts[1], out int parsed)
      || System.Array.IndexOf(Sizes, parsed) < 0
      || parts[2] != MainBore
    )
      return false;
    size = parsed;
    bore = parts[2];
    return true;
  }

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, Code, "machined/pulley")
        .VariantGroup(
          "size",
          [.. System.Array.ConvertAll(Sizes, s => s.ToString())]
        )
        .VariantGroup("bore", MainBore)
        .ShapeByType("*-1-*", "iiex:item/pulley-1-main")
        .ShapeByType("*-2-*", "iiex:item/pulley-2-main")
        .MaxStackSize(StackRule.Metal(Size1Units))
        .MaterialDensity(7200)
        .AttributeByType("materialUnitsByType", "*-1-*", Size1Units)
        .AttributeByType(
          "materialUnitsByType",
          "*-2-*",
          CastPartItemDefinitions.CastPulley2HalfUnits
        )
        .Views(ItemViewKind.Plate)
        .CreativeCommon("*"),
    ];
}
