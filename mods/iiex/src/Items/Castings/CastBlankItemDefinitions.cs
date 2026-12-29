using System.Collections.Generic;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Items.Castings;

/// <summary>
/// The machined cast-iron blanks: rough castings cut, bored or turned into a working part at the
/// boring machine, the lathe or assembly.
/// </summary>
public class CastBlankItemDefinitions : IExItemDefProvider {
  /// <summary>Units of cast iron in a shaft blank, a regular octagon 4.25 across flats with half lap lips cast on at both ends, 22.25 long, 246.0 vx3 at 2.5 u a vx3, for remelt/scrap maths.</summary>
  public const int ShaftUnits = 615;

  /// <summary>Units of cast iron in a finished one-cell main shaft: the blank less the cuttings its lips are planed of.</summary>
  public const int MainShaftUnits = 515;

  /// <summary>Units of cast iron in a pinion blank, 156.4 vx3 at 2.5 u a vx3, before it is cut at the vice.</summary>
  public const int GearBlankPinionUnits = 391;

  /// <summary>Units of cast iron in a spur gear blank, 485.6 vx3 at 2.5 u a vx3, before its eye is bored at the lathe and its teeth cut.</summary>
  public const int GearBlankSpurUnits = 1214;

  /// <summary>Units of cast iron in a bevel gear blank, a solid cone, 344.0 vx3 at 2.5 u a vx3; its eye is worked out at the vice.</summary>
  public const int GearBlankBevelUnits = 860;

  /// <summary>Units of cast iron in a spur gear blank with its eye drilled, 434.2 vx3 at 2.5 u a vx3.</summary>
  public const int GearBlankSpurDrilledUnits = 1086;

  /// <summary>Units of cast iron in a bevel gear blank turned to its cone, 284.2 vx3 at 2.5 u a vx3.</summary>
  public const int GearBlankBevelTurnedUnits = 710;

  /// <summary>Units of cast iron in one roller blank, 1472 vx3 at 2.5 u a vx3, turned at the lathe into one finished roll.</summary>
  public const int RollerBlankUnits = 3680;

  /// <summary>Units of cast iron in the engine cylinder blank (cored wall volume). Casts only through
  /// creative-inventory grant; its diagram art is undrawn.</summary>
  public const int CylinderBlankUnits = 980;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ShaftBlank(domain),
      GearBlankPinion(domain),
      GearBlankSpur(domain),
      GearBlankBevel(domain),
      GearBlankSpurDrilled(domain),
      GearBlankBevelTurned(domain),
      RollerBlank(domain),
      CylinderBlank(domain),
    ];

  private static ExItemDef ShaftBlank(string domain) =>
    ExItemDef
      .Create(domain, "castshaft", "stock/castshaft")
      .Shape("iiex:item/castshaft")
      .MaxStackSize(StackRule.Metal(ShaftUnits))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", ShaftUnits)
      .CreativeCommon("*");

  private static ExItemDef GearBlankPinion(string domain) =>
    ExItemDef
      .Create(domain, "castgearblankpinion", "stock/castgearblankpinion")
      .Shape("iiex:item/castgearblankpinion")
      .MaxStackSize(StackRule.Metal(GearBlankPinionUnits))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", GearBlankPinionUnits)
      .CreativeCommon("*");

  private static ExItemDef GearBlankSpur(string domain) =>
    ExItemDef
      .Create(domain, "castgearblankspur", "stock/castgearblankspur")
      .Shape("iiex:item/castgearblankspur")
      .MaxStackSize(StackRule.Metal(GearBlankSpurUnits))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", GearBlankSpurUnits)
      .CreativeCommon("*");

  private static ExItemDef GearBlankBevel(string domain) =>
    ExItemDef
      .Create(domain, "castgearblankbevel", "stock/castgearblankbevel")
      .Shape("iiex:item/castgearblankbevel")
      .MaxStackSize(StackRule.Metal(GearBlankBevelUnits))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", GearBlankBevelUnits)
      .CreativeCommon("*");

  private static ExItemDef GearBlankSpurDrilled(string domain) =>
    ExItemDef
      .Create(domain, "gearblankspur-drilled", "machined/gearblankspur-drilled")
      .Shape("iiex:item/gearblankspur-drilled")
      .MaxStackSize(StackRule.Metal(GearBlankSpurDrilledUnits))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", GearBlankSpurDrilledUnits)
      .CreativeCommon("*");

  private static ExItemDef GearBlankBevelTurned(string domain) =>
    ExItemDef
      .Create(domain, "gearblankbevel-turned", "machined/gearblankbevel-turned")
      .Shape("iiex:item/gearblankbevel-turned")
      .MaxStackSize(StackRule.Metal(GearBlankBevelTurnedUnits))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", GearBlankBevelTurnedUnits)
      .CreativeCommon("*");

  private static ExItemDef RollerBlank(string domain) =>
    ExItemDef
      .Create(domain, "castrollerblank", "stock/castrollerblank")
      .HiddenInHand()
      .Shape("iiex:item/castrollerblank")
      .MaxStackSize(StackRule.Metal(RollerBlankUnits))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", RollerBlankUnits)
      .CreativeCommon("*");

  private static ExItemDef CylinderBlank(string domain) =>
    ExItemDef
      .Create(domain, "cylinderblank", "stock/cylinderblank")
      .Shape("iiex:item/cylinderblank")
      .MaxStackSize(StackRule.Metal(CylinderBlankUnits))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", CylinderBlankUnits)
      .CreativeCommon("*");
}
