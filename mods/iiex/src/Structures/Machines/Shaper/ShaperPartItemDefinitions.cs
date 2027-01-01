using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Items.Castings;

namespace IronIndustryExpanded.Structures.Machines.Shaper;

/// <summary>
/// The shaper's castings once they are worked at the bench: a casting is worked only where a face must slide or a
/// bore must fit. Each is worth the units of the casting it is worked from.
/// </summary>
public class ShaperPartItemDefinitions : IExItemDefProvider {
  /// <summary>The ways with the faces the ram and its gibs slide on planed.</summary>
  public const string WaysCode = "shaper-ways";

  /// <summary>The saddle with the plate, cheeks and lips it slides on the standard's ways by planed.</summary>
  public const string SaddleCode = "shaper-saddle";

  /// <summary>The ram with the faces that run on the ways and under the gibs planed.</summary>
  public const string RamCode = "shaper-ram";

  /// <summary>The toolhead swivel with its guides planed and its screw boss bored, the slide with its face planed and its clapper ears bored, and the clapper with its bed planed.</summary>
  public const string ToolheadCode = "shaper-toolhead";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    LooseKits.Hidden([
      Worked(
          domain,
          WaysCode,
          CastPartItemDefinitions.ShaperWaysUnits,
          ItemViewKind.Bulk
        )
        .HiddenInHand(),
      Worked(
        domain,
        SaddleCode,
        CastPartItemDefinitions.SlideUnits,
        ItemViewKind.Lump
      ),
      Worked(
        domain,
        RamCode,
        CastPartItemDefinitions.ShaperRamUnits,
        ItemViewKind.Lump
      ),
      Worked(
        domain,
        ToolheadCode,
        CastPartItemDefinitions.ShaperToolheadUnits,
        ItemViewKind.Lump
      ),
    ]);

  private static ExItemDef Worked(
    string domain,
    string code,
    int units,
    ItemViewKind kind
  ) =>
    ExItemDef
      .Create(domain, code, $"machined/{code}")
      .Shape($"iiex:item/{code}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .Attribute("materialUnits", units)
      .Views(kind)
      .CreativeCommon("*");
}
