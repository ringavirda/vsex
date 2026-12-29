using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;

namespace IronIndustryExpanded.Items.MachineParts;

/// <summary>
/// The iron tier's spur gear, the plain toothed wheel the mpenergy machines are assembled from. Pairs
/// with <see cref="BevelGearItemDefinitions"/>: a bevel turns a run through a corner, a spur passes it
/// straight on. Cut from the spur gear blank at the workbench vice.
/// </summary>
public class SpurGearItemDefinitions : IExItemDefProvider {
  /// <summary>Material units a spur gear is worth for remelt and scrap: 324 vx3 of its drawing at 2.5 u a vx3.</summary>
  public const int GearUnits = 810;

  /// <summary>The gear's code.</summary>
  public const string Code = "spurgear";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, Code, "machined/spurgear")
        // The machined gear; its cast-iron texture is baked into the shape file itself.
        .Shape("iiex:item/gearspur")
        .MaxStackSize(StackRule.Metal(GearUnits))
        .MaterialDensity(7200)
        .Attribute("materialUnits", GearUnits)
        .CreativeCommon("*"),
    ];
}
