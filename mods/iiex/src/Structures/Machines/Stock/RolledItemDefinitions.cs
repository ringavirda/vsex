using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Storage;
using IronIndustryExpanded.Items.Fasteners;

namespace IronIndustryExpanded.Structures.Machines.Stock;

/// <summary>
/// The rolled-product catalogue: what the shear claims off a mill schedule. Each is a finished part, not
/// stock - it carries no <c>WorkPiece</c>, does not re-enter the mill, and stacks.
/// </summary>
public class RolledItemDefinitions : IExItemDefProvider {
  // Masses follow the density rule: 1 vx^3 = 2.5 u, applied to the drawn section.

  // 4x0.25x10 = 10 vx^3; two off one plate bar (50 u) conserve exactly.
  private const int NailPlateUnits = 25;

  // 2x0.5x20 = 20 vx^3, one bloom rolled flat.
  private const int MerchantBarUnits = 50;

  // 2x0.5x10 = 10 vx^3, half a merchant bar; two off one conserve it.
  private const int MerchantBarHalfUnits = 25;

  // 4x0.25x20 = 20 vx^3, one bloom rolled on the wide set.
  private const int PlateBarUnits = 50;

  // 1x1x20 = 20 vx^3, one pile bar rolled square in the groove.
  private const int SquareBarUnits = 50;

  // 1x1x10 = 10 vx^3, half a square bar; two off one conserve it.
  private const int SquareBarHalfUnits = 25;

  // 0.5x0.5x20 = 5 vx^3, one piece cut from a rolled 80; four off it conserve the 50 u stage.
  private const double SmallSquareUnits = 12.5;

  // 0.5x0.5x10 = 2.5 vx^3, half a small square; two off one conserve it.
  private const double SmallSquareHalfUnits = 6.25;

  // 0.25x0.25x20 = 1.25 vx^3, one piece; four off a rolled 80 conserve its 12.5 u.
  private const double HeadingRodUnits = 3.125;

  private const string RolledIron = "game:block/metal/sheet-plain/iron5";

  // The declared mass of every product, by code.
  private static readonly System.Collections.Generic.Dictionary<
    string,
    double
  > Units = new() {
    ["nailplate"] = NailPlateUnits,
    ["merchantbar"] = MerchantBarUnits,
    ["merchantbarhalf"] = MerchantBarHalfUnits,
    ["platebar"] = PlateBarUnits,
    ["squarebar"] = SquareBarUnits,
    ["squarebarhalf"] = SquareBarHalfUnits,
    ["smallsquare"] = SmallSquareUnits,
    ["smallsquarehalf"] = SmallSquareHalfUnits,
    ["headingrod"] = HeadingRodUnits,
  };

  /// <summary>The extents of each product lying flat, longest first, in voxels, by code.</summary>
  public static readonly IReadOnlyDictionary<
    string,
    (double Length, double Width, double Height)
  > Sizes = new Dictionary<string, (double Length, double Width, double Height)> {
    ["nailplate"] = (10, 4, 0.25),
    ["merchantbar"] = (20, 2, 0.5),
    ["merchantbarhalf"] = (10, 2, 0.5),
    ["platebar"] = (20, 4, 0.25),
    ["squarebar"] = (20, 1, 1),
    ["squarebarhalf"] = (10, 1, 1),
    ["smallsquare"] = (20, 0.5, 0.5),
    ["smallsquarehalf"] = (10, 0.5, 0.5),
    ["headingrod"] = (20, 0.25, 0.25),
  };

  /// <summary>The ground layout of the product <paramref name="code"/>, which stacks to
  /// <paramref name="maxStack"/>. The half that keys a shaft joint lies in a loose heap, as bolts do.</summary>
  public static StorageSpec GroundSpecOf(string code, int maxStack) {
    (double length, double width, double height) = Sizes[code];
    return ExStorage.Classify(
      new StorageFacts(
        length,
        width,
        height,
        1,
        maxStack,
        Fastener: code == FastenerItemDefinitions.KeyHalfCode
      )
    );
  }

