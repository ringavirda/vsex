using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Fasteners;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Each construction stage of an iiex machine pays for exactly the bolts, bearings, bushes, rivets, rods and
/// castings its drawing adds. The kinds are named by <c>drawn-parts.json</c>; the stage 1 bill is the grid recipe. The
/// file's <c>placed</c> machines are set down finished in one unpaid stage and are not billed; its <c>settled</c> stages
/// pay a ruled figure of a kind the drawing does not count, compared with that figure.</summary>
public class StageBillGuards {
  private const string Blocktypes = "iiex/blocktypes/";
  private const int RivetsPerPile = IronIndustryExpanded
    .Items
    .Fasteners
    .FastenerItemDefinitions
    .RivetsPerPile;

  internal sealed record StageBill(
    int Stage,
    IReadOnlyDictionary<string, int> Drawn,
    IReadOnlyDictionary<string, int> Paid,
    IReadOnlySet<string>? Listed = null
  );

  private sealed class Lexicon {
    public Dictionary<string, string> Kinds { get; set; } = [];
    public string[] Through { get; set; } = [];
    public Dictionary<string, string> Paid { get; set; } = [];
    public Dictionary<string, Dictionary<string, int>> Carries { get; set; } =
    [];
    public Dictionary<
      string,
      Dictionary<string, string>
    > Machines { get; set; } = [];
    public string[] Placed { get; set; } = [];
    public Dictionary<
      string,
      Dictionary<int, Dictionary<string, int>>
    > Settled { get; set; } = [];
  }

