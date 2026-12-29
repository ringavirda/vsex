using System.Collections.Generic;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Machining;

namespace IronIndustryExpanded.Items.Tools;

/// <summary>
/// The ratchet brace hand drill: the tool, which wears itself and carries a <see cref="MachineTool"/> tier,
/// and the four smithed parts it is assembled from at the bench. The parts' codes never start with
/// <see cref="HandDrillCode"/>, so the bench step pattern <c>iiex:handdrill-*</c> matches only the tool.
/// </summary>
public class HandDrillItemDefinitions : IExItemDefProvider {
  /// <summary>The drill's code, without a domain; the metal variant follows.</summary>
  public const string HandDrillCode = "handdrill";

  /// <summary>The forked lever with its pawl, without a domain.</summary>
  public const string LeverCode = "bracelever";

  /// <summary>The spindle with its ratchet wheel, without a domain.</summary>
  public const string SpindleCode = "bracespindle";

  /// <summary>The feed screw with its centre point, without a domain.</summary>
  public const string FeedScrewCode = "bracefeedscrew";

  /// <summary>The flat drill and its shank, without a domain; the metal variant follows.</summary>
  public const string BitCode = "bracebit";

  /// <summary>Each iron part's code to its material units (100 per ingot), from the drawn part's measured volume.</summary>
  public static readonly IReadOnlyDictionary<string, int> Units =
    new Dictionary<string, int> {
      [LeverCode] = 33,
      [SpindleCode] = 25,
      [FeedScrewCode] = 13,
      [BitCode] = 5,
    };

  public static IEnumerable<ExItemDef> Definitions(string domain) {
    List<ExItemDef> defs = [HandToolStorage.Rackable(Drill(domain), 13, 0.6)];
    foreach ((string code, int units) in Units) {
      ExItemDef def = ExItemDef
        .Create(domain, code, $"stock/{code}")
        .Shape($"{domain}:item/{code}")
        .Views(ItemViewKind.Lump)
        .MaxStackSize(StackRule.Metal(units))
        .MaterialDensity(7850)
        .Attribute("materialUnits", units)
        .CreativeCommon("*");
      if (code == BitCode) {
        def.VariantGroup(
          "metal",
          [.. FitterKitItemDefinitions.CuttingTiers.Keys]
        );
        foreach (string metal in FitterKitItemDefinitions.CuttingTiers.Keys)
          def.TextureByType(
            $"*-{metal}",
            "metal",
            $"game:block/metal/ingot/{metal}"
          );
      } else
        def.Texture("iron", "game:block/metal/ingot/iron");
      defs.Add(def);
    }
    return defs;
  }

  /// <summary>The drill: the forged body in iron and the bit in the variant's metal, worn one point a hole.</summary>
  private static ExItemDef Drill(string domain) {
    ExItemDef def = MachineTool
      .Itemtype(
        domain,
        HandDrillCode,
        FitterKitItemDefinitions.CuttingTiers,
        $"{domain}:item/{HandDrillCode}",
        variantGroup: "metal",
        assetName: $"tools/{HandDrillCode}"
      )
      .Views(ItemViewKind.Lump, tip: "-y")
      .MaterialDensity(7850)
      .Texture("iron", "game:block/metal/ingot/iron");
    foreach (
      (
        string metal,
        int durability
      ) in FitterKitItemDefinitions.CuttingDurability
    )
      def.TextureByType(
          $"*-{metal}",
          "metal",
          $"game:block/metal/ingot/{metal}"
        )
        .RootKeyByType("durabilityByType", $"*-{metal}", durability);
    return def;
  }
}
