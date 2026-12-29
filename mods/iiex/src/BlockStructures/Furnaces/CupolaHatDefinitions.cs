using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>
/// Code-first itemtype of the cupola hat: the sheet-iron cap over the chimney, set on the top part and
/// never placed as a block.
/// </summary>
public class CupolaHatDefinitions : IExItemDefProvider {
  /// <summary>The hat's code, without a domain.</summary>
  public const string HatCode = "cupolahat";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, HatCode, $"stock/{HatCode}")
        .Class<ItemCupolaCap>()
        .Shape($"{domain}:furnace/cupolahat")
        .Views(ItemViewKind.Lump)
        .TpHandTransform(
          -1.3816,
          -1.56,
          -2.2854,
          -165,
          -165,
          105,
          0.4144,
          0.8271,
          1.0265,
          0.75
        )
        .Texture("iron4", "game:block/metal/sheet/iron4")
        .Texture("iron5", "game:block/metal/sheet-plain/iron5")
        .MaxStackSize(1)
        .MaterialDensity(7850)
        .CreativeCommon("*"),
    ];
}
