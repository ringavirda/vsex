using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Materials;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Compat;

/// <summary>
/// The blast furnace's iron-ore feed test. Ore codes are data in
/// <c>assets/iiex/config/materialroles.json</c>, gated by <c>requiresMod</c> and <c>unlessMods</c>.
/// </summary>
public static class IronOreCompat {
  /// <summary>True if <paramref name="path"/> is a recognised crushed-iron-ore item path for the
  /// blast furnace feed, matched domain-blind.</summary>
  public static bool IsCrushedIronOre(string path) =>
    IsCrushedIronOre(new AssetLocation(path));

  /// <summary>True if <paramref name="code"/> is a recognised crushed-iron-ore item, matched on the whole code
  /// so an <c>iiex:</c> entry is found.</summary>
  public static bool IsCrushedIronOre(AssetLocation code) =>
    MaterialRoleRegistry.IsRole(Roles.IronOre, code);

  /// <summary>The crushed iron ore to name where one item stands for the ore: one the shipped roles take under
  /// the mods at hand.</summary>
  /// <param name="modPresent">Whether a mod id is loaded.</param>
  /// <returns>Vanilla's crushed iron without Industrial Story or Expanded Matter, else that mod's crushed
  /// hematite, Industrial Story's with both.</returns>
  internal static string NamedOre(System.Func<string, bool> modPresent) =>
    modPresent("industrialstory") ? "industrialstory:crushed-hematite"
    : modPresent("em") ? "em:crushed-ore-hematite"
    : FettleItemDefinitions.CrushedOre;
}
