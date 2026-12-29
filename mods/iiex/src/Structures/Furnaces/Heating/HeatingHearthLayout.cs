using System.Collections.Generic;
using System.Linq;

namespace IronIndustryExpanded.Structures.Furnaces.Heating;

/// <summary>
/// What a reheat furnace's hearth can hold, and which shape elements draw it. The bed is three rows
/// wide, footprint 3x2 (a slab is two cells deep).
/// </summary>
public static class HeatingHearthLayout {
  /// <summary>The stock forms the hearth has art for. One element per form per row.</summary>
  public enum Stock {
    CastBillet,
    CastBloom,
    CastSlab,
  }

  /// <summary>Rows on the bed - one piece each.</summary>
  public const int Rows = 3;

  /// <summary>Cast slabs a row draws, stacked.</summary>
  public const int SlabsPerRow = 2;

  /// <summary>Whether the hearth draws <paramref name="stock"/> lying in <paramref name="row"/>; a 45-long
  /// cast slab lies along the bed's length, so the centre row has none.</summary>
  public static bool Draws(HearthRows.Row row, Stock stock) =>
    stock != Stock.CastSlab || row != HearthRows.Row.Centre;

  /// <summary>Cast slabs a full charge lays: every row that draws one, <see cref="SlabsPerRow"/> each.</summary>
  public static int SlabsPerCharge =>
    HearthRows.All.Count(row => Draws(row, Stock.CastSlab)) * SlabsPerRow;

  // Element base names, in shape declaration order; suffix differs per group (below).
  private static readonly Dictionary<Stock, string> _base = new() {
    [Stock.CastBillet] = "CastBillets",
    [Stock.CastBloom] = "CastBlooms",
    [Stock.CastSlab] = "CastSlabs",
  };

  // Items1 left, Items3 centre, Items2 right (not positional); children carry the group's suffix.
  private static readonly Dictionary<HearthRows.Row, string> _suffix = new() {
    [HearthRows.Row.Left] = "",
    [HearthRows.Row.Centre] = "3",
    [HearthRows.Row.Right] = "2",
  };

  /// <summary>The element path drawing <paramref name="stock"/> lying in <paramref name="row"/>.</summary>
  public static string Element(HearthRows.Row row, Stock stock) =>
    HearthRows.ElementGroup(row) + "/" + _base[stock] + _suffix[row] + "/*";

  /// <summary>Maps a stock item's code to the form the hearth draws, or null when the item is not
  /// hearth stock.</summary>
  public static Stock? StockOf(string? itemPath) {
    if (string.IsNullOrEmpty(itemPath))
      return null;
    // The cast three share one itemtype with a form variant; matched on the whole code, not a bare form name.
    if (itemPath.StartsWith("caststock-billet"))
      return Stock.CastBillet;
    if (itemPath.StartsWith("caststock-bloom"))
      return Stock.CastBloom;
    if (itemPath.StartsWith("caststock-slab"))
      return Stock.CastSlab;
    return null;
  }

  /// <summary>Every element to draw for the given contents: the structural groups always, plus one
  /// stock element per loaded row. A null entry is an empty row.</summary>
  public static string[] ElementsFor(IReadOnlyList<Stock?> rows) {
    var els = new List<string> { "Base/*", "BaseExtension/*", "Bed/*" };
    foreach (HearthRows.Row row in HearthRows.All)
      if (rows[(int)row] is { } stock)
        els.Add(Element(row, stock));
    return [.. els];
  }
}
