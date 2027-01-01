using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Items.Castings;

namespace IronIndustryExpanded.Structures.Machines.Lathe;

/// <summary>
/// The lathe's castings once they are worked at the bench: a casting is worked only where it cannot do its job as cast.
/// Each is worth the units of the casting it is worked from.
/// </summary>
public class LatheBenchItemDefinitions : IExItemDefProvider {
  /// <summary>The bed section with its ways planed; five make the bed.</summary>
  public const string BedSectionCode = "lathe-bedsection";

  /// <summary>The swing plate as cast and its two screw brackets with their eyes bored for the guide screw.</summary>
  public const string BracketsCode = "lathe-brackets";

  /// <summary>The cross slide with its table face planed and its screw boss bored.</summary>
  public const string CrossSlideCode = "lathe-crossslide";

  /// <summary>The saddle with its bridge and turret seat planed and its nut threads chased.</summary>
  public const string SaddleCode = "lathe-saddle";

  /// <summary>The headstock kit with its two standards' bush seats and its drive bracket's eye bored, the head base as cast.</summary>
  public const string HeadstockCode = "lathe-headstock";

  /// <summary>The poppet with its barrel bored and its base planed.</summary>
  public const string PoppetCode = "lathe-poppet";

  /// <summary>The faceplate with its spindle seat bored.</summary>
  public const string FaceplateCode = "lathe-faceplate";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    LooseKits.Hidden([
      Worked(
          domain,
          BedSectionCode,
          CastPartItemDefinitions.BedSectionUnits,
          ItemViewKind.Bulk
        )
        .HiddenInHand(),
      Worked(
        domain,
        BracketsCode,
        CastPartItemDefinitions.LatheBracketsUnits,
        ItemViewKind.Plate
      ),
      Worked(
        domain,
        CrossSlideCode,
        CastPartItemDefinitions.SlideUnits,
        ItemViewKind.Lump
      ),
      Worked(
        domain,
        SaddleCode,
        CastPartItemDefinitions.LatheSaddleUnits,
        ItemViewKind.Lump
      ),
      Worked(
        domain,
        HeadstockCode,
        CastPartItemDefinitions.LatheHeadstockUnits,
        ItemViewKind.Lump
      ),
      Worked(
        domain,
        PoppetCode,
        CastPartItemDefinitions.LathePoppetUnits,
        ItemViewKind.Lump
      ),
      Worked(
        domain,
        FaceplateCode,
        CastPartItemDefinitions.LatheFaceplateUnits,
        ItemViewKind.Plate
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
