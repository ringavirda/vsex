using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;

namespace IronIndustryExpanded.Items.Materials;

/// <summary>The curl of turnings a machine tool sheds: cast iron, wrought iron and brass cuttings, 25 u
/// apiece. Cast-iron and wrought cuttings hold the scrap role for the cupola; brass melts back in a
/// crucible, four to an ingot.</summary>
public class CuttingsItemDefinitions : IExItemDefProvider {
  /// <summary>The code, without a domain; the metal variant follows.</summary>
  public const string Code = "cuttings";

  /// <summary>Units of metal in one cuttings item.</summary>
  public const int Units = 25;

  /// <summary>Metal to the texture its cuttings wear.</summary>
  public static readonly IReadOnlyDictionary<string, string> Textures =
    new Dictionary<string, string> {
      ["castiron"] = "iiex:block/metal/castiron",
      ["iron"] = "game:block/metal/plate/iron",
      ["brass"] = "game:block/metal/plate/brass",
    };

  /// <summary>Metal to the temperature, in degrees, its cuttings melt at.</summary>
  public static readonly IReadOnlyDictionary<string, int> MeltingPoint =
    new Dictionary<string, int> {
      ["castiron"] = 1150,
      ["iron"] = 1500,
      ["brass"] = 920,
    };

  /// <summary>Metal to the density its cuttings carry.</summary>
  public static readonly IReadOnlyDictionary<string, int> Densities =
    new Dictionary<string, int> {
      ["castiron"] = 7200,
      ["iron"] = 7850,
      ["brass"] = 8500,
    };

  public static IEnumerable<ExItemDef> Definitions(string domain) {
    ExItemDef def = ExItemDef
      .Create(domain, Code, $"stock/{Code}")
      .Shape($"{domain}:item/{Code}")
      .Views(ItemViewKind.Lump)
      .VariantGroup("metal", [.. Textures.Keys])
      .MaxStackSize(64)
      .StorageFlags(257)
      .Attribute("materialUnits", Units)
      .CreativeCommon("*");
    foreach ((string metal, string texture) in Textures) {
      def.TextureByType($"*-{metal}", "metal", texture)
        .RootKeyByType("materialDensityByType", $"*-{metal}", Densities[metal]);
      object props =
        metal == "brass"
          ? new {
            meltingPoint = MeltingPoint[metal],
            meltingDuration = 30,
            smeltedRatio = 4,
            smeltingType = "smelt",
            smeltedStack = new { type = "item", code = "game:ingot-brass" },
          }
          : new { meltingPoint = MeltingPoint[metal] };
      def.RootKeyByType("combustiblePropsByType", $"*-{metal}", props);
    }
    // A fired crucible's slot takes a bit's size and the metallurgy storage flag only.
    def.RootKeyByType(
        "sizeByType",
        "*-brass",
        new {
          width = 0.0625,
          height = 0.0625,
          length = 0.0625,
        }
      )
      .RootKeyByType("storageFlagsByType", "*-brass", 261);
    return [def];
  }
}
