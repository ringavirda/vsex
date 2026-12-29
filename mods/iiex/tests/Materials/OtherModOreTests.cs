using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Materials;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The ores of other mods the shipped material roles name, under the codes those mods give their
/// items.</summary>
public class OtherModOreTests {
  [Theory]
  [InlineData("industrialstory", "industrialstory:crushed-hematite")]
  [InlineData("industrialstory", "industrialstory:crushed-magnetite")]
  [InlineData("industrialstory", "industrialstory:roasted-crushed-iron")]
  [InlineData("em", "em:crushed-ore-hematite")]
  [InlineData("em", "em:crushed-ore-limonite")]
  [InlineData("em", "em:crushed-ore-magnetite")]
  public void The_shipped_roles_name_the_ore_by_its_mods_own_code(
    string mod,
    string code
  ) {
    JObject shipped = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "config", "materialroles.json")
      )
    );
    Assert.Contains(
      shipped["materials"]!,
      row =>
        (string?)row["role"] == Roles.IronOre
        && (string?)row["requiresMod"] == mod
        && (string?)row["code"] is { } named
        && new AssetLocation(named).Equals(new AssetLocation(code))
    );
  }
}
