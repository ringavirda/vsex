using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;

/// <summary>The wrought hoops that ring the bricks of the round furnace towers, the wide hoop and the thin one.</summary>
public class HoopItemDefinitions : IExItemDefProvider {
  /// <summary>The hoop's code, without a domain.</summary>
  public const string HoopCode = "hoop";

  /// <summary>The thin hoop's code, without a domain.</summary>
  public const string ThinCode = "hoop-thin";

  /// <summary>Metal units (u) of the wide hoop, from two straps.</summary>
  public const double HoopUnits = 25;

  /// <summary>Metal units (u) of the thin hoop, from two straps.</summary>
  public const double ThinUnits = 12.5;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, HoopCode, $"stock/{HoopCode}")
        .Class<ItemHoop>()
        .Shape($"{domain}:item/{HoopCode}")
        .Views(ItemViewKind.Plate)
        .Texture("metal", "game:block/metal/plate/iron")
        .MaxStackSize(StackRule.Metal(HoopUnits))
        .MaterialDensity(7850)
        .Attribute("materialUnits", HoopUnits)
        .CreativeCommon("*"),
      ExItemDef
        .Create(domain, ThinCode, $"stock/{ThinCode}")
        .Class<ItemHoop>()
        .Shape($"{domain}:item/{ThinCode}")
        .Views(ItemViewKind.Plate)
        .Texture("metal", "game:block/metal/plate/iron")
        .MaxStackSize(StackRule.Metal(ThinUnits))
        .MaterialDensity(7850)
        .Attribute("materialUnits", ThinUnits)
        .CreativeCommon("*"),
    ];
}
