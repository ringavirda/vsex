using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Testing;
using IronIndustryExpanded.Text.MetalNaming;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The iron and steel names: the second set sits among the game's entries, swaps in and out without a trace,
/// and every line that asks the player for an iron or steel item reads that item's name in both sets.</summary>
public class MetalNamesTests {
  public static TheoryData<string> Languages => ["en", "ru", "uk"];

  private const BindingFlags Private =
    BindingFlags.NonPublic | BindingFlags.Instance;

  /// <summary>The game's own entries of one language with iiex, exlib and the game overlay laid over them, as the
  /// client holds them.</summary>
  private sealed class Rig {
    public TranslationService Service { get; }
    public Dictionary<string, string> Entries { get; }
    public Dictionary<string, string> Wildcards { get; }
    public Dictionary<string, string> Period { get; }

    public Rig(string language) {
      string install =
        VsAssemblyResolver.InstallPath
        ?? throw new InvalidOperationException("No game install found.");
      Service = new TranslationService(language, new RecordingLogger());
      Service.PreLoad(Path.Combine(install, "assets"));
      Entries = (Dictionary<string, string>)Service.GetAllEntries();
      Wildcards =
        (Dictionary<string, string>)
          typeof(TranslationService)
            .GetField("wildcardCache", Private)!
            .GetValue(Service)!;

      foreach (string domain in new[] { "exlib", "iiex", "game" }) {
        string path = Path.Combine(
          RepoPaths.Assets(domain),
          "lang",
          language + ".json"
        );
        var ours = JsonConvert.DeserializeObject<Dictionary<string, string>>(
          File.ReadAllText(path)
        )!;
        foreach ((string key, string text) in ours) {
          string full = key.Contains(':') ? key : domain + ":" + key;
          if (full.EndsWith('*'))
            Wildcards[full.TrimEnd('*')] = text;
          else
            Entries[full] = text;
        }
      }

      Period = JsonConvert.DeserializeObject<Dictionary<string, string>>(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "config",
            "metalnames",
            language + ".json"
          )
        )
      )!;
    }

    /// <summary>The entry under <paramref name="key"/>, else the longest wildcard entry it starts with.</summary>
    public string? Text(string key) =>
      Entries.TryGetValue(key, out string? text)
        ? text
        : Wildcards
          .Where(w => key.StartsWith(w.Key, StringComparison.Ordinal))
          .OrderByDescending(w => w.Key.Length)
          .Select(w => w.Value)
          .FirstOrDefault();
  }

  private static void Swap(Rig rig, Action body) {
    Assert.True(
      MetalNames.Apply(rig.Service, rig.Period, _ => { }),
      "the service has entry tables"
    );
    try {
      body();
    } finally {
      MetalNames.Restore(rig.Service);
    }
  }

  // Fails when a key of the second set names no entry the game or iiex holds, so the swap would add a name nothing
  // reads (mutant: a key of the en set misspelled).
  [Theory]
  [MemberData(nameof(Languages))]
  public void Every_period_key_replaces_a_default_or_vanilla_entry(
    string language
  ) {
    var rig = new Rig(language);

    var missing = rig.Period.Keys.Where(k => rig.Text(k) == null).ToList();

    Assert.True(rig.Period.Count > 0, "an empty period set");
    Assert.True(missing.Count == 0, string.Join("\n", missing));
  }

  // Fails when the three languages differ in which names they put in the second set (mutant: a key deleted from the
  // uk set).
  [Fact]
  public void The_three_languages_hold_the_same_period_keys() {
    var sets = new[] { "en", "ru", "uk" }.ToDictionary(
      l => l,
      l => new Rig(l).Period.Keys.ToHashSet()
    );

    var gaps = sets.SelectMany(s =>
        sets["en"]
          .Except(s.Value)
          .Select(k => $"{s.Key} lacks {k}")
          .Concat(s.Value.Except(sets["en"]).Select(k => $"{s.Key} adds {k}"))
      )
      .ToList();

    Assert.True(gaps.Count == 0, string.Join("\n", gaps));
  }

  // Fails when a default name of an item or block carries the period wording (mutant: the en name of
  // iiex:item-chain-iron set to "Wrought iron chain").
  [Fact]
  public void No_default_name_carries_the_period_wording() {
    var rig = new Rig("en");

    var found = new List<string>();
    foreach ((string key, string text) in rig.Entries.Concat(rig.Wildcards))
      if (
        (key.Contains(":item-") || key.Contains(":block-"))
        && (
          text.Contains("Wrought iron", StringComparison.OrdinalIgnoreCase)
          || text.Contains("Shear steel", StringComparison.OrdinalIgnoreCase)
        )
      )
        found.Add($"{key}: {text}");

    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // Fails when a switch to the second set and back leaves an entry changed, added or lost (mutants: Restore leaves an
  // added entry in; Apply saves the entry again on its second call).
  [Theory]
  [MemberData(nameof(Languages))]
  public void Switching_to_the_period_set_and_back_leaves_every_entry_as_it_was(
    string language
  ) {
    var rig = new Rig(language);
    string wildcard = "game:block-metalnames-probe-*";
    rig.Wildcards[wildcard.TrimEnd('*')] = "probe";
    var entries = new Dictionary<string, string>(rig.Entries);
    var wildcards = new Dictionary<string, string>(rig.Wildcards);
    var set = new Dictionary<string, string>(rig.Period) {
      [wildcard] = "changed probe",
      ["iiex:metalnames-probe-new"] = "added",
    };

    Assert.True(MetalNames.Apply(rig.Service, set, _ => { }));
    Assert.True(MetalNames.Apply(rig.Service, set, _ => { }));
    string plate = rig.Entries["game:item-metalplate-iron"];
    bool swapped = MetalNames.Swapped;
    string added = rig.Entries["iiex:metalnames-probe-new"];
    string probe = rig.Wildcards[wildcard.TrimEnd('*')];
    MetalNames.Restore(rig.Service);

    Assert.True(swapped);
    Assert.Equal(rig.Period["game:item-metalplate-iron"], plate);
    Assert.Equal("added", added);
    Assert.Equal("changed probe", probe);
    Assert.False(MetalNames.Swapped);
    Assert.Equal(entries, rig.Entries);
    Assert.Equal(wildcards, rig.Wildcards);
  }

  // Fails when Restore writes the saved texts into tables a language reload has replaced (mutant: the table identity
  // check in Restore removed).
  [Fact]
  public void A_reloaded_service_keeps_what_the_reload_read() {
    var rig = new Rig("en");
    var reloaded = new Dictionary<string, string>(rig.Entries) {
      ["game:item-metalplate-iron"] = "read after the reload",
    };
    Assert.True(MetalNames.Apply(rig.Service, rig.Period, _ => { }));

    typeof(TranslationService)
      .GetField("entryCache", Private)!
      .SetValue(rig.Service, reloaded);
    MetalNames.Restore(rig.Service);

    Assert.Equal(
      "read after the reload",
      reloaded["game:item-metalplate-iron"]
    );
    Assert.False(MetalNames.Swapped);
  }

  // Fails when a service without the game's entry tables throws, changes anything, or warns more than once (mutant:
  // the warned flag never set).
  [Fact]
  public void A_service_without_entry_tables_leaves_the_names_and_warns_once() {
    var foreign = Substitute.For<ITranslationService>();
    var warnings = new List<string>();
    var set = new Dictionary<string, string> { ["game:item-x"] = "x" };

    bool first = MetalNames.Apply(foreign, set, warnings.Add);
    bool second = MetalNames.Apply(foreign, set, warnings.Add);

    Assert.False(first);
    Assert.False(second);
    Assert.False(MetalNames.Swapped);
    Assert.Single(warnings);
  }

  // Fails when a construction stage line asks for an iron or steel item under a text that lacks the item's name, in
  // the game's set or the second one (mutant: iiex:rcc-ingredient-rod removed from the en second set).
  [Theory]
  [MemberData(nameof(Languages))]
  public void Stage_lines_for_iron_and_steel_items_carry_the_items_name_in_both_sets(
    string language
  ) {
    var rig = new Rig(language);
    var lines = new SortedSet<(string Code, string Name)>();
    var files = SelectorCoverage.GoldenBlocktypes("iiex");
    Premise.NotEmpty(files, "golden blocktypes");
    foreach (string path in files)
      foreach (
        JToken ingredient in JObject
          .Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, path)))
          .SelectTokens("$..requireStacks[*]")
      ) {
        string code = (string?)ingredient["code"] ?? "";
        string? name = (string?)ingredient["name"];
        string stem = code[(code.IndexOf(':') + 1)..];
        if (
          name != null
          && !code.Contains('*')
          && (stem.EndsWith("-iron") || stem.EndsWith("-steel"))
        )
          lines.Add((code, name));
      }
    Assert.NotEmpty(lines);

    var found = new List<string>();
    void Check(string set) {
      foreach ((string code, string name) in lines) {
        string domain = code[..code.IndexOf(':')];
        string stem = code[(code.IndexOf(':') + 1)..];
        string? item = rig.Text($"{domain}:item-{stem}");
        string? line = rig.Text(name);
        if (item == null || line == null)
          found.Add($"{set}: {code} or {name} has no text");
        else if (!line.Contains(item, StringComparison.Ordinal))
          found.Add($"{set}: {name} reads \"{line}\" without \"{item}\"");
      }
    }
    Check("game");
    Swap(rig, () => Check("period"));

    Assert.True(found.Count == 0, string.Join("\n", found));
  }
}
