using System.Collections.Generic;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Machining;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Newtonsoft.Json.Linq;

namespace IronIndustryExpanded.Items.Tools;

/// <summary>The machine cutter, the forged tool the lathe, shaper, planer and boring machine cut with. It
/// carries a <see cref="MachineTool"/> tier, wears one point a job and leaves a spent cutter at 0. No recipe makes
/// the iron cutter; it still cuts, and neither a creative tab nor the handbook lists it.</summary>
public class MachineCutterItemDefinitions : IExItemDefProvider {
  /// <summary>The code, without a domain; the metal variant follows.</summary>
  public const string Code = "machinecutter";

  /// <summary>The tool kind the lathe, shaper, planer and boring machine step names.</summary>
  public const string Kind = "cutter";

  /// <summary>Metal to the tier the cutter cuts at, checked against
  /// <see cref="ExpandedLib.Industry.Machining.MachiningJob.MinTier"/>.</summary>
  public static readonly IReadOnlyDictionary<string, int> Tiers =
    FitterKitItemDefinitions.CuttingTiers;

  /// <summary>Jobs a cutter survives, by metal: the wooden pattern's 240 impressions in iron and the file's
  /// steel-to-iron ratio in steel.</summary>
  public static readonly IReadOnlyDictionary<string, int> Durability =
    new Dictionary<string, int> {
      ["iron"] = PatternItemDefinitions.WoodenPatternDurability,
      ["steel"] =
        PatternItemDefinitions.WoodenPatternDurability
        * FitterKitItemDefinitions.CuttingDurability["steel"]
        / FitterKitItemDefinitions.CuttingDurability["iron"],
    };

  public static IEnumerable<ExItemDef> Definitions(string domain) {
    ExItemDef def = MachineTool
      .Itemtype(
        domain,
        Code,
        Kind,
        Tiers,
        $"{domain}:item/{Code}",
        "metal",
        $"tools/{Code}",
        spentCode: null,
        spentCount: 1
      )
      .Views(ItemViewKind.Lump, tip: "+x")
      .CreativeCommon("*-steel")
      .MaterialDensity(7850)
      .Attribute("materialUnits", SpentToolItemDefinitions.ToolUnits);
    foreach ((string metal, int durability) in Durability) {
      JObject tool = SpentToolItemDefinitions.Wear(
        $"{domain}:{SpentToolItemDefinitions.CutterCode}-{metal}"
      );
      tool.Merge(JObject.FromObject(MachineTool.Tier(Tiers[metal], Kind)));
      def.TextureByType(
          $"*-{metal}",
          "metal",
          $"game:block/metal/ingot/{metal}"
        )
        .RootKeyByType("durabilityByType", $"*-{metal}", durability)
        .RootKeyByType(
          "attributesByType",
          $"*-{metal}",
          metal == "steel" ? tool : Unlisted(tool)
        );
    }
    return [def];
  }

  /// <summary><paramref name="attributes"/> with the variant carrying them left out of the survival handbook.</summary>
  internal static JObject Unlisted(object attributes) {
    var listed = JObject.FromObject(attributes);
    listed["handbook"] = new JObject { ["exclude"] = true };
    return listed;
  }
}
