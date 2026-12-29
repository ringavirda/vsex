using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.Items;

namespace IronIndustryExpanded.Items;

/// <summary>
/// The bulk cast stock the long flask pours: billet, bloom and slab, the rolling mill's cast-side feed.
/// Masses are declared, not derived from the art.
/// </summary>
public class CastStockItemDefinitions : IExItemDefProvider {
  /// <summary>Units of cast iron in one billet. A 240 vx^3 lane cavity.</summary>
  public const int BilletUnits = 600;

  /// <summary>Units of cast iron in one bloom. A 400 vx^3 lane cavity.</summary>
  public const int BloomUnits = 1000;

  /// <summary>Units of cast iron in one slab. A 12 x 4 x 45 slab, 2160 vx^3.</summary>
  public const int SlabUnits = 5400;

  /// <summary>Each form, its mass and the pattern type that casts it, in emit order.</summary>
  public static readonly IReadOnlyList<(
    string Form,
    int Units,
    string Pattern
  )> Forms =
  [
    ("billet", BilletUnits, "castbillets"),
    ("bloom", BloomUnits, "castblooms"),
    ("slab", SlabUnits, "castslab"),
  ];

  /// <summary>Units in one piece of <paramref name="form"/>, or 0 for a form that is not cast stock.</summary>
  public static int UnitsOf(string form) =>
    Forms.FirstOrDefault(f => f.Form == form).Units;

  /// <summary>The <see cref="ExpandedLib.Industry.Forming.StockForm"/> a piece of <paramref name="form"/> is
  /// rolled as. Must not be the bare variant name: <c>bloom</c> is the shingled bloom's form.</summary>
  public static string FormOf(string form) => "cast" + form;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [Stock(domain)];

  private static ExItemDef Stock(string domain) {
    // shapeByType and attributesByType key off the single `form` variant.
    var shapeByType = new Dictionary<string, object>();
    var byType = new Dictionary<string, object>();
    foreach ((string form, int units, _) in Forms) {
      shapeByType["*-" + form] = new { @base = $"iiex:item/cast{form}" };
      // No route takes stockForm's value, so the mill refuses cast stock.
      var attributes = new Dictionary<string, object> {
        ["materialUnits"] = units,
        ["stockForm"] = FormOf(form),
        ["forgable"] = true,
        ["inForgeTransform"] = StockItemDefinitions.InForgeTransform,
      };
      if (form == "slab")
        attributes["itemViews"] = new { held = "hidden" };
      byType["*-" + form] = attributes;
    }

    return ExItemDef
      .Create(domain, "caststock", "stock/caststock")
      // Composes its own mesh per state; a part-rolled billet reads as part-rolled in hand.
      .Class<ItemStockPiece>()
      .Shape("iiex:item/castbillet")
      .RootKey("shapeByType", shapeByType)
      .VariantGroup("form", [.. Forms.Select(f => f.Form)])
      // Each piece carries its own heat; pieces never merge.
      .MaxStackSize(1)
      .MaterialDensity(7200)
      // Pig iron's melting point (1150 C); cast iron's is 1200. The density is cast iron's.
      .CombustibleProps(new { meltingPoint = 1150 })
      .RootKey("attributesByType", byType)
      .CreativeCommon("*");
  }
}
