using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Items.Forgings;

/// <summary>The sheet-iron parts bent on the cast anvil's horn: the cupola hat's cone and the shank ladle's bowl.</summary>
public class HornPartItemDefinitions : IExItemDefProvider {
  /// <summary>The hat cone's code, without a domain.</summary>
  public const string ConeCode = "cupolahat-cone";

  /// <summary>The ladle bowl's code, without a domain.</summary>
  public const string BowlCode = "shankladle-bowl";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, ConeCode, $"stock/{ConeCode}")
        .HiddenInHand()
        .Shape($"{domain}:item/{ConeCode}")
        .Views(ItemViewKind.Plate, null, new Vec3d(-60, 0, 0))
        .Texture("iron5", "game:block/metal/sheet-plain/iron5")
        .MaxStackSize(8)
        .MaterialDensity(7850)
        .CreativeCommon("*"),
      ExItemDef
        .Create(domain, BowlCode, $"stock/{BowlCode}")
        .Shape($"{domain}:item/{BowlCode}")
        .Views(ItemViewKind.Lump)
        .Texture("iron5", "game:block/metal/sheet-plain/iron5")
        .Texture("iron3", "game:block/metal/riveted/iron3")
        .MaxStackSize(8)
        .MaterialDensity(7850)
        .CreativeCommon("*"),
    ];
}
