using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Which of iiex's three creative tabs each shown def lands in.</summary>
public class IiexCreativeTabTests {
  private static readonly string[] Tabs =
  [
    "iiex",
    "iiex-parts",
    "iiex-patterns",
  ];

  private static readonly Assembly Mod = typeof(IiexCreativeTabs).Assembly;

  private static readonly IReadOnlyList<IExDef> Defs =
    DefinitionGoldens.Collect("iiex", Mod);

  private static string[] TabsOf(IExDef def) =>
    def.ToJson() is JObject json
    && json["creativeinventory"] is JObject inventory
      ? Tabs.Where(t => inventory.ContainsKey(t)).ToArray()
      : [];

  private static string CodeOf(IExDef def) =>
    def switch {
      ExItemDef item => item.Code,
      ExBlockDef block => block.Code,
      _ => "",
    };

  private static string[] TabsOfCode<T>(string code)
    where T : IExDef => TabsOf(Defs.OfType<T>().Single(d => CodeOf(d) == code));

  // Fails when a brick made in place, by hoops, bands or casing iron on a laid brick, is shown in a tab (mutation:
  // CreativeCommon("*-face-*-n") on the hooped brick).
  [Fact]
  public void Bricks_made_in_place_are_not_shown() {
    string[] shown =
    [
      .. Defs.OfType<ExBlockDef>()
        .Where(d =>
          CodeOf(d) is "hoopedbrick" or "bandedbrick"
          || (string?)d.ToJson()["class"] == "iiex.BlockStackFoot"
        )
        .SelectMany(d =>
          d.ToJson()["creativeinventory"]?["iiex"] ?? new JArray()
        )
        .Select(t => (string)t!)
        .Distinct()
        .Order(),
    ];

    Assert.Equal(["*-cornerleft-*-n", "*-cornerright-*-n"], shown);
  }

  [Fact]
  public void Shown_defs_sit_in_exactly_one_iiex_tab() {
    var wrong = Defs.Where(d => d is ExItemDef or ExBlockDef)
      .Select(d => (Code: CodeOf(d), Tabs: TabsOf(d)))
      .Where(x => x.Tabs.Length > 1)
      .Select(x => x.Code + " in " + string.Join("+", x.Tabs))
      .ToList();
    Assert.Empty(wrong);
    Assert.Contains(Defs, d => TabsOf(d).Contains("iiex-parts"));
    Assert.Contains(Defs, d => TabsOf(d).Contains("iiex-patterns"));
  }

  [Theory]
  [InlineData("pattern", "iiex-patterns")]
  [InlineData("patternboard", "iiex-patterns")]
  [InlineData("diagram", "iiex-patterns")]
  [InlineData("corebox-castpipebend", "iiex-patterns")]
  [InlineData("greensandcore-castpipebend", "iiex-patterns")]
  [InlineData("drysandcore-castcolumnround", "iiex-patterns")]
  [InlineData("cast-lathe-saddle", "iiex-parts")]
  [InlineData("castpipe-bend", "iiex-parts")]
  [InlineData("bearing", "iiex-parts")]
  [InlineData("bolt", "iiex-parts")]
  [InlineData("shaftkey", "iiex-parts")]
  [InlineData("file", "iiex")]
  [InlineData("calipers", "iiex")]
  public void An_item_of_each_kind_lands_in_its_tab(string code, string tab) =>
    Assert.Equal([tab], TabsOfCode<ExItemDef>(code));

  [Fact]
  public void Machine_blocks_stay_in_the_domain_tab() =>
    Assert.Equal(["iiex"], TabsOfCode<ExBlockDef>("castanvil"));

  [Fact]
  public void Hidden_defs_stay_hidden() =>
    Assert.Empty(TabsOfCode<ExItemDef>("shingleworkitem"));

  // Fails when a def with a brick or wood variant group has a member with no code in a creative tab it is in (a
  // bedding floor filtered to the cream brick again).
  [Fact]
  public void A_brick_or_wood_def_lists_every_member_in_each_tab_it_is_in() {
    var missing = new List<string>();
    foreach (ExBlockDef def in Defs.OfType<ExBlockDef>()) {
      JObject json = def.ToJson();
      if (json["creativeinventory"] is not JObject inventory)
        continue;
      string? group = (json["variantgroups"] as JArray)
        ?.Select(g => (string?)g["code"])
        .FirstOrDefault(c => c is "brick" or "wood");
      if (group == null)
        continue;
      var blocks = DefinitionCodes.Expand(def).ToList();
      foreach (var (tab, patterns) in inventory) {
        string[] listed = [.. patterns!.Select(p => (string)p!)];
        foreach (
          string member in blocks
            .Select(b => b.Variants.First(v => v.Key == group).Value)
            .Distinct()
        )
          if (
            !blocks.Any(b =>
              b.Variants.Any(v => v.Key == group && v.Value == member)
              && listed.Any(p => WildcardUtil.Match(p, b.Code.Split(':')[^1]))
            )
          )
            missing.Add($"{def.Code} {group} {member} not in tab {tab}");
      }
    }
    Assert.Empty(missing);
  }
}
