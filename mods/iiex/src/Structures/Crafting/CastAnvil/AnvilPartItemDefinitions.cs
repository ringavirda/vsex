using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Crafting.CastAnvil;

/// <summary>The cast anvil's forged parts: the face plate in iron, meteoric iron and steel, and the wedge key
/// that holds it.</summary>
public class AnvilPartItemDefinitions : IExItemDefProvider {
  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [Face(domain), Key(domain)];

  private static ExItemDef Face(string domain) {
    ExItemDef def = ExItemDef
      .Create(domain, AnvilFace.FaceCode, $"stock/{AnvilFace.FaceCode}")
      .Shape($"{domain}:item/{AnvilFace.FaceCode}")
      .Class<ItemAnvilFace>()
      .Views(ItemViewKind.Lump, guiRotation: new Vec3d(149, 54, 0))
      .VariantGroup("metal", [.. AnvilFace.TierMetal.Keys])
      .MaxStackSize(StackRule.Metal(AnvilFace.FaceUnits))
      .StorageFlags(257)
      .MaterialDensity(7850)
      .Attribute("materialUnits", AnvilFace.FaceUnits)
      .Attribute("forgable", true)
      .CreativeCommon("*");
    foreach (string metal in AnvilFace.TierMetal.Keys) {
      def.RootKeyByType(
        "combustiblePropsByType",
        $"*-{metal}",
        new { meltingPoint = AnvilFace.MeltingPoint[metal] }
      );
      def.TextureByType(
        $"*-{metal}",
        "face",
        $"game:block/metal/anvil/{metal}"
      );
    }
    return def;
  }

  private static ExItemDef Key(string domain) =>
    ExItemDef
      .Create(domain, AnvilFace.KeyCode, $"stock/{AnvilFace.KeyCode}")
      .Shape($"{domain}:item/{AnvilFace.KeyCode}")
      .Views(ItemViewKind.Bar, guiRotation: new Vec3d(45, -30, 0))
      .Texture("key", "game:block/metal/anvil/iron")
      .MaxStackSize(StackRule.Metal(AnvilFace.KeyUnits))
      .StorageFlags(257)
      .MaterialDensity(7850)
      .Attribute("materialUnits", AnvilFace.KeyUnits)
      .CreativeCommon("*");
}
