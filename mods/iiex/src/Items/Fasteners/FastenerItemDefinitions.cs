using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items.Tools;

namespace IronIndustryExpanded.Items.Fasteners;

/// <summary>
/// The fasteners this mod makes. Nails stay vanilla's (<c>game:metalnailsandstrips</c>); the rivet
/// and the bolt are minted here, with the blank and the screw plate that make the bolt by hand.
/// </summary>
public class FastenerItemDefinitions : IExItemDefProvider {
  /// <summary>Metal in one rivet pile: the heading rod it is upset from (3.125 u), an eighth of a nail
  /// bundle's 25 u. Fractional: the pile of <see cref="RivetsPerPile"/> conserves iron exactly at this quantum.</summary>
  public const float RivetUnits = 3.125f;

  /// <summary>Rivets one pile, the item <c>iiex:rivet</c>, holds.</summary>
  public const int RivetsPerPile = 4;

  /// <summary>Rivet piles the anvil's smithing plan makes from one ingot: half its iron, the rest lost by hand.</summary>
  public const int RivetPilesPerIngot = 16;

  /// <summary>Heading rods one rivet pile is upset from.</summary>
  public const int HeadingRodsPerRivetPile = 1;

  /// <summary>The rivet's code, without a domain.</summary>
  public const string RivetCode = "rivet";

  /// <summary>The shaft key's code, without a domain.</summary>
  public const string ShaftKeyCode = "shaftkey";

  /// <summary>The code of the small square half, which keys a shaft joint as the shaft key does, without a domain.</summary>
  public const string KeyHalfCode = "smallsquarehalf";

  /// <summary>The items of <paramref name="domain"/> that key a shaft joint, the shaft key first.</summary>
  public static string[] KeyCodes(string domain) =>
    [$"{domain}:{ShaftKeyCode}", $"{domain}:{KeyHalfCode}"];

  /// <summary>Metal in one shaft key bundle, as the bolt's.</summary>
  public const float KeyUnits = 12.5f;

  /// <summary>The bolt's code, without a domain.</summary>
  public const string BoltCode = "bolt";

  /// <summary>The bolt blank's code, without a domain.</summary>
  public const string BoltBlankCode = "boltblank";

  /// <summary>The screw plate's code, without a domain; the metal variant follows.</summary>
  public const string ScrewPlateCode = "screwplate";

  /// <summary>Metal in one bolt or bolt blank bundle, as the shaft key's.</summary>
  public const float BoltUnits = 12.5f;

  /// <summary>Durability points of a screw plate, by metal.</summary>
  public static readonly IReadOnlyDictionary<string, int> ScrewPlateDurability =
    new Dictionary<string, int> {
      ["iron"] = 100,
      ["meteoriciron"] = 120,
      ["steel"] = 250,
    };

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Rivet(domain),
      Bolt(domain),
      BoltBlank(domain),
      HandToolStorage.Rackable(ScrewPlate(domain), 14),
      ShaftKey(domain),
    ];

  /// <summary>The bolt: a bundle of threaded bolts with their nuts, no metal variant.</summary>
  private static ExItemDef Bolt(string domain) =>
    Bundle(domain, BoltCode, "stock/bolt", "iiex:item/bolt")
      .TextureAll("game:block/metal/plate/iron")
      .Views(ItemViewKind.Pile);

  /// <summary>The shaft key: a bundle of gib-head keys that fix a shaft joint, no metal variant.</summary>
  private static ExItemDef ShaftKey(string domain) =>
    ExItemDef
      .Create(domain, ShaftKeyCode, "stock/shaftkey")
      .Shape("iiex:item/shaftkey")
      .Texture("metal", "game:block/metal/ingot/iron")
      .Views(ItemViewKind.Lump)
      .MaxStackSize(64)
      .MaterialDensity(7850)
      .Attribute("materialUnits", KeyUnits)
      .CreativeCommon("*");

  /// <summary>The bolt blank: a bundle of headed, unthreaded bolts, no metal variant.</summary>
  private static ExItemDef BoltBlank(string domain) =>
    Bundle(domain, BoltBlankCode, "stock/boltblank", "iiex:item/boltblank")
      .Texture("metal", "game:block/metal/plate/iron")
      .Class<Structures.Machines.FastenerBenches.ItemBenchStock>()
      .StorageFlags(257)
      .Views(ItemViewKind.Lump);

  private static ExItemDef Bundle(
    string domain,
    string code,
    string path,
    string shape
  ) =>
    ExItemDef
      .Create(domain, code, path)
      .Shape(shape)
      .MaxStackSize(64)
      .MaterialDensity(7850)
      .Attribute("materialUnits", BoltUnits)
      .CreativeCommon("*");

  /// <summary>The screw plate: held with blanks in the off hand, it threads one bolt per blank.</summary>
  private static ExItemDef ScrewPlate(string domain) {
    ExItemDef def = ExItemDef
      .Create(domain, ScrewPlateCode, "tools/screwplate")
      .Class<ItemScrewPlate>()
      .HeldTpUseAnimation("interactstatic")
      .Shape("iiex:item/screwplate")
      .Views(ItemViewKind.Lump)
      .VariantGroup("metal", [.. ScrewPlateDurability.Keys])
      .MaxStackSize(1)
      .MaterialDensity(7850)
      .Attribute("materialUnits", 100)
      .CreativeCommon("*");
    foreach ((string metal, int durability) in ScrewPlateDurability)
      def.TextureByType(
          $"*-{metal}",
          "metal",
          $"game:block/metal/ingot/{metal}"
        )
        .RootKeyByType("durabilityByType", $"*-{metal}", durability);
    return def;
  }

  /// <summary>The rivet: a pile of four, like vanilla's nails and strips a bundle. No metal variant; the heading rod
  /// that feeds the press has no metal axis either.</summary>
  private static ExItemDef Rivet(string domain) =>
    ExItemDef
      .Create(domain, RivetCode, "stock/rivet")
      .Shape("iiex:item/rivet")
      .TextureAll("game:block/metal/plate/iron")
      .Views(ItemViewKind.Pile)
      .MaxStackSize(128)
      .MaterialDensity(7850)
      .Attribute("materialUnits", RivetUnits)
      .CreativeCommon("*");
}
