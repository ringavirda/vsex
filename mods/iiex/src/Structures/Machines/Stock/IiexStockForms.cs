using System.IO;
using ExpandedLib.Industry.Forming;

namespace IronIndustryExpanded.Structures.Machines.Stock;

/// <summary>iiex's stock form file as the dll carries it, for the definitions, which are built before any catalogue
/// loads. At run time the forms are read from <see cref="StockFormRegistry.Shared"/>.</summary>
internal static class IiexStockForms {
  internal const string Resource = "iiex.stockforms.json";

  /// <summary>The forms and feedstock of <c>config/stockforms/iiex.json</c>.</summary>
  internal static StockFormSet Shipped { get; } = Read();

  private static StockFormSet Read() {
    using var reader = new StreamReader(
      typeof(IiexStockForms).Assembly.GetManifestResourceStream(Resource)!
    );
    return StockFormSet.Read(
      "iiex:config/stockforms/iiex.json",
      reader.ReadToEnd()
    );
  }
}
