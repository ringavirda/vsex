using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The ru and uk help values and the en held-item help values read as the help rule's text rows.</summary>
public class HelpLangFormTests {
  private static readonly Dictionary<string, string[]> KeyStems = new() {
    ["ru"] = ["щёлк", "щелк", "клик", "удерж", "присе", "отпуст", "ПКМ", "ЛКМ"],
    ["uk"] = ["клац", "клік", "утрим", "присі", "відпуст", "ПКМ", "ЛКМ"],
  };

  private static readonly Dictionary<string, string[]> OrWords = new() {
    ["ru"] = [" или "],
    ["uk"] = [" або ", " чи "],
  };

  private static readonly Dictionary<string, string[]> ConditionWords = new() {
    ["ru"] = [" когда ", " пока ", " если "],
    ["uk"] = [" коли ", " поки ", " якщо "],
  };

  private static readonly Regex ClosingParenthesis = new(@" \([^()]*\)$");
  private static readonly Regex Bracket = new(@"[()\[\]{}]");
  private static readonly Regex Tags = new("<[^>]*>");

  private static readonly string[] Domains = ["iiex", "exlib"];

  private static readonly Dictionary<string, string> Known = [];

  private static readonly Dictionary<string, string> KnownEn = new() {
    ["iiex:en:iiex:chargingbox-help-fill:HT8"] =
      "HT8; emptied by F3 casting plant furnaces",
    ["iiex:en:iiex:screwplate-help-thread:HT8"] = "HT8; emptied by F1 stations",
    ["iiex:en:hearth-help-take:HT3"] =
      "HT3; emptied by F3 casting plant furnaces",
    ["iiex:en:iiex:lathe-help-diagram:HT8"] =
      "HT8; emptied by F7 machine tools",
  };

  private static bool IsHelpKey(string key) =>
    !key.StartsWith("command-")
    && (
      key.StartsWith("blockhelp-")
      || key.StartsWith("heldhelp-")
      || key.Contains("-help-")
    );

  private static Dictionary<string, string> Helps(string domain, string locale) {
    string path = Path.Combine(
      RepoPaths.Assets(domain),
      "lang",
      locale + ".json"
    );
    using var doc = JsonDocument.Parse(
      File.ReadAllText(path),
      new JsonDocumentOptions {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
      }
    );
    return doc
      .RootElement.EnumerateObject()
      .Where(p => IsHelpKey(p.Name))
      .ToDictionary(p => p.Name, p => p.Value.GetString() ?? "");
  }

  /// <summary>The rows RU1-RU6 a ru or uk help value breaks; <paramref name="en"/> is the en value of the
  /// same key.</summary>
  public static IEnumerable<string> LocaleFindings(
    string locale,
    string value,
    string en
  ) {
    Match tail = ClosingParenthesis.Match(value);
    string body = tail.Success ? value[..tail.Index] : value;
    bool enTail = ClosingParenthesis.IsMatch(en);
    if (Bracket.IsMatch(body) || (tail.Success && !enTail))
      yield return "RU1";
    if (value.Any(char.IsDigit))
      yield return "RU2";
    if (value.Contains(','))
      yield return "RU3";
    if (
      OrWords[locale]
        .Any(w => value.Contains(w, System.StringComparison.OrdinalIgnoreCase))
    )
      yield return "RU4";
    if (
      KeyStems[locale]
        .Any(s => body.Contains(s, System.StringComparison.OrdinalIgnoreCase))
    )
      yield return "RU5";
    string padded = " " + body + " ";
    if (
      ConditionWords[locale]
        .Any(w => padded.Contains(w, System.StringComparison.OrdinalIgnoreCase))
    )
      yield return "RU6";
  }

  [Theory]
  [PlantedDefect(typeof(HelpLangFormTests), nameof(LocaleFindings))]
  [InlineData(
    "ru",
    "Извлечь застрявшую заготовку (гаечный ключ)",
    "Free stuck stock",
    "RU1"
  )]
  [InlineData("ru", "Добавить кокс до 8", "Add coke", "RU2")]
  [InlineData(
    "ru",
    "Удерживайте, чтобы разжечь огонь",
    "Light the fire",
    "RU3"
  )]
  [InlineData("uk", "Відкрити або закрити дверцята", "Open the door", "RU4")]
  [InlineData(
    "ru",
    "Щёлкните чтобы загрузить заготовку",
    "Load the piece",
    "RU5"
  )]
  [InlineData("uk", "Підняти стулку коли горить", "Lift the leaf", "RU6")]
  public void Each_row_names_its_input(
    string locale,
    string value,
    string en,
    string row
  ) => Assert.Contains(row, LocaleFindings(locale, value, en));

  [Theory]
  [InlineData(
    "ru",
    "Забить пластину (молот в левой руке)",
    "Drive in a plate (hammer in off hand)"
  )]
  [InlineData("uk", "Тримати штангу (утримувати)", "Hold the bar (hold)")]
  [InlineData("ru", "Загрузить заготовку", "Load the piece")]
  public void The_exempt_closing_parenthesis_passes(
    string locale,
    string value,
    string en
  ) => Assert.Empty(LocaleFindings(locale, value, en));

  [Fact]
  public void Every_ru_and_uk_help_value_reads_to_the_rule() {
    var findings = new List<string>();
    foreach (string domain in Domains) {
      var en = Helps(domain, "en");
      Premise.NotEmpty(en, $"{domain} en help value");
      foreach (string locale in new[] { "ru", "uk" })
        foreach ((string key, string value) in Helps(domain, locale))
          foreach (
            string row in LocaleFindings(
              locale,
              value,
              en.GetValueOrDefault(key, "")
            )
          )
            findings.Add($"{domain}:{locale}:{key}:{row}");
    }

    FindingLists.Assert(findings, new Dictionary<string, string>(), Known);
  }

  // Fails when an en help value breaks a row of HelpLaw.TextFindings and is not known, or a known value no longer does.
  [Fact]
  public void Every_en_help_value_reads_to_the_rule() {
    var tools = Enum.GetNames<EnumTool>()
      .Select(t => t.ToLowerInvariant())
      .ToHashSet();
    var findings = new List<string>();
    foreach (string domain in Domains) {
      var en = Helps(domain, "en");
      Premise.NotEmpty(en, $"{domain} en help value");
      findings.AddRange(
        en.SelectMany(p =>
          HelpLaw
            .TextFindings(Tags.Replace(p.Value, ""), tools)
            .Select(r => $"{domain}:en:{p.Key}:{r}")
        )
      );
    }

    FindingLists.Assert(findings, new Dictionary<string, string>(), KnownEn);
  }
}
