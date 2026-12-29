using System.Collections.Generic;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Items.Tools;

/// <summary>The trowel, the hand tool construction stages and bench masonry steps are paid with, and its smithed
/// blade. The blade's code never starts with the tool's, so the step pattern <c>iiex:trowel-*</c> matches only the
/// tool.</summary>
public class ConstructionToolItemDefinitions : IExItemDefProvider {
  /// <summary>The trowel's code, without a domain; the metal variant follows.</summary>
  public const string TrowelCode = "trowel";

  /// <summary>The trowel's blade with its tang, without a domain.</summary>
  public const string BladeCode = "trowelblade";

  /// <summary>Uses a trowel survives, by metal; each finished step or stage swing costs one.</summary>
  public static readonly IReadOnlyDictionary<string, int> TrowelDurability =
    new Dictionary<string, int> { ["iron"] = 200 };

  /// <summary>The point of the trowel's shape the hand closes on, in voxels: the underside of its handle, raised
  /// above the blade on the crank.</summary>
  public static readonly Vec3d TrowelGrip = new(1.8, 2.26, 8);

  /// <summary>Each head's code to its material units (100 per ingot).</summary>
  public static readonly IReadOnlyDictionary<string, int> Units =
    new Dictionary<string, int> { [BladeCode] = 10 };

  public static IEnumerable<ExItemDef> Definitions(string domain) {
    List<ExItemDef> defs =
    [
      HandToolStorage.Rackable(
        Tool(
            domain,
            TrowelCode,
            "+x",
            TrowelDurability,
            new Vec3d(-133, 16, 61),
            TrowelGrip
          )
          .Class<ItemTrowel>(),
        13.8,
        0.45
      ),
    ];
    foreach ((string code, int units) in Units)
      defs.Add(
        ExItemDef
          .Create(domain, code, $"stock/{code}")
          .Shape($"{domain}:item/{code}")
          .Views(ItemViewKind.Lump)
          .MaxStackSize(StackRule.Metal(units))
          .MaterialDensity(7850)
          .Texture("iron", "game:block/metal/ingot/iron")
          .Attribute("materialUnits", units)
          .CreativeCommon("*")
      );
    return defs;
  }

  /// <summary>A handled tool: the drawn head in the metal and the handle in wood, with no tier and no item class,
  /// worn a point a finished step. <paramref name="guiRotation"/> turns its slot view to the knife's: handle
  /// down-left, blade up-right. <paramref name="grip"/> is the point of the handle the hand closes on.</summary>
  private static ExItemDef Tool(
    string domain,
    string code,
    string tip,
    IReadOnlyDictionary<string, int> durability,
    Vec3d guiRotation,
    Vec3d grip
  ) {
    ExItemDef def = ExItemDef
      .Create(domain, code, $"tools/{code}")
      .Shape($"{domain}:item/{code}")
      .Views(ItemViewKind.Lump, tip: tip, guiRotation: guiRotation)
      .HandGrip(grip)
      .VariantGroup("metal", [.. durability.Keys])
      .MaxStackSize(1)
      .StorageFlags(257)
      .MaterialDensity(7850)
      .CreativeCommon("*");
    foreach ((string metal, int life) in durability)
      def.TextureByType(
          $"*-{metal}",
          "metal",
          $"game:block/metal/ingot/{metal}"
        )
        .TextureByType($"*-{metal}", "wood", "game:item/tool/handle")
        .RootKeyByType("durabilityByType", $"*-{metal}", life);
    return def;
  }
}
