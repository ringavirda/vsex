using System.Collections.Generic;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Machining;
using Newtonsoft.Json.Linq;

namespace IronIndustryExpanded.Items.Tools;

/// <summary>The machine drill, the forged bit the drilling machine cuts with. It carries a
/// <see cref="MachineTool"/> tier of the bit kind, so no cutting machine takes it, and wears one point a job. No recipe
/// makes the iron bit; it still cuts, and neither a creative tab nor the handbook lists it.</summary>
public class MachineDrillItemDefinitions : IExItemDefProvider {
  /// <summary>The code, without a domain; the metal variant follows.</summary>
  public const string Code = "machinedrill";

  /// <summary>The tool kind the drilling machine's step names.</summary>
  public const string Kind = "bit";

  /// <summary>Metal to the tier the bit cuts at, checked against
  /// <see cref="ExpandedLib.Industry.Machining.MachiningJob.MinTier"/>.</summary>
  public static readonly IReadOnlyDictionary<string, int> Tiers =
    MachineCutterItemDefinitions.Tiers;

  /// <summary>Jobs a bit survives, by metal: half the cutter's life.</summary>
  public static readonly IReadOnlyDictionary<string, int> Durability =
    new Dictionary<string, int> {
      ["iron"] = MachineCutterItemDefinitions.Durability["iron"] / 2,
      ["steel"] = MachineCutterItemDefinitions.Durability["steel"] / 2,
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
      .MaterialDensity(7850);
    foreach ((string metal, int durability) in Durability) {
      JObject tool = SpentToolItemDefinitions.Wear(
        $"{domain}:{SpentToolItemDefinitions.DrillCode}-{metal}"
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
          metal == "steel" ? tool : MachineCutterItemDefinitions.Unlisted(tool)
        );
    }
    return [def];
  }
}
