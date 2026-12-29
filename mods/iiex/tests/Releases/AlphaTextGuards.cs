using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The text of the iiex alpha against the release census: no line a player of the shipped release can
/// read names a part the release withholds, and every link of a shipped handbook page leads to a page, name or
/// code the release ships.</summary>
public class AlphaTextGuards {
  private const string Domain = "iiex";

  private static readonly string[] Locales = ["en", "ru", "uk"];

  private static readonly Dictionary<string, string[]> Phrases = new() {
    ["en"] = ["this alpha", "later tier", "comes later"],
    ["ru"] = ["альф"],
    ["uk"] = ["альф"],
  };

  /// <summary>Lang keys that name a withheld part and are still in the shipped files, each with the reason no
  /// player of the release reads it. A key that no longer holds such a name is itself a finding.</summary>
  private static readonly (string Key, string Reason)[] Exempt =
  [
    (
      @"^iiex:beddingfloor-kiln-",
      "readout of a kiln bed, which the floor no longer starts: only a floor saved before holds one"
    ),
    (
      @"^game:ingameerror-iiex-beddingfloor-(boxkiln|takes-kiln|takes-flint|takes-kilnopen)$",
      "refusal worded for a kiln bed, which the floor no longer starts: only a floor saved before holds one"
    ),
    (
      @"^game:ingameerror-iiex-hoppertop-",
      "the top hopper is withheld: nothing places it"
    ),
    (
      @"^(boiler-info-|blockhelp-boiler-)",
      "the boiler and its safety valve are withheld: nothing places them"
    ),
    (
      @"^(fluidintake-info-|game:placefailure-iiex-fluidintake-)",
      "the fluid intake is withheld: nothing places it"
    ),
    (
      @"^exlib:processtext-machine-(boringmachine|planer)$",
      "the boring and planing machines are withheld: no machine shows the line"
    ),
    (
      @"^jobmachine-(boringmachine|planer)",
      "the boring and planing machines are withheld and no shipped job names them: no line shows them"
    ),
    (@"^blockhelp-rack-", "the storage rack is withheld: nothing places it"),
    (
      @"^blower-help-counter$",
      "shown only to a hand holding the stroke counter, which is withheld"
    ),
  ];

  private static readonly Regex OwnerKey = new(
    @"^(?:(?:game|exlib|iiex):)?(item|itemdesc|itemcount|block|blockdesc|blockhelp|diagramdesc)-(.+)$"
  );

  // The lang file's values, and each handbook page file's text under its PageKey.
  private static Dictionary<string, string> Lang(string locale) =>
    JObject
      .Parse(
        File.ReadAllText(
          Path.Combine(RepoPaths.Assets(Domain), "lang", $"{locale}.json")
        )
      )
      .Properties()
      .Select(p => (Key: p.Name, Value: (string?)p.Value ?? ""))
      .Concat(
        HandbookFiles
          .Texts(Domain, locale)
          .Select(p => (Key: PageKey(p.Key), p.Value))
      )
      .ToDictionary(p => p.Key, p => p.Value);

  private static string PageKey(string page) => "handbook/" + page;

  private static string Handbook =>
    Path.Combine(RepoPaths.Mod(Domain), "assets", Domain, "config", "handbook");

  private static string[] LaterPages =>
    [
      .. typeof(IiexReleases)
        .Assembly.GetCustomAttributes<ExReleasePagesAttribute>()
        .SelectMany(a => a.Names),
    ];

  /// <summary>The code a lang key of an item, block or diagram line belongs to, without the domain.</summary>
  internal static string? OwnerOf(string key) {
    Match m = OwnerKey.Match(key);
    if (!m.Success)
      return null;
    return m.Groups[1].Value == "diagramdesc"
      ? "diagram-" + m.Groups[2].Value
      : m.Groups[2].Value;
  }

  /// <summary>Whether <paramref name="code"/>, a code as a lang key spells it (a <c>*</c> for a variant group),
  /// is one the release withholds.</summary>
  internal static bool IsWithheld(string code, IEnumerable<string> later) =>
    later.Any(w => WildcardUtil.Match(w, code) || WildcardUtil.Match(code, w));

