using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Stack sizes by the vanilla analogue rule: a piece stacks to the power of two nearest the analogue's stack
/// times its metal units, divided by the piece's units, between 1 and 128.</summary>
public class StackRuleTests {
  private const string Domain = "iiex";
  private static readonly Assembly Mod =
    typeof(Recipes.Grid.Furnaces.FurnaceRecipeDefinitions).Assembly;

  private static readonly Lazy<List<(string Path, JObject Json)>> Defs = new(
    () =>
      [
        .. DefinitionGoldens
          .Collect(Domain, Mod)
          .Select(d => (Path: DefinitionGoldens.RelativePath(d), Def: d))
          .Where(d =>
            d.Path.Contains("/itemtypes/") || d.Path.Contains("/blocktypes/")
          )
          .Select(d => (d.Path, (JObject)d.Def.ToJson())),
      ]
  );

  private sealed record RuleFamily(string Pattern, int Stack, double Units);

  private sealed record FixedFamily(string Pattern, int Size);

  private static readonly RuleFamily[] RuleFamilies =
  [
    new(
      "^(cast|bored-|assembly-|bellyhelve-|bevelgear$|breastwheel|couplingbox$|feedscrew$|flywheel|gearblank|handwheel$|lathe-|drillpress-|linegearblank-|pinion$|shaper-|rollingmill-|shaped-|slidebar-|spurgear$|takeoff-|transmission-|turnedrod-|anvilface$|anvilkey$|brace|bushblank$|bush$|canalplate$|canalplateforged$|cylinderblank$|helve|trowelblade$|vice|headingrod$|merchant|smallsquare$|smallsquarehalf$|squarebar$|squarebarhalf$|gear$|hoop|pulley|spentthreaddie$|roll-|pipecap-cast$|pig$|metalchunk-|metallump-|metalbit-decarburizediron$|blisterchunk$)",
      16,
      100
    ),
    new("^(lever|link|pullhook|rackbar|crankhandle|linegear)$", 16, 100),
    new("^(platebar|nailplate|chain-iron)$", 8, 200),
    new("^(puddled-ironball|stock-bloom)$", 64, 100),
    new("^(bolt|boltblank|shaftkey|filebit|scraperbit)$", 32, 25),
    new("^rivet$", 32, 25),
  ];

  private static readonly FixedFamily[] FixedFamilies =
  [
    new("^(slag|powderedslag|tapcinder|millscale|puddlingfettle|burden)$", 128),
    new("^(greensandcore|drysandcore)-", 8),
    new("^belt$", 64),
    new("^cog$", 16),
    new("^bearing$", 4),
  ];

  private const string Lumps = "(-lump|^ore-ironstone)$";

  private static readonly Dictionary<string, string> Exempt = new() {
    ["caststock"] = "the siex ingot stock, left as built",
    ["cuttings"] = "scrap with no vanilla analogue; stays 64",
    ["slagbrick"] = "the size of the burned brick it stands for",
    ["riveted-tuyere"] = "the size of the cast tuyere it stands for",
    ["legvice"] = "stands for the vanilla anvil",
    ["shingleworkitem"] = "a work item stays 1",
    ["machinecutter"] = "tool",
    ["machinedrill"] = "tool",
    ["screwplate"] = "tool",
    ["threaddie"] = "tool",
    ["tool-paddle"] = "tool",
    ["tool-rabble"] = "tool",
    ["band"] = "rule debt: no drawing states its units",
    ["band-thin"] = "rule debt: no drawing states its units",
    ["largegear"] = "rule debt: no drawing states its units",
    ["shearblade"] = "rule debt: no drawing states its units",
    ["spentmachinecutter"] = "rule debt: no drawing states its units",
    ["spentmachinedrill"] = "rule debt: no drawing states its units",
    ["countermovement"] = "rule debt: no drawing states its units",
    ["strokecounter"] = "rule debt: no drawing states its units",
    ["castrailing-raking"] = "rule debt: no drawing states its units",
    ["pipecap-riveted"] = "rule debt: no drawing states its units",
    ["cupolahat"] = "rule debt: no drawing states its units",
    ["cupolahat-cone"] = "rule debt: no drawing states its units",
    ["shankladle-bowl"] = "rule debt: no drawing states its units",
  };

