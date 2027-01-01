using System.Collections.Generic;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Machining;
using IronIndustryExpanded.Items.Tools;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Machines.Shear;

/// <summary>The shear's blade sets: the consumable tooling fitted to the crop station, whose hardness
/// gates which crops it will take. No recipe makes the iron set; it still cuts, and neither a creative tab nor the
/// handbook lists it.</summary>
public class ShearBladeItemDefinitions : IExItemDefProvider {
  /// <summary>The <c>machinetool</c> kind every blade set carries.</summary>
  public const string Kind = "shearblade";

  /// <summary>Metal to the tier its blades cut at, checked against <see cref="StrokeJob.MinTier"/>.</summary>
  private static readonly Dictionary<string, int> Tiers = new() {
    ["iron"] = 1,
    ["steel"] = 2,
  };

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      MachineTool
        .Itemtype(
          domain,
          "shearblade",
          Kind,
          Tiers,
          "iiex:item/shearblade",
          "metal",
          "machined/shearblade",
          spentCode: null,
          spentCount: 1
        )
        .Texture("iron-forged", "iiex:block/metal/iron-forged")
        .Texture("cast-iron-turned1", "iiex:block/metal/castiron-turned")
        .RootKeyByType(
          "attributesByType",
          "*-iron",
          MachineCutterItemDefinitions.Unlisted(
            MachineTool.Tier(Tiers["iron"], Kind)
          )
        )
        .CreativeCommon("*-steel"),
    ];

  /// <summary>Whether <paramref name="stack"/> is a shear blade set: machine tooling of <see cref="Kind"/>.</summary>
  public static bool IsBladeSet(ItemStack? stack) =>
    MachineTool.KindOf(stack) == Kind;
}