  /// <summary>The printed name of every withheld item and block in one locale, less any name that a shipped
  /// item or block name also contains.</summary>
  internal static string[] WithheldNames(
    Dictionary<string, string> lang,
    IEnumerable<string> later
  ) {
    List<(string Kind, string Code, string Name)> named =
    [
      .. lang.Select(p => (Key: p.Key, Name: p.Value))
        .Select(p => (Match: OwnerKey.Match(p.Key), p.Name))
        .Where(p =>
          p.Match.Success && p.Match.Groups[1].Value is "item" or "block"
        )
        .Select(p =>
          (p.Match.Groups[1].Value, p.Match.Groups[2].Value, p.Name)
        ),
    ];
    string[] shipped =
    [
      .. named.Where(n => !IsWithheld(n.Code, later)).Select(n => n.Name),
    ];
    return
    [
      .. named
        .Where(n => IsWithheld(n.Code, later))
        .Select(n => n.Name.Trim())
        .Where(n =>
          n.Length > 3
          && !shipped.Any(s =>
            s.Contains(n, StringComparison.OrdinalIgnoreCase)
          )
        )
        .Distinct(),
    ];
  }

  private static Regex Whole(string phrase) =>
    new(
      @"(?<![\p{L}\p{N}])" + Regex.Escape(phrase) + @"(?![\p{L}\p{N}])",
      RegexOptions.IgnoreCase
    );

  // The text keys of the handbook pages the release withholds, which no player opens.
  private static HashSet<string> WithheldPageKeys() {
    HashSet<string> keys = [];
    foreach (string page in LaterPages) {
      JObject descriptor = JObject.Parse(
        File.ReadAllText(Path.Combine(Handbook, page + ".json"))
      );
      keys.Add(((string?)descriptor["title"] ?? "").Split(':')[^1]);
      keys.Add(PageKey(page));
    }
    return keys;
  }

  /// <summary>The findings of one locale: <c>locale/key: phrase</c> for every shipped line that names a
  /// withheld part or carries a release phrase, with the exemptions it used in <paramref name="used"/>.</summary>
  internal static List<string> Findings(
    string locale,
    Dictionary<string, string> lang,
    IReadOnlyList<string> later,
    ISet<string> withheldKeys,
    HashSet<string> used
  ) {
    var found = new List<string>();
    string[] withheld = WithheldNames(lang, later);
    string[] names = [.. withheld.Concat(Phrases[locale])];
    Regex[] words =
    [
      .. withheld.Select(Whole),
      .. Phrases[locale]
        .Select(p => new Regex(Regex.Escape(p), RegexOptions.IgnoreCase)),
    ];
    foreach ((string key, string text) in lang) {
      string? owner = OwnerOf(key);
      if (owner != null && IsWithheld(owner, later))
        continue;
      string bare = key.Split(':')[^1];
      if (withheldKeys.Contains(bare))
        continue;
      string[] hit = [.. names.Where((_, i) => words[i].IsMatch(text))];
      if (hit.Length == 0)
        continue;
      int exempt = Array.FindIndex(Exempt, e => Regex.IsMatch(key, e.Key));
      if (exempt >= 0) {
        used.Add(Exempt[exempt].Key);
        continue;
      }
      found.Add($"{locale}/{key}: {string.Join(", ", hit)}");
    }
    return found;
  }

