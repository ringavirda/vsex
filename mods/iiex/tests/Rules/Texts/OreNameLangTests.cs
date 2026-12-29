using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The names the game prints for a seam: a propick reading, the ore map and a lump's parent material
/// are looked up as game-domain <c>ore-</c> and <c>rock-</c> keys.
/// </summary>
public class OreNameLangTests {
  private static readonly string[] Locales = ["en", "ru", "uk"];

  private static JObject Lang(string domain, string locale) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          domain == "game"
            ? Path.Combine(RepoPaths.Mod("iiex"), "assets", "game")
            : RepoPaths.Assets("iiex"),
          "lang",
          $"{locale}.json"
        )
      )
    );

  private static IEnumerable<JToken> Seams() =>
    Directory
      .GetFiles(
        Path.Combine(RepoPaths.Assets("iiex"), "worldgen", "seams"),
        "*.json"
      )
      .SelectMany(file => JArray.Parse(File.ReadAllText(file)));

  private static IEnumerable<string> LayerTypes(JToken seam) =>
    seam["attributes"]!["layers"]!
      .Select(layer => (string)layer["block"]!)
      .Select(block => block.Substring(block.LastIndexOf('-') + 1));

  // Worldgen codes name density readings; block types name node readings; a former code names the
  // readings an ore map saved under it.
  private static IEnumerable<string> SeamNames() {
    var names = new HashSet<string>(BulkOreBlockDefinitions.SeamTypes);
    foreach (JToken seam in Seams()) {
      names.Add((string)seam["code"]!);
      if ((string?)seam["attributes"]!["formerCode"] is { } former)
        names.Add(former);
      names.UnionWith(LayerTypes(seam));
    }
    return names;
  }

  // Fails when a seam's code is not its ore block's type: a mod that looks found ore blocks up by
  // type among the deposit codes leaves the seam out.
  [Fact]
  public void Every_seam_is_coded_as_its_ore_blocks_type() {
    var pairs = Seams()
      .Select(s => ((string)s["code"]!, string.Join(",", LayerTypes(s))))
      .OrderBy(p => p.Item1)
      .ToList();

    Assert.Equal(
      [("ironstone", "ironstone"), ("massivehematite", "massivehematite")],
      pairs
    );
  }

  [Fact]
  public void The_seam_name_scan_finds_the_codes_and_types_it_guards() {
    Assert.Contains("hematite-flat", SeamNames());
    Assert.Contains("ironstone", SeamNames());
    Assert.Contains("massivehematite", SeamNames());
  }

  // Fails when a seam's code or block type has no game-domain ore- key in a language.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Every_seam_code_and_block_type_has_an_ore_name(string locale) {
    JObject lang = Lang("game", locale);
    var missing = SeamNames()
      .Where(n => string.IsNullOrWhiteSpace((string?)lang[$"ore-{n}"]))
      .ToList();

    Assert.True(
      missing.Count == 0,
      $"{locale} lacks game-domain ore- key(s) for: {string.Join(", ", missing)}"
    );
  }

  // Fails when a lump's last code part has no game-domain rock- key, which prints as the raw key under Parent Material.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Every_lump_has_a_parent_material_name(string locale) {
    JObject lang = Lang("iiex", locale);
    var missing = new[]
    {
      BulkOreItemDefinitions.Ironstone,
      BulkOreItemDefinitions.Hematite,
    }
      .Select(BulkOreItemDefinitions.LumpCode)
      .Select(c => $"game:rock-{c.Substring(c.LastIndexOf('-') + 1)}")
      .Where(k => string.IsNullOrWhiteSpace((string?)lang[k]))
      .ToList();

    Assert.True(
      missing.Count == 0,
      $"{locale} lacks: {string.Join(", ", missing)}"
    );
  }
}
