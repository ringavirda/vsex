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

/// <summary>Every help value of en, ru and uk reads as the help rule's text rows HT1 to HT10.</summary>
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

  private static readonly Dictionary<string, string[]> RequirementWords = new() {
    ["ru"] = ["нужн", "нужен", "необходим", "требу", "должн", "левой руке"],
    ["uk"] = ["потріб", "необхідн", "вимага", "повин", "лівій руці"],
  };

  private const int MaxLength = 32;
  private const int MaxWords = 7;

  // bbm has no help value of its own yet.
  private static readonly string[] Domains = ["iiex", "exlib", "bbm"];

  private static bool IsHelpKey(string key) {
    string path = key[(key.IndexOf(':') + 1)..];
    return !path.StartsWith("command-")
      && (
        path.StartsWith("blockhelp-")
        || path.StartsWith("heldhelp-")
        || path.Contains("-help-")
      );
  }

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

  /// <summary>The rows HT1 to HT10 a ru or uk help value breaks; <paramref name="en"/> is the en value of the
  /// same key.</summary>
  public static IEnumerable<string> LocaleFindings(
    string locale,
    string value,
    string en
  ) {
    Match tail = ClosingParenthesis.Match(value);
    string body = tail.Success ? value[..tail.Index] : value;
    bool enTail = ClosingParenthesis.IsMatch(en);
    bool Has(Dictionary<string, string[]> words, string text) =>
      words[locale]
        .Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
    string padded = " " + body + " ";
    if (body.Length > MaxLength)
      yield return "HT1";
    if (value.Contains(','))
      yield return "HT2";
    if (Has(OrWords, padded))
      yield return "HT3";
    if (value.Any(char.IsDigit))
      yield return "HT4";
    if (Bracket.IsMatch(body) || (tail.Success && !enTail))
      yield return "HT5";
    if (Has(KeyStems, body))
      yield return "HT6";
    if (Has(ConditionWords, padded))
      yield return "HT7";
    if (Has(RequirementWords, body))
      yield return "HT8";
    if (value.Contains(':'))
      yield return "HT9";
    if (
      body.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > MaxWords
    )
      yield return "HT10";
  }

  [Theory]
  [PlantedDefect(typeof(HelpLangFormTests), nameof(LocaleFindings))]
  [InlineData(
    "ru",
    "Извлечь застрявшую заготовку (гаечный ключ)",
    "Free stuck stock",
    "HT5"
  )]
  [InlineData("ru", "Добавить кокс до 8", "Add coke", "HT4")]
  [InlineData("ru", "Разжечь огонь, закрыть дверцу", "Light the fire", "HT2")]
  [InlineData("uk", "Відкрити або закрити дверцята", "Open the door", "HT3")]
  [InlineData("ru", "Щёлкните по заготовке", "Load the piece", "HT6")]
  [InlineData("uk", "Підняти стулку коли горить", "Lift the leaf", "HT7")]
  [InlineData(
    "ru",
    "Отвести заднюю бабку в исходное положение",
    "Send the tailstock home",
    "HT1"
  )]
  [InlineData("ru", "В станок нужно вставить ножи", "Fit the blades", "HT8")]
  [InlineData("uk", "Наповнити із запасу в лівій руці", "Fill the box", "HT8")]
  [InlineData("uk", "Потягнути важіль: один різ", "Pull the lever", "HT9")]
  [InlineData("ru", "Из ямы на под и на ту же", "Take the sand", "HT10")]
  public void Each_row_names_its_input(
    string locale,
    string value,
    string en,
    string row
  ) => Assert.Equal([row], LocaleFindings(locale, value, en));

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

  // Fails when a help value of a locale breaks a row (mutants: a colon clause on shear-help-pull; a comma clause on iiex:blockhelp-canal-paddle, a key with its domain).
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Every_help_value_reads_to_the_rule(string locale) {
    var tools = Enum.GetNames<EnumTool>()
      .Select(t => t.ToLowerInvariant())
      .ToHashSet();
    var findings = new List<string>();
    foreach (string domain in Domains) {
      var en = Helps(domain, "en");
      if (domain != "bbm")
        Premise.NotEmpty(en, $"{domain} en help value");
      foreach ((string key, string value) in Helps(domain, locale)) {
        string visible = Tags.Replace(value, "");
        IEnumerable<string> rows =
          locale == "en"
            ? HelpLaw.TextFindings(visible, tools)
            : LocaleFindings(locale, visible, en.GetValueOrDefault(key, ""));
        findings.AddRange(
          rows.Select(row => $"{domain}:{locale}:{key}:{row}: {value}")
        );
      }
    }

    Assert.Empty(findings);
  }
}