  /// <summary>The metal a rolled product carries, or 0 for a code this mod rolls nothing for.</summary>
  public static double UnitsOf(string code) =>
    Units.TryGetValue(code, out double units) ? units : 0;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      NailPlate(domain),
      MerchantBar(domain),
      MerchantBarHalf(domain),
      PlateBar(domain),
      SquareBar(domain),
      SquareBarHalf(domain),
      SmallSquare(domain),
      SmallSquareHalf(domain),
      HeadingRod(domain),
    ];

  /// <summary>The strip the nail machine cuts into nails and strips.</summary>
  private static ExItemDef NailPlate(string domain) =>
    Product(
        domain,
        "nailplate",
        "iiex:item/rolled-nailplate",
        NailPlateUnits,
        plate: true
      )
      .Class<Structures.Machines.FastenerBenches.ItemBenchStock>();

  /// <summary>The bar a bloom rolls to on the flat set; four join into a four-bar pile.</summary>
  private static ExItemDef MerchantBar(string domain) =>
    Product(domain, "merchantbar", "iiex:forming/bloom", MerchantBarUnits)
      .ShapeSelectiveElements("MerchantBar/*")
      .Attribute("forgable", true)
      .Attribute("inForgeTransform", StockItemDefinitions.InForgeTransform);

  /// <summary>Half a merchant bar, as the shear cuts it; four lie together as the rod pile.</summary>
  private static ExItemDef MerchantBarHalf(string domain) =>
    Product(
        domain,
        "merchantbarhalf",
        "iiex:forming/bloom",
        MerchantBarHalfUnits
      )
      .ShapeSelectiveElements("MerchantBarHalf/*")
      .Attribute("forgable", true)
      .Attribute("inForgeTransform", StockItemDefinitions.InForgeTransform);

  /// <summary>The bar a bloom rolls to on the wide set.</summary>
  private static ExItemDef PlateBar(string domain) =>
    Product(
        domain,
        "platebar",
        "iiex:forming/bloom",
        PlateBarUnits,
        plate: true
      )
      .ShapeSelectiveElements("PlateBar/*")
      .Attribute("forgable", true)
      .Attribute("inForgeTransform", StockItemDefinitions.InForgeTransform);

  /// <summary>The square bar a pile's bar rolls to in the groove; at No. 1 it joins no pile.</summary>
  private static ExItemDef SquareBar(string domain) =>
    Product(domain, "squarebar", "iiex:forming/pile", SquareBarUnits)
      .Class<Structures.Machines.Stock.ItemSquareBar>()
      .ShapeSelectiveElements("SquareBar/*")
      .Attribute("forgable", true)
      .Attribute("inForgeTransform", StockItemDefinitions.InForgeTransform);

  /// <summary>Half a square bar, as the shear cuts it; four lie together as the rod pile.</summary>
  private static ExItemDef SquareBarHalf(string domain) =>
    Product(domain, "squarebarhalf", "iiex:forming/pile", SquareBarHalfUnits)
      .Class<Structures.Machines.Stock.ItemSquareBar>()
      .ShapeSelectiveElements("SquareBarHalf/*")
      .Attribute("forgable", true)
      .Attribute("inForgeTransform", StockItemDefinitions.InForgeTransform);

  /// <summary>One piece of the small square a rolled 80 is cut into; the riveter's bolt die stock.</summary>
  private static ExItemDef SmallSquare(string domain) =>
    Product(domain, "smallsquare", "iiex:forming/pile", SmallSquareUnits)
      .Class<Structures.Machines.FastenerBenches.ItemBenchStock>()
      .ShapeSelectiveElements("SmallSquare/*")
      .Attribute("forgable", true)
      .Attribute("inForgeTransform", StockItemDefinitions.InForgeTransform);

  /// <summary>Half a small square, as the shear cuts it; it keys a shaft joint as the shaft key does.</summary>
  private static ExItemDef SmallSquareHalf(string domain) =>
    Product(
        domain,
        FastenerItemDefinitions.KeyHalfCode,
        "iiex:forming/pile",
        SmallSquareHalfUnits
      )
      .ShapeSelectiveElements("SmallSquareHalf/*")
      .Attribute("forgable", true)
      .Attribute("inForgeTransform", StockItemDefinitions.InForgeTransform);

  /// <summary>One piece of the heading rod a rolled 80 is cut into; the riveter's rivet die stock.</summary>
  private static ExItemDef HeadingRod(string domain) =>
    Product(domain, "headingrod", "iiex:forming/pile", HeadingRodUnits)
      .Class<Structures.Machines.FastenerBenches.ItemBenchStock>()
      .ShapeSelectiveElements("HeadingRod/*");

  // Every rolled product is wrought iron at a finished section, stackable, priced in metal units.
  private static ExItemDef Product(
    string domain,
    string code,
    string shape,
    double units,
    bool plate = false
  ) {
    int maxStack = plate
      ? IronIndustryExpanded.Items.StackRule.Of(8, 200, units)
      : IronIndustryExpanded.Items.StackRule.Of(16, 100, units);
    return StockGround
      .Lay(
        ExItemDef.Create(domain, code, $"stock/{code}"),
        GroundSpecOf(code, maxStack),
        code,
        RolledIron
      )
      .Shape(shape)
      .TextureAll(RolledIron)
      .MaxStackSize(maxStack)
      .MaterialDensity(7850)
      .Attribute("materialUnits", units)
      .CreativeCommon("*");
  }
}