  // Fails when a shipped line, in any locale, names a withheld part or says the release holds things back,
  // or when an exemption no longer exempts a line.
  [Fact]
  public void No_shipped_text_names_a_withheld_part() {
    IReadOnlyList<string> later = IiexReleases.LaterCodes;
    HashSet<string> withheldKeys = WithheldPageKeys();
    HashSet<string> used = [];
    List<string> found = [];
    foreach (string locale in Locales)
      found.AddRange(Findings(locale, Lang(locale), later, withheldKeys, used));
    found.AddRange(
      Exempt
        .Where(e => !used.Contains(e.Key))
        .Select(e => $"exemption {e.Key} exempts no line")
    );
    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // Fails when the census leaves the name of a withheld block out of a locale.
  [Fact]
  public void The_census_holds_the_withheld_names_of_every_locale() {
    foreach (string locale in Locales) {
      Dictionary<string, string> lang = Lang(locale);
      Assert.Contains(
        lang["block-boilercornish-n"],
        WithheldNames(lang, IiexReleases.LaterCodes)
      );
    }
  }

  // The handbook pages that ship: page code, title key and text key.
  private static IEnumerable<(
    string Page,
    string Code,
    string Title,
    string Text
  )> ShippedPages() {
    foreach (string file in Directory.GetFiles(Handbook, "*.json")) {
      string page = Path.GetFileNameWithoutExtension(file);
      if (LaterPages.Contains(page))
        continue;
      JObject d = JObject.Parse(File.ReadAllText(file));
      yield return (
        page,
        (string?)d["pageCode"] ?? "",
        ((string?)d["title"] ?? "").Split(':')[^1],
        PageKey(page)
      );
    }
  }

  /// <summary>The targets of the links in <paramref name="text"/>: <c>handbooksearch://</c> terms and
  /// <c>handbook://</c> page and item codes, lowercased.</summary>
  internal static IEnumerable<(string Scheme, string Target)> Links(
    string text
  ) =>
    Regex
      .Matches(text, @"(handbooksearch|handbook)://([^""'\s<>)]+)")
      .Select(m => (m.Groups[1].Value, m.Groups[2].Value.ToLowerInvariant()));

  /// <summary>The links of <paramref name="text"/> that lead nowhere in the shipped release.</summary>
  /// <param name="text">A handbook page's text in one locale.</param>
  /// <param name="shipped">The printed names and page titles of what ships, in that locale.</param>
  /// <param name="pages">The page codes that ship.</param>
  internal static IEnumerable<string> Dead(
    string text,
    IReadOnlyList<string> shipped,
    IReadOnlySet<string> pages
  ) {
    foreach ((string scheme, string target) in Links(text))
      if (scheme == "handbooksearch") {
        if (
          !shipped.Any(s =>
            s.Contains(target, StringComparison.OrdinalIgnoreCase)
          )
        )
          yield return "search " + target;
      } else if (
          !Regex.IsMatch(target, "^(item|block)-") && !pages.Contains(target)
        )
        yield return "page " + target;
  }

  // Fails when a shipped handbook page, in any locale, searches for a word that no shipped item, block or page
  // title carries, or links a handbook page that is withheld or does not exist.
  [Fact]
  public void Shipped_handbook_links_lead_to_shipped_pages_and_names() {
    IReadOnlyList<string> later = IiexReleases.LaterCodes;
    var pages = ShippedPages().ToList();
    HashSet<string> codes = [.. pages.Select(p => p.Code)];
    List<string> found = [];
    foreach (string locale in Locales) {
      Dictionary<string, string> lang = Lang(locale);
      string[] shipped =
      [
        .. lang.Where(p => OwnerKey.IsMatch(p.Key))
          .Where(p =>
            OwnerKey.Match(p.Key).Groups[1].Value is "item" or "block"
            && !IsWithheld(OwnerOf(p.Key)!, later)
          )
          .Select(p => p.Value),
        .. pages.Select(p => lang.GetValueOrDefault(p.Title) ?? ""),
      ];
      foreach ((string page, _, _, string key) in pages)
        found.AddRange(
          Dead(
              lang.GetValueOrDefault(key)
                ?? lang.GetValueOrDefault(Domain + ":" + key)
                ?? "",
              shipped,
              codes
            )
            .Select(d => $"{locale}/{page}: {d}")
        );
    }
    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // Fails when Dead lets a search word through that no shipped name carries, or a page code that does not ship.
  [Fact]
  public void A_dead_link_is_found() {
    string[] dead =
    [
      .. Dead(
        "<a href=\"handbooksearch://boiler\">x</a> handbooksearch://lathe handbook://iiex-boilers handbook://iiex-lathe handbook://item-iiex-bolt",
        ["Engine Lathe", "Bolt"],
        new HashSet<string> { "iiex-lathe" }
      ),
    ];
    Assert.Equal(["search boiler", "page iiex-boilers"], dead);
  }
}
