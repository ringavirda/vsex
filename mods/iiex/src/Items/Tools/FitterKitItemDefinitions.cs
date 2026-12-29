using System.Collections.Generic;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Machining;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Items.Tools;

/// <summary>
/// The fitter's kit the bench's sequences hold: the file and the scraper, which carry a
/// <see cref="MachineTool"/> tier, and the calipers, which cut nothing and carry none. The anvil forges the
/// file's and the scraper's bit; the grid fits it to a stick.
/// </summary>
public class FitterKitItemDefinitions : IExItemDefProvider {
  /// <summary>The file's code, without a domain; the metal variant follows.</summary>
  public const string FileCode = "file";

  /// <summary>The scraper's code, without a domain; the metal variant follows.</summary>
  public const string ScraperCode = "scraper";

  /// <summary>The file's smithed bit, without a domain; the metal variant follows.</summary>
  public const string FileBitCode = "filebit";

  /// <summary>The scraper's smithed bit, without a domain; the metal variant follows.</summary>
  public const string ScraperBitCode = "scraperbit";

  /// <summary>The calipers' code, without a domain; the metal variant follows.</summary>
  public const string CalipersCode = "calipers";

  /// <summary>The item attribute holding the chance, 0 to 1, that a completed bench step costs the
  /// tool a durability point; absent, every step costs one.</summary>
  public const string StepWearKey = "stepWear";

  /// <summary>The chance a completed step wears the calipers.</summary>
  public const double CalipersStepWear = 0.1;

  /// <summary>Metal to the tier a file or scraper cuts at, checked against
  /// <see cref="StrokeJob.MinTier"/>: iron works cast iron, wrought iron and brass.</summary>
  public static readonly IReadOnlyDictionary<string, int> CuttingTiers =
    new Dictionary<string, int> { ["iron"] = 1, ["steel"] = 2 };

  /// <summary>Steps a file or scraper survives, by metal.</summary>
  public static readonly IReadOnlyDictionary<string, int> CuttingDurability =
    new Dictionary<string, int> { ["iron"] = 120, ["steel"] = 300 };

  /// <summary>Checks the calipers survive, by metal; a check wears them one time in ten.</summary>
  public static readonly IReadOnlyDictionary<string, int> CalipersDurability =
    new Dictionary<string, int> { ["iron"] = 100, ["meteoriciron"] = 120 };

  /// <summary>Each bit's code to its material units, from the union volume of its drawn boxes at 2.5 u a vx3.</summary>
  public static readonly IReadOnlyDictionary<string, int> BitUnits =
    new Dictionary<string, int> { [FileBitCode] = 9, [ScraperBitCode] = 8 };

  /// <summary>The stack size of each bit by the bolt and rivet family: 32 at 25 units, to the nearest power of two.</summary>
  public static readonly IReadOnlyDictionary<string, int> BitStacks =
    new Dictionary<string, int> { [FileBitCode] = 64, [ScraperBitCode] = 128 };

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      HandToolStorage.Rackable(Cutting(domain, FileCode), 14),
      HandToolStorage.Rackable(Cutting(domain, ScraperCode), 13),
      Bit(domain, FileBitCode),
      Bit(domain, ScraperBitCode),
      HandToolStorage.Rackable(Calipers(domain), 8.7),
    ];

  /// <summary>A forged bit: the blade or shank in the metal, with no handle.</summary>
  private static ExItemDef Bit(string domain, string code) {
    ExItemDef def = ExItemDef
      .Create(domain, code, $"stock/{code}")
      .Shape($"{domain}:item/{code}")
      .Views(ItemViewKind.Lump)
      .VariantGroup("metal", [.. CuttingTiers.Keys])
      .MaxStackSize(BitStacks[code])
      .MaterialDensity(7850)
      .Attribute("materialUnits", BitUnits[code])
      .CreativeCommon("*");
    foreach (string metal in CuttingTiers.Keys)
      def.TextureByType(
        $"*-{metal}",
        "metal",
        $"game:block/metal/ingot/{metal}"
      );
    return def;
  }

  /// <summary>A handled cutting tool: the drawn blade in the metal, the handle in wood and the ferrule in
  /// brass.</summary>
  private static ExItemDef Cutting(string domain, string code) {
    ExItemDef def = MachineTool
      .Itemtype(
        domain,
        code,
        CuttingTiers,
        $"{domain}:item/{code}",
        variantGroup: "metal",
        assetName: $"tools/{code}"
      )
      .Views(ItemViewKind.Lump, tip: "+x")
      .MaterialDensity(7850);
    foreach ((string metal, int durability) in CuttingDurability) {
      def.TextureByType(
          $"*-{metal}",
          "metal",
          $"game:block/metal/ingot/{metal}"
        )
        .TextureByType($"*-{metal}", "wood", "game:item/tool/handle")
        .TextureByType($"*-{metal}", "brass", "game:block/metal/ingot/brass")
        .RootKeyByType("durabilityByType", $"*-{metal}", durability);
    }
    return def;
  }

  /// <summary>The calipers: no tier, a metal that sets only the checks they last, and a step wear of one
  /// in ten.</summary>
  private static ExItemDef Calipers(string domain) {
    ExItemDef def = ExItemDef
      .Create(domain, CalipersCode, $"tools/{CalipersCode}")
      .Shape($"{domain}:item/{CalipersCode}")
      .Views(ItemViewKind.Lump, tip: "+x", guiRotation: new Vec3d(70, -140, 0))
      .VariantGroup("metal", [.. CalipersDurability.Keys])
      .MaxStackSize(1)
      .MaterialDensity(7850)
      .Attribute(StepWearKey, CalipersStepWear)
      .CreativeCommon("*");
    foreach ((string metal, int durability) in CalipersDurability)
      def.TextureByType(
          $"*-{metal}",
          "metal",
          $"game:block/metal/ingot/{metal}"
        )
        .RootKeyByType("durabilityByType", $"*-{metal}", durability);
    return def;
  }
}