  private static readonly string[] RuleDebt =
  [
    "band",
    "band-thin",
    "largegear",
    "shearblade",
    "spentmachinecutter",
    "spentmachinedrill",
    "countermovement",
    "strokecounter",
    "castrailing-raking",
    "pipecap-riveted",
    "cupolahat",
    "cupolahat-cone",
    "shankladle-bowl",
  ];

  private static readonly (string Path, int Stack, double Units)[] BlockRows =
  [
    ("iiex/blocktypes/casting/mold.json", 8, 0),
    ("iiex/blocktypes/mpenergy/shaft.json", 16, 0),
    ("iiex/blocktypes/mpenergy/shaftpulley.json", 16, 0),
    ("iiex/blocktypes/mpenergy/shaftlinegear.json", 16, 0),
    ("iiex/blocktypes/mpenergy/bevel.json", 8, 0),
    ("iiex/blocktypes/structural/beam.json", 16, 1690),
    ("iiex/blocktypes/structural/bracket.json", 16, 857),
    ("iiex/blocktypes/structural/grating.json", 16, 780),
  ];

  private static IEnumerable<JObject> Items() =>
    Defs.Value.Where(d => d.Path.Contains("/itemtypes/")).Select(d => d.Json);

  private static string Code(JObject j) => (string)j["code"]!;

  private static int Stack(JObject j) => (int)(double)j["maxstacksize"]!;

  private static int[] StacksOf(JObject j) =>
    j["maxstacksizeByType"] is JObject byType
      ? [.. byType.Properties().Select(p => (int)(double)p.Value)]
      : [Stack(j)];

  private static bool Matches(string pattern, string code) =>
    Regex.IsMatch(code, pattern);

  // The nearest power of two to stack * analogueUnits / units in the log, from 1 to 128.
  private static int Nearest(int stack, double analogueUnits, double units) {
    double ratio = stack * analogueUnits / units;
    int best = 1;
    for (int size = 1; size <= 128; size *= 2)
      if (Math.Abs(Math.Log(size / ratio)) < Math.Abs(Math.Log(best / ratio)))
        best = size;
    return best;
  }

  private static IEnumerable<double> UnitsOf(JObject j) {
    JToken? attrs = j["attributes"];
    if (attrs?["materialUnits"] is JToken one)
      return [(double)one];
    if (attrs?["materialUnitsByType"] is JObject byType)
      return byType.Properties().Select(p => (double)p.Value);
    if (attrs?["metalUnits"] is JToken metal)
      return [(double)metal];
    return [];
  }

  private static bool HasUnits(JObject j) => UnitsOf(j).Any();

  private static RuleFamily? RuleFamilyOf(string code) =>
    Matches(Lumps, code)
      ? new RuleFamily(Lumps, 64, 30)
      : RuleFamilies.FirstOrDefault(f => Matches(f.Pattern, code));

  private static bool InFamily(string code) =>
    RuleFamilyOf(code) != null
    || FixedFamilies.Any(f => Matches(f.Pattern, code));

  // Fails when a piece with an analogue leaves its stack (a chain at 1, a slag at 64, a core at 4, a roll at 16).
  [Fact]
  public void Every_item_with_an_analogue_stacks_by_its_units() {
    List<string> wrong = [];
    foreach (JObject item in Items()) {
      string code = Code(item);
      if (
        Exempt.ContainsKey(code)
        || code.StartsWith("stock-") && code != "stock-bloom"
      )
        continue;
      FixedFamily? fixedFamily = FixedFamilies.FirstOrDefault(f =>
        Matches(f.Pattern, code)
      );
      if (fixedFamily != null) {
        if (Stack(item) != fixedFamily.Size)
          wrong.Add($"{code}: {Stack(item)}, wants {fixedFamily.Size}");
        continue;
      }
      RuleFamily? family = RuleFamilyOf(code);
      if (family == null)
        continue;
      int[] wanted =
      [
        .. UnitsOf(item).Select(u => Nearest(family.Stack, family.Units, u)),
      ];
      int[] stacks = StacksOf(item);
      if (
        wanted.Length == 0
        || stacks.Length != 1 && stacks.Length != wanted.Length
        || wanted
          .Zip(
            wanted.Length == stacks.Length
              ? stacks
              : [.. wanted.Select(_ => stacks[0])]
          )
          .Any(z => z.First != z.Second)
      )
        wrong.Add(
          $"{code}: {string.Join("/", stacks)}, wants {string.Join("/", wanted)}"
        );
    }

    Assert.True(wrong.Count == 0, string.Join("; ", wrong));
  }

