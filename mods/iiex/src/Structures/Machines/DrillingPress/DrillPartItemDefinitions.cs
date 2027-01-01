using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Items.Castings;

namespace IronIndustryExpanded.Structures.Machines.DrillingPress;

/// <summary>
/// The drilling machine's castings once they are worked at the bench: a casting is worked only where a face must slide
/// or a bore must fit. Each is worth the units of the casting it is worked from.
/// </summary>
public class DrillPartItemDefinitions : IExItemDefProvider {
  /// <summary>The column with the slide the table's knee rides on planed.</summary>
  public const string ColumnCode = "drillpress-column";

  /// <summary>The table with the faces of its knee that slide on the column planed.</summary>
  public const string TableCode = "drillpress-table";

  /// <summary>The head with the eyes the head shaft turns in bored.</summary>
  public const string HeadCode = "drillpress-head";

  /// <summary>The head frame with the rings the capstan handle's shaft turns in bored and the upper bearing with the seat its bush fits bored.</summary>
  public const string HeadFittingsCode = "drillpress-headfittings";

  /// <summary>The sleeve with its rack teeth cut and the seat of its foot bored.</summary>
  public const string SleeveCode = "drillpress-sleeve";

  /// <summary>The head shaft's stepped cone with both pieces' bores cut to the shaft.</summary>
  public const string HeadConeCode = "drillpress-headcone";

  /// <summary>The drive shaft's stepped cone with both pieces' bores cut to the shaft.</summary>
  public const string BaseConeCode = "drillpress-basecone";

  /// <summary>The top and the foot bracket with the bosses the height screw turns in bored.</summary>
  public const string BracketsCode = "drillpress-brackets";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    LooseKits.Hidden([
      Worked(
          domain,
          ColumnCode,
          CastPartItemDefinitions.DrillColumnUnits,
          ItemViewKind.Lump
        )
        .HiddenInHand(),
      Worked(
        domain,
        TableCode,
        CastPartItemDefinitions.DrillTableUnits,
        ItemViewKind.Plate
      ),
      Worked(
        domain,
        HeadCode,
        CastPartItemDefinitions.DrillHeadUnits,
        ItemViewKind.Lump
      ),
      Worked(
        domain,
        HeadFittingsCode,
        CastPartItemDefinitions.DrillHeadFittingsUnits,
        ItemViewKind.Lump
      ),
      Worked(
        domain,
        SleeveCode,
        CastPartItemDefinitions.DrillSleeveUnits,
        ItemViewKind.Lump
      ),
      Worked(
        domain,
        HeadConeCode,
        CastPartItemDefinitions.DrillHeadConeUnits,
        ItemViewKind.Lump
      ),
      Worked(
        domain,
        BaseConeCode,
        CastPartItemDefinitions.DrillBaseConeUnits,
        ItemViewKind.Lump
      ),
      Worked(
        domain,
        BracketsCode,
        CastPartItemDefinitions.DrillBracketsUnits,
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
