using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Recipes.Smithing;

namespace IronIndustryExpanded.Structures.Machines.BellyHelve;

/// <summary>The belly helve's smithed parts: the lifter the cams strike, the hammer face, the hammer pad and the prop
/// post, each forged from iron at the anvil to the plan in <see cref="HelvePartRecipeDefinitions.Patterns"/>.</summary>
public class HelvePartItemDefinitions : IExItemDefProvider {
  /// <summary>Material units of one ingot.</summary>
  public const int IngotUnits = 100;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Part(domain, "helvelifter", ItemViewKind.Lump),
      Part(domain, "helveface", ItemViewKind.Lump),
      Part(domain, "helvepad", ItemViewKind.Lump),
      Part(domain, "helveprop", ItemViewKind.Lump),
    ];

  private static ExItemDef Part(string domain, string code, ItemViewKind kind) {
    int units =
      HelvePartRecipeDefinitions.Ingots(
        HelvePartRecipeDefinitions.Patterns[code]
      ) * IngotUnits;
    return ExItemDef
      .Create(domain, code, $"stock/{code}")
      .Shape($"{domain}:item/{code}")
      .Views(kind)
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7850)
      .Attribute("materialUnits", units)
      .CreativeCommon("*");
  }
}
