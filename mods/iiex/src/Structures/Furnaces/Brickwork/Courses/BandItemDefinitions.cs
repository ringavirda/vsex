using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;

/// <summary>The wrought bands, the wide one that straps a brick of the furnace masonry and the small one.</summary>
public class BandItemDefinitions : IExItemDefProvider {
  /// <summary>The band's code, without a domain.</summary>
  public const string BandCode = "band";

  /// <summary>The small band's code, without a domain.</summary>
  public const string SmallCode = "band-thin";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, BandCode, $"stock/{BandCode}")
        .Class<ItemBand>()
        .Shape($"{domain}:item/{BandCode}")
        .Views(ItemViewKind.Plate)
        .Texture("metal", "game:block/metal/plate/iron")
        .MaxStackSize(64)
        .MaterialDensity(7850)
        .CreativeCommon("*"),
      ExItemDef
        .Create(domain, SmallCode, $"stock/{SmallCode}")
        .Class<ItemBand>()
        .Shape($"{domain}:item/{SmallCode}")
        .Views(ItemViewKind.Plate, guiRotation: new Vec3d(165, -30, 90))
        .Texture("metal", "game:block/metal/plate/iron")
        .MaxStackSize(64)
        .MaterialDensity(7850)
        .CreativeCommon("*"),
    ];
}
