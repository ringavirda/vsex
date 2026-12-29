using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Forming;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Structures.Machines.BellyHelve;

namespace IronIndustryExpanded.Structures.Machines.Stock;

/// <summary>
/// The rolling-mill work pieces: stock as it comes off the helve hammer and as it exists part-way through a
/// schedule. One item per <see cref="StockForm"/>, carrying its gauge and its heat on the stack
/// (<see cref="WorkPiece"/>).
/// </summary>
public class StockItemDefinitions : IExItemDefProvider {
  /// <summary>Units of metal in a piece, by form, at 1 vx^3 = 2.5 u.</summary>
  private static readonly Dictionary<string, double> Units = new() {
    // One puddled ball: 2x2x5.
    ["bloom"] = 50,
    // 2x0.5x20 and 4x0.25x20, both 20 vx^3: the bloom's metal, rolled out.
    ["merchantbar"] = 50,
    ["platebar"] = 50,
    // 2x2x5N: N bars, 20N vx^3; the two-bar form is the iron rod's and half of a four-bar pile.
    ["pile2"] = 100,
    ["pile4"] = 200,
    // Four halves of 25: 2x2x10.
    ["rodpile"] = 100,
    // Two, two and four 2x2x5 blooms.
    ["bloompile2"] = 100,
    ["bloompilerod"] = 100,
    ["bloompile4"] = 200,
    // 1x1x20 = 20 vx^3, and 0.5x0.5x20 = 5 vx^3 one piece alone.
    ["squarebar"] = 50,
    ["smallsquare"] = 12.5,
  };

  /// <summary>Lays a piece on the forge's floor; the same value the iron rod's patch gives vanilla's rod.</summary>
  public static readonly object InForgeTransform = new {
    translation = new {
      x = 0,
      y = 0,
      z = 0,
    },
    origin = new {
      x = 0.5,
      y = 0,
      z = 0.5,
    },
    scale = 0.75,
  };

  /// <summary>The metal a piece of <paramref name="form"/> carries, or 0 for a form this mod pours no item
  /// for.</summary>
  public static double UnitsOf(string form) =>
    Units.TryGetValue(form, out double units) ? units : 0;

  // The states each form can be worked into are declared in the stage catalogue, in
  // assets/iiex/config/processroutes/, generated before the object loader builds items.

  // The forms this mod pours, from its own file: another mod's form ships its own item under its own domain.
  public static IEnumerable<ExItemDef> Definitions(string domain) {
    Dictionary<string, StockForm> forms =
      IiexStockForms.Shipped.Forms.ToDictionary(form => form.Name);
    return Units
      .Keys.Where(forms.ContainsKey)
      .Select(name => Stock(domain, forms[name]));
  }

  private static ExItemDef Stock(string domain, StockForm form) {
    // The shape is the form's as-shingled stage: the fallback for a fresh, unworked piece.
    ExItemDef def = ExItemDef.Create(
      domain,
      $"stock-{form.Name}",
      $"stock/stock-{form.Name}"
    );
    // Either class composes its own mesh per state; the bloom piles also lie on an anvil.
    def =
      Shingling.BloomsIn($"iiex:stock-{form.Name}") > 0
        ? def.Class<Structures.Machines.Stock.ItemBloomPile>()
        : def.Class<Structures.Machines.Stock.ItemStockPiece>();
    def = StockGround.Piece(
      def,
      StockGround.SpecOf(
        form,
        Shingling.BloomsIn($"iiex:stock-{form.Name}") == 0
      )
    );
    return def.Shape(form.Shape ?? "game:item/ingot")
      .ShapeSelectiveElements((form.BaseElement ?? "") + "/*")
      // Equal pieces stack by the bloom's rule; a gauge or progress mark on a stack keeps unequal pieces apart.
      .MaxStackSize(StackRule.Of(64, 100, Units[form.Name]))
      .MaterialDensity(7800)
      .Attribute("materialUnits", Units[form.Name])
      .Attribute("stockForm", form.Name)
      // Vanilla's forge takes only what sets `forgable`; the admission patch judges the size.
      .Attribute("forgable", true)
      .Attribute("inForgeTransform", InForgeTransform)
      // `temperature` is vanilla's own attribute; the engine cools the piece in the hand.
      .CreativeCommon("*");
  }
}
