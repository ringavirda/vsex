using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items;

namespace IronIndustryExpanded.Networks.Energy.Shafts.Gears;

/// <summary>
/// The cast-iron bevel gear: the part added to a cast-iron shaft to branch an mpenergy run around a
/// corner. Consumed when added to a shaft or bevel, recovered when the bevel is broken.
/// </summary>
public class BevelGearItemDefinitions : IExItemDefProvider {
  /// <summary>Material units a bevel gear is worth for remelt and scrap: 192.1 vx3 of its drawing at 2.5 u a vx3.</summary>
  public const int GearUnits = 480;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, "bevelgear", "machined/bevelgear")
        .Behavior<CollectibleBehaviorGearStrain>()
        .Shape("iiex:item/gearbevel")
        .MaxStackSize(StackRule.Metal(GearUnits))
        .MaterialDensity(7200)
        .CombustibleProps(new { meltingPoint = 1150 })
        .Attribute("materialUnits", GearUnits)
        .CreativeCommon("*"),
    ];
}