  private static readonly Lazy<Lexicon> Words = new(() =>
    JsonConvert.DeserializeObject<Lexicon>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Mod("iiex"),
          "tests",
          "Rules",
          "Lists",
          "drawn-parts.json"
        )
      )
    )!
  );

  internal static readonly Lazy<IExDef[]> Defs = new(() =>
    DefinitionGoldens
      .CollectOwned("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
      .ToArray()
  );

  internal static JToken? Constructable(JToken blocktype) =>
    blocktype["entityBehaviors"]
      ?.FirstOrDefault(b => (string?)b["name"] == "ExRightClickConstructable")
      ?["properties"];

  internal static string Key(IExDef def) {
    string path = DefinitionGoldens.RelativePath(def);
    return path[Blocktypes.Length..^".json".Length];
  }

  public static IEnumerable<object[]> Machines() =>
    Defs
      .Value.Where(d =>
        DefinitionGoldens.RelativePath(d).StartsWith(Blocktypes)
        && Constructable(d.ToJson()) != null
        && !Words.Value.Placed.Contains(Key(d))
      )
      .Select(d => new object[] { Key(d) })
      .OrderBy(r => (string)r[0], StringComparer.Ordinal);

  /// <summary>The stage bills of <paramref name="machine"/> from its registered blocktype, its shape and its grid
  /// recipe.</summary>
  /// <param name="machine">The blocktype's golden path below <c>blocktypes/</c>, without the extension.</param>
  /// <returns>One bill per stage, in order; the first stage has one bill per grid recipe that makes the block.</returns>
  internal static List<StageBill> Bills(string machine) {
    Lexicon words = Words.Value;
    IExDef def = Defs.Value.Single(d =>
      DefinitionGoldens.RelativePath(d) == Blocktypes + machine + ".json"
    );
    JToken blocktype = DefinitionLayouts.Resolved((JObject)def.ToJson());
    JArray stages = (JArray)Constructable(blocktype)!["stages"]!;
    Dictionary<string, Regex> kinds = words
      .Kinds.Concat(
        words.Machines.GetValueOrDefault(MirrorTwins.Of(machine))
          ?? new Dictionary<string, string>()
      )
      .GroupBy(k => k.Key)
      .ToDictionary(g => g.Key, g => new Regex(g.Last().Value));
    JToken[] elements = Elements(blocktype);

    var bills = new List<StageBill>();
    for (int i = 0; i < stages.Count; i++) {
      var drawn = new Dictionary<string, int>();
      var listed =
        stages[i]["addElements"]?.Select(p => (string)p!).ToHashSet() ?? [];
      foreach (string path in listed)
        if (Find(elements, path) is JToken root)
          Count(root, kinds, kinds.Keys.ToHashSet(), words.Through, drawn);
      foreach (string group in Parents(listed))
        if (Find(elements, group) is JToken parent)
          foreach (string kind in words.Through.Where(kinds.ContainsKey))
            if (kinds[kind].IsMatch((string)parent["name"]!))
              drawn[kind] = drawn.GetValueOrDefault(kind) + 1;

      var counted = new HashSet<string>();
      if (
        words
          .Settled.GetValueOrDefault(MirrorTwins.Of(machine))
          ?.GetValueOrDefault(i + 1) is { } figures
      )
        foreach ((string kind, int figure) in figures) {
          drawn[kind] = figure;
          counted.Add(kind);
        }

      bool castable = i > 0;
      var keep = kinds.Keys.Where(k => k != "cast" || castable).ToHashSet();
      foreach (
        List<(string Code, int Quantity)> pays in i == 0
          ? Grid(blocktype)
          : [Requires(stages[i]).ToList()]
      ) {
        var paid = new Dictionary<string, int>();
        foreach ((string code, int quantity) in pays)
          Pay(words, code, quantity, paid);
        bills.Add(
          new StageBill(
            i + 1,
            drawn.Where(p => keep.Contains(p.Key)).ToDictionary(),
            paid.Where(p => keep.Contains(p.Key)).ToDictionary(),
            counted
          )
        );
      }
    }
    return bills;
  }

  /// <summary>The ancestors of the listed paths that are not listed themselves.</summary>
  internal static IEnumerable<string> Parents(HashSet<string> listed) =>
    listed
      .SelectMany(p => {
        string[] parts = p.Split('/');
        return Enumerable
          .Range(1, parts.Length - 1)
          .Select(n => string.Join('/', parts.Take(n)));
      })
      .Where(g => !listed.Contains(g))
      .Distinct();

  internal static IEnumerable<(string Code, int Quantity)> Requires(
    JToken stage
  ) =>
    (stage["requireStacks"] ?? new JArray()).Select(s =>
      ((string)s["code"]!, (int?)s["quantity"] ?? 1)
    );

  /// <summary>The ingredients of each grid recipe whose output is one of the blocktype's variant codes; a
  /// <c>{group}</c> in the output matches any state of that group.</summary>
  /// <remarks>A mirrored hand, which no recipe makes, takes the recipes of its drawn hand.</remarks>
  /// <returns>One list per recipe; a single empty list when none makes the block.</returns>
  internal static List<List<(string Code, int Quantity)>> Grid(JToken blocktype) {
    var codes = new List<string> { "iiex:" + (string)blocktype["code"]! };
    foreach (JToken group in blocktype["variantgroups"] ?? new JArray())
      codes = codes
        .SelectMany(c => group["states"]!.Select(s => $"{c}-{(string)s!}"))
        .ToList();
    JToken? hand = blocktype["behaviors"]
      ?.FirstOrDefault(b => (string?)b["name"] == "ExSideChoice")
      ?["properties"];
    if (hand != null)
      codes =
      [
        .. codes.Select(c =>
          c.Replace("-" + (string)hand["mirror"]!, "-" + (string)hand["drawn"]!)
        ),
      ];
    var found = new List<List<(string Code, int Quantity)>>();
    foreach (IExDef def in Defs.Value)
      if (DefinitionGoldens.RelativePath(def).StartsWith("iiex/recipes/grid/")) {
        JToken json = def.ToJson();
        foreach (JToken recipe in json is JArray list ? list : [json]) {
          var output = new Regex(
            "^"
              + Regex.Replace(
                Regex.Escape((string?)recipe["output"]?["code"] ?? ""),
                @"\\\{\w+\}",
                "[^-]+"
              )
              + "$"
          );
          if (codes.Any(output.IsMatch))
            found.Add(
              recipe["ingredients"]!
                .Values()
                .Select(i => ((string)i["code"]!, (int?)i["quantity"] ?? 1))
                .ToList()
            );
        }
      }
    return found.Count > 0
      ? found
      :
      [
        [],
      ];
  }

  private static void Pay(
    Lexicon words,
    string code,
    int quantity,
    Dictionary<string, int> paid
  ) {
    foreach (
      (string kind, int each) in words.Carries.GetValueOrDefault(code) ?? new()
    )
      paid[kind] = paid.GetValueOrDefault(kind) + each * quantity;
    foreach ((string kind, string pattern) in words.Paid)
      if (Regex.IsMatch(code, pattern)) {
        paid[kind] = paid.GetValueOrDefault(kind) + quantity;
        return;
      }
  }

  internal static JToken[] Elements(JToken blocktype) {
    JToken? shape = blocktype["shapebytype"] is JObject byType
      ? byType.Properties().First().Value
      : blocktype["shape"];
    string[] reference = ((string)shape!["base"]!).Split(':');
    string file = Path.Combine(
      RepoPaths.Mod(reference[0]),
      "assets",
      reference[0],
      "shapes",
      reference[1] + ".json"
    );
    JToken[] top = JObject.Parse(File.ReadAllText(file))["elements"]!.ToArray();
    return top.SelectMany(e =>
        (string?)e["name"] == "Root" && e["children"] is JArray kids
          ? kids.ToArray()
          : [e]
      )
      .ToArray();
  }

  internal static JToken? Find(IEnumerable<JToken> level, string path) {
    JToken? node = null;
    foreach (string name in path.Split('/')) {
      node = level.FirstOrDefault(e => (string?)e["name"] == name);
      if (node == null)
        return null;
      level = node["children"] ?? new JArray();
    }
    return node;
  }

  /// <summary>Counts <paramref name="element"/> and its children into <paramref name="drawn"/>, one kind to an
  /// element, the first of <paramref name="kinds"/> whose regex matches its name. A part of a kind outside
  /// <paramref name="through"/> hides the other kinds below it, so a bearing's bush is not a second part.</summary>
  private static void Count(
    JToken element,
    Dictionary<string, Regex> kinds,
    HashSet<string> active,
    string[] through,
    Dictionary<string, int> drawn
  ) {
    string name = (string)element["name"]!;
    HashSet<string> below = active;
    foreach (string kind in active)
      if (kinds[kind].IsMatch(name)) {
        drawn[kind] = drawn.GetValueOrDefault(kind) + 1;
        if (!through.Contains(kind))
          below = active.Where(through.Contains).ToHashSet();
        break;
      }
    foreach (JToken child in element["children"] ?? new JArray())
      Count(child, kinds, below, through, drawn);
  }

  private static int Needed(string kind, int drawn) =>
    kind switch {
      "bolt" => BoltBundles.Of(drawn),
      "rivet" => (drawn + RivetsPerPile - 1) / RivetsPerPile,
      _ => drawn,
    };

  /// <summary>The stages whose bill is not what the drawing adds.</summary>
  /// <param name="machine">The name the lines carry.</param>
  /// <param name="bills">What each stage draws, as part counts, and pays, in stack items: bolts in bundles, rivets in
  /// piles of 4. A kind a bill lists carries its settled stack items and is compared as they are.</param>
  /// <returns>One line per kind that differs, naming machine, stage, kind, drawn and paid; empty when every stage
  /// pays what it draws.</returns>
  internal static List<string> Findings(
    string machine,
    IEnumerable<StageBill> bills
  ) {
    var found = new List<string>();
    foreach (StageBill bill in bills)
      foreach (string kind in bill.Drawn.Keys.Union(bill.Paid.Keys).Order()) {
        int drawn = bill.Drawn.GetValueOrDefault(kind);
        int paid = bill.Paid.GetValueOrDefault(kind);
        int needed =
          bill.Listed?.Contains(kind) == true ? drawn : Needed(kind, drawn);
        if (needed != paid)
          found.Add(
            $"{machine} stage {bill.Stage} {kind}: drawn {drawn} (pays {needed}), paid {paid}"
          );
      }
    return found;
  }

  [Theory]
  [MemberData(nameof(Machines))]
  public void Every_stage_pays_what_it_draws(string machine) {
    List<string> found = Findings(machine, Bills(machine));
    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // Fails when Findings compares bolts as a count instead of as bundles of eight, or lets a short bill pass.
  [Fact]
  public void Nine_bolts_need_two_bundles() {
    StageBill Staged(int bundles) =>
      new(
        2,
        new Dictionary<string, int> { ["bolt"] = 9 },
        new Dictionary<string, int> { ["bolt"] = bundles }
      );

    Assert.Equal(
      ["probe stage 2 bolt: drawn 9 (pays 2), paid 1"],
      Findings("probe", [Staged(1)])
    );
    Assert.Empty(Findings("probe", [Staged(2)]));
  }

  // Fails when a placed machine gains a payment, a second stage or a grid recipe and stays unbilled.
  [Fact]
  public void Placed_machines_are_one_unpaid_stage() {
    IReadOnlyList<string> placed = Premise.NotEmpty(
      Words.Value.Placed,
      "placed machines"
    );

    foreach (string machine in placed) {
      JToken blocktype = Defs
        .Value.Single(d =>
          DefinitionGoldens.RelativePath(d) == Blocktypes + machine + ".json"
        )
        .ToJson();
      JArray stages = (JArray)Constructable(blocktype)!["stages"]!;

      Assert.Single(stages);
      Assert.Empty(Requires(stages[0]));
      Assert.Empty(Assert.Single(Grid(blocktype)));
    }
  }

  // Fails when Bills ignores a settled figure and counts what the drawing shows, or a settled entry names no stage.
  [Fact]
  public void A_settled_stage_is_compared_with_its_ruled_figure() {
    var settled = Premise.NotEmpty(Words.Value.Settled, "settled stages");

    foreach (var (machine, stages) in settled)
      foreach (var (stage, figures) in stages) {
        StageBill bill = Bills(machine).Single(b => b.Stage == stage);

        foreach ((string kind, int figure) in figures) {
          Assert.Equal(figure, bill.Drawn[kind]);
          Assert.Contains(kind, bill.Listed!);
        }
      }
  }
}
