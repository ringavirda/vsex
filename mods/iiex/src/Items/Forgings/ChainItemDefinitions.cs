using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;

namespace IronIndustryExpanded.Items.Forgings;

/// <summary>The forged link chain the furnace doors hang on, smithed from one iron ingot.</summary>
public class ChainItemDefinitions : IExItemDefProvider {
  /// <summary>The chain's code, without a domain.</summary>
  public const string ChainCode = "chain-iron";

  /// <summary>The chain's material units: one ingot.</summary>
  public const int Units = 100;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, ChainCode, $"stock/{ChainCode}")
        .Class<ItemChain>()
        .Shape($"{domain}:item/{ChainCode}")
        .Views(ItemViewKind.Plate)
        .Texture("metal", "game:block/metal/plate/iron")
        .MaxStackSize(StackRule.Of(8, 200, Units))
        .MaterialDensity(7850)
        .Attribute("materialUnits", Units)
        .CreativeCommon("*"),
    ];
}
