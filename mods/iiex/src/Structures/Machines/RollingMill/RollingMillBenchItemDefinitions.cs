using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Items.Castings;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Machines.RollingMill;

/// <summary>
/// The rolling mill's castings once they are worked at the bench: the standard and the pinion stand, and the scraped
/// standard and chock that wait for their seat or the lathe. Each is worth the units of the casting it is worked from.
/// The bed and the apron pair are used as cast.
/// </summary>
public class RollingMillBenchItemDefinitions : IExItemDefProvider {
  /// <summary>A standard scraped true, its screw box seat not yet cut.</summary>
  public const string ShapedStandardCode = "shaped-rollingmill-standard";

  /// <summary>A chock scraped true, its bore not yet turned.</summary>
  public const string ShapedChockCode = "shaped-rollingmill-chock";

  /// <summary>A standard with the screw box's hexagonal seat cut.</summary>
  public const string StandardCode = "rollingmill-standard";

  /// <summary>The pinion stand with its bearing seats worked.</summary>
  public const string PinionStandCode = "rollingmill-pinionstand";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Worked(
          domain,
          ShapedStandardCode,
          "cast-rollingmill-standard",
          CastPartItemDefinitions.RollingMillStandardUnits,
          ItemViewKind.Plate,
          new Vec3d(150, 89, -90)
        )
        .HiddenInHand(),
      Worked(
        domain,
        ShapedChockCode,
        ShapedChockCode,
        CastPartItemDefinitions.RollingMillChockUnits,
        ItemViewKind.Lump
      ),
      Worked(
          domain,
          StandardCode,
          StandardCode,
          CastPartItemDefinitions.RollingMillStandardUnits,
          ItemViewKind.Plate,
          new Vec3d(150, 89, -90)
        )
        .HiddenInHand(),
      Worked(
        domain,
        PinionStandCode,
        PinionStandCode,
        CastPartItemDefinitions.RollingMillPinionStandUnits,
        ItemViewKind.Lump
      ),
    ];

  private static ExItemDef Worked(
    string domain,
    string code,
    string shape,
    int units,
    ItemViewKind kind,
    Vec3d? guiRotation = null
  ) =>
    ExItemDef
      .Create(domain, code, $"machined/{code}")
      .Shape($"iiex:item/{shape}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .Attribute("materialUnits", units)
      .Views(kind, guiRotation: guiRotation)
      .CreativeCommon("*");
}
