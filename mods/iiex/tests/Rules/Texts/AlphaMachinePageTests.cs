using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Every alpha machine is named on a shipped handbook page in all three languages.
/// </summary>
public class AlphaMachinePageTests {
  private static readonly (string BlockKey, string PageCode)[] Machines =
  [
    ("block-furnace-puddlinghearth-*", "iiex-puddlingfurnace"),
    ("block-forming-bellyhelve-*", "iiex-bellyhelve"),
    ("block-furnace-cupolahearth-*", "iiex-cupola"),
    ("block-mpenergy-breastwheel-normal*", "iiex-powerline"),
    ("block-mpenergy-flywheel-normal*", "iiex-powerline"),
    ("block-mpenergy-shaft-main-*", "iiex-powerline"),
    ("block-forming-lathe-*", "iiex-lathe"),
    ("block-furnace-hollowfire-*", "iiex-hollowfire"),
    ("block-forming-rollingmill-*", "iiex-formingshop"),
    ("block-forming-shear-*", "iiex-formingshop"),
    ("block-forming-nailcutter-*", "iiex-fastenerbenches"),
    ("block-forming-boltcutter-*", "iiex-fastenerbenches"),
    ("block-forming-riveter-*", "iiex-fastenerbenches"),
  ];

  private sealed record Descriptor(string TitleKey, string File);

  private static string LangDir =>
    Path.Combine(RepoPaths.Assets("iiex"), "lang");

  private static JObject Lang(string locale) =>
    JObject.Parse(File.ReadAllText(Path.Combine(LangDir, $"{locale}.json")));

  private static Dictionary<string, Descriptor> Descriptors() {
    string dir = Path.Combine(RepoPaths.Assets("iiex"), "config", "handbook");
    var found = new Dictionary<string, Descriptor>();
    foreach (string file in Directory.GetFiles(dir, "*.json")) {
      JObject json = JObject.Parse(File.ReadAllText(file));
      found[(string)json["pageCode"]!] = new Descriptor(
        (string)json["title"]!,
        Path.GetFileNameWithoutExtension(file)
      );
    }

    return found;
  }

  private static string? Entry(JObject lang, string key) =>
    (string?)lang[key] ?? (string?)lang[key[(key.IndexOf(':') + 1)..]];

  private static string Plain(string html) =>
    Regex.Replace(Regex.Replace(html, "<[^>]*>", ""), @"\s+", " ");

  [Fact]
  public void Every_alpha_machine_page_has_a_descriptor() {
    Dictionary<string, Descriptor> descriptors = Descriptors();
    var failures = Machines
      .Where(m => !descriptors.ContainsKey(m.PageCode))
      .Select(m =>
        $"{m.BlockKey} -> {m.PageCode}: no descriptor under config/handbook carries the page code"
      )
      .ToList();

    Assert.True(failures.Count == 0, string.Join("\n", failures));
  }

  [Fact]
  public void Every_alpha_machine_page_names_its_machine() {
    Dictionary<string, Descriptor> descriptors = Descriptors();
    JObject en = Lang("en");
    var failures = new List<string>();
    foreach ((string blockKey, string pageCode) in Machines) {
      if (!descriptors.TryGetValue(pageCode, out Descriptor? page))
        continue;
      string? name = Entry(en, blockKey);
      string? text = HandbookFiles
        .Texts("iiex", "en")
        .GetValueOrDefault(page.File);
      if (string.IsNullOrWhiteSpace(name))
        failures.Add(
          $"{blockKey} -> {pageCode}: en.json has no name for the block"
        );
      else if (
        text is null
        || !Plain(text).Contains(name, StringComparison.OrdinalIgnoreCase)
      )
        failures.Add(
          $"{blockKey} -> {pageCode}: the en text does not contain the block name '{name}'"
        );
    }

    Assert.True(failures.Count == 0, string.Join("\n", failures));
  }

  [Fact]
  public void Every_alpha_machine_page_is_translated_into_ru_and_uk() {
    Dictionary<string, Descriptor> descriptors = Descriptors();
    JObject en = Lang("en");
    var failures = new List<string>();
    foreach (string locale in new[] { "ru", "uk" }) {
      JObject translated = Lang(locale);
      foreach ((string blockKey, string pageCode) in Machines) {
        if (!descriptors.TryGetValue(pageCode, out Descriptor? page))
          continue;
        string? text = HandbookFiles
          .Texts("iiex", locale)
          .GetValueOrDefault(page.File);
        if (Entry(translated, page.TitleKey) is null)
          failures.Add(
            $"{blockKey} -> {pageCode}: {locale}.json lacks the title key {page.TitleKey}"
          );
        if (text is null)
          failures.Add(
            $"{blockKey} -> {pageCode}: {locale} has no page file {page.File}"
          );
        else if (
          text == HandbookFiles.Texts("iiex", "en").GetValueOrDefault(page.File)
        )
          failures.Add(
            $"{blockKey} -> {pageCode}: the {locale} text is the en text"
          );
      }
    }

    Assert.True(failures.Count == 0, string.Join("\n", failures));
  }
}
