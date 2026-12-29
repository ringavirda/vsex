using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The diagram descriptions and the diagram-related handbook pages, read from the shipped lang
/// and page files.</summary>
[Collection(SharedIiex.Name)]
public partial class DiagramLangTests(SharedIiex shared) {
  private static readonly string[] Locales = ["en", "ru", "uk"];

  private static readonly string[] HandbookTitles =
  [
    "handbook-moltencanals-title",
    "handbook-designtable-title",
  ];

  private static readonly string[] HandbookPages =
  [
    "02-diagrams",
    "08-moltencanals",
  ];

  private static Dictionary<string, string> Read(string locale) =>
    JsonSerializer.Deserialize<Dictionary<string, string>>(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", locale + ".json")
      )
    )!;

  private static string[] LoadedTypes(TestWorld world) =>
    [
      .. world
        .World.Items.Where(i =>
          i?.Code != null
          && i.Code.Domain == "iiex"
          && RecipeDiagram.IsDiagram(i)
        )
        .Select(i => i.Variant["type"])
        .Distinct()
        .Order(),
    ];

  // Fails when a loaded diagram type has no item-diagram name of its own in a locale: the table titles it with the
  // wildcard's "Diagram" (mutant: the item-diagram-molten-ladle key removed from a lang file).
  [Fact]
  public void Every_loaded_diagram_has_a_name_of_its_own() {
    string[] types = LoadedTypes(shared.World);
    Assert.NotEmpty(types);

    var missing = new List<string>();
    foreach (string locale in Locales) {
      Dictionary<string, string> lang = Read(locale);
      missing.AddRange(
        types
          .Where(t => !lang.ContainsKey("item-diagram-" + t))
          .Select(t => $"{locale}: item-diagram-{t}")
      );
    }

    Assert.True(missing.Count == 0, string.Join("\n", missing));
  }

  // Fails when a loaded diagram type has no diagramdesc key in a locale: the table shows the generic line for it.
  [Fact]
  public void Every_loaded_diagram_has_a_description() {
    string[] types = LoadedTypes(shared.World);
    Assert.NotEmpty(types);

    var missing = new List<string>();
    foreach (string locale in Locales) {
      Dictionary<string, string> lang = Read(locale);
      missing.AddRange(
        types
          .Where(t => !lang.ContainsKey("diagramdesc-" + t))
          .Select(t => $"{locale}: diagramdesc-{t}")
      );
    }

    Assert.True(missing.Count == 0, string.Join("\n", missing));
  }

  // Fails when the Flask Diagram's pane stops naming the long flask's cope and drag diagrams in a locale (mutant: the
  // sentence removed from diagramdesc-molten-smallflask, or a name there differing from the diagram's own).
  [Fact]
  public void The_flask_diagram_names_the_cope_and_drag_diagrams() {
    var missing = new List<string>();
    foreach (string locale in Locales) {
      Dictionary<string, string> lang = Read(locale);
      foreach (string part in new[] { "cope", "drag" })
        if (
          !lang["diagramdesc-molten-smallflask"]
            .Contains(
              lang["item-diagram-item-longflask" + part],
              StringComparison.OrdinalIgnoreCase
            )
        )
          missing.Add($"{locale}: {part}");
    }

    Assert.True(missing.Count == 0, string.Join("\n", missing));
  }

  // Fails when a description still names its pattern: a diagram text says what it is for, never the bill or pattern.
  [Fact]
  public void No_description_names_its_pattern() {
    var offenders = new List<string>();
    foreach (string locale in Locales)
      offenders.AddRange(
        Read(locale)
          .Where(p =>
            p.Key.StartsWith("diagramdesc-")
            && (
              p.Value.Contains("laid round", StringComparison.Ordinal)
              || p.Value.Contains("узор", StringComparison.Ordinal)
              || p.Value.Contains("візерун", StringComparison.Ordinal)
            )
          )
          .Select(p => $"{locale}: {p.Key}")
      );

    Assert.True(offenders.Count == 0, string.Join("\n", offenders));
  }

  // Fails when a ru or uk diagram or handbook value keeps an English word: the text was copied, not translated.
  [Fact]
  public void No_diagram_text_is_left_in_english() {
    string[] keys =
    [
      .. Read("en")
        .Keys.Where(k => k.StartsWith("diagramdesc-"))
        .Concat(HandbookTitles),
    ];

    var offenders = new List<string>();
    foreach (string locale in new[] { "ru", "uk" }) {
      Dictionary<string, string> lang = Read(locale);
      IReadOnlyDictionary<string, string> pages = HandbookFiles.Texts(
        "iiex",
        locale
      );
      foreach (
        (string key, string value) in keys.Where(lang.ContainsKey)
          .Select(k => (k, lang[k]))
          .Concat(HandbookPages.Select(p => (p, pages[p])))
      ) {
        string text = Markup().Replace(value, " ");
        if (EnglishWord().IsMatch(text))
          offenders.Add($"{locale}: {key}");
      }
    }

    Assert.True(offenders.Count == 0, string.Join("\n", offenders));
  }

  [GeneratedRegex("<hk>.*?</hk>|<[^>]*>")]
  private static partial Regex Markup();

  [GeneratedRegex("[A-Za-z]{2,}")]
  private static partial Regex EnglishWord();
}
