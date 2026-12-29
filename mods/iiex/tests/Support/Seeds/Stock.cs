using ExpandedLib.Industry.Forming;

namespace IronIndustryExpanded.Tests;

/// <summary>The forms in <see cref="StockFormRegistry.Shared"/>: iiex's by name, and a test's own.</summary>
public static class Stock {
  public static StockForm Bloom => Of("bloom");
  public static StockForm MerchantBar => Of("merchantbar");
  public static StockForm PlateBar => Of("platebar");
  public static StockForm Pile2 => Of("pile2");
  public static StockForm Pile4 => Of("pile4");
  public static StockForm RodPile => Of("rodpile");
  public static StockForm BloomPile2 => Of("bloompile2");
  public static StockForm BloomPile4 => Of("bloompile4");
  public static StockForm SmallSquare => Of("smallsquare");

  /// <summary>Registers a test's own form, replacing one of the same name.</summary>
  public static void Register(StockForm form) {
    Unregister(form.Name);
    StockFormRegistry.Shared.Contribute(
      new StockFormSet(StockFormSet.CurrentSchema, [form], [])
    );
  }

  /// <summary>Drops a test's own form.</summary>
  public static void Unregister(string name) =>
    StockFormRegistry.Shared.Remove(name);

  private static StockForm Of(string name) =>
    StockFormRegistry.Shared.All[name];
}