  // Fails when a piece that names its metal units has no analogue family and no exemption.
  [Fact]
  public void Every_item_with_units_has_an_analogue_or_an_exemption() {
    string[] lost =
    [
      .. Items()
        .Where(i =>
          HasUnits(i)
          && !InFamily(Code(i))
          && !Exempt.ContainsKey(Code(i))
          && !Code(i).StartsWith("stock-")
        )
        .Select(Code),
    ];

    Assert.True(lost.Length == 0, string.Join(", ", lost));
  }

  // Fails when the riveted tuyere takes the stack its own iron gives, 2, and not the cast tuyere's.
  [Fact]
  public void The_riveted_tuyere_stacks_as_the_cast_one() =>
    Assert.Equal(
      Stack(Items().Single(i => Code(i) == "cast-tuyere")),
      Stack(Items().Single(i => Code(i) == "riveted-tuyere"))
    );

  // Fails when an exemption names no item, or a rule-debt piece gains units and so can follow the rule.
  [Fact]
  public void Exemptions_name_items_and_the_rule_debt_has_no_units() {
    Dictionary<string, JObject> byCode = Items()
      .GroupBy(Code)
      .ToDictionary(g => g.Key, g => g.First());

    Assert.Empty(Exempt.Keys.Where(c => !byCode.ContainsKey(c)));
    Assert.Empty(RuleDebt.Where(c => HasUnits(byCode[c])));
  }

  // Fails when a stock piece or pile leaves the bloom's rule (one back at 1, a pile at 128).
  [Fact]
  public void Stock_pieces_stack_to_the_rule() {
    JObject[] stock = [.. Items().Where(i => Code(i).StartsWith("stock-"))];

    Assert.NotEmpty(stock);
    foreach (JObject piece in stock) {
      int wanted = Nearest(64, 100, UnitsOf(piece).Single());
      Assert.True(
        Stack(piece) == wanted,
        $"{Code(piece)}: {Stack(piece)}, wants {wanted}"
      );
    }
  }

  // Fails when a block item with a vanilla analogue leaves the rule: the mold, the shafts, the bevel, the beams.
  [Fact]
  public void Block_items_with_an_analogue_stack_by_the_rule() {
    foreach (var (path, stack, units) in BlockRows) {
      JObject block = Defs.Value.Single(d => d.Path == path).Json;
      int wanted = units == 0 ? stack : Nearest(stack, 100, units);

      Assert.True(
        Stack(block) == wanted,
        $"{path}: {Stack(block)}, wants {wanted}"
      );
    }
  }

  // Fails when the rule rounds down instead of to the nearest, loses its floor of 1 or its cap of 128.
  [Fact]
  public void The_rule_rounds_to_the_nearest_size_within_bounds() {
    Assert.Equal(128, IronIndustryExpanded.Items.StackRule.Of(64, 100, 50));
    Assert.Equal(16, IronIndustryExpanded.Items.StackRule.Metal(120));
    Assert.Equal(4, IronIndustryExpanded.Items.StackRule.Metal(320));
    Assert.Equal(1, IronIndustryExpanded.Items.StackRule.Metal(2775));
    Assert.Equal(128, IronIndustryExpanded.Items.StackRule.Of(16, 100, 3.125));
  }
}
