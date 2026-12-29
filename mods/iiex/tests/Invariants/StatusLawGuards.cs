using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using HarmonyLib;
using NSubstitute;
using Vintagestory.API.Config;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex block's placed info under <see cref="StatusLaw"/>: no world position, no copy of the block's
/// description, at most six status lines of sixty characters a state, judged against the allowed list.</summary>
[GuardOf(typeof(BlockLaws), nameof(BlockLaws.Run))]
[Collection(HarmonyCollection.Name)]
public class StatusLawGuards(ITestOutputHelper output) {
  private const string Id = "iiextest.statuslaw";

  private static readonly Assembly[] Assemblies = (Assembly[])
    typeof(BlockLawGuards)
      .GetField("Assemblies", BindingFlags.NonPublic | BindingFlags.Static)!
      .GetValue(null)!;

  private static readonly Action<TestWorld> Prepare = typeof(BlockLawGuards)
    .GetMethod("Prepare", BindingFlags.NonPublic | BindingFlags.Static)!
    .CreateDelegate<Action<TestWorld>>();

  /// <summary>The whole finding line, and why the finding stands.</summary>
  private static readonly Dictionary<string, string> Allowed = new();

  private sealed class Formatter() : TranslationService("en", null!) {
    public string Apply(string text, object[] args) => Format(text, args);
  }

  /// <summary>The "en" translation service answering from iiex's and exlib's lang files: the exact key, else the longest
  /// wildcard key the asked key starts with, else the key itself; arguments fill the text as the game's own
  /// formatter does, plural forms included.</summary>
  internal static ITranslationService IiexLang() {
    var texts = new Dictionary<string, string>();
    using JsonDocument doc = JsonDocument.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Mod("iiex"), "assets", "iiex", "lang", "en.json")
      ),
      new JsonDocumentOptions {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
      }
    );
    foreach (JsonProperty p in doc.RootElement.EnumerateObject())
      texts[p.Name.Contains(':') ? p.Name : "iiex:" + p.Name] =
        p.Value.GetString() ?? "";
    using JsonDocument exlib = JsonDocument.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("exlib"), "lang", "en.json")
      ),
      new JsonDocumentOptions {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
      }
    );
    foreach (JsonProperty p in exlib.RootElement.EnumerateObject())
      texts.TryAdd(
        p.Name.Contains(':') ? p.Name : "exlib:" + p.Name,
        p.Value.GetString() ?? ""
      );
    var formatter = new Formatter();
    string Translate(string key, object[] args) {
      if (!texts.TryGetValue(key, out string? text))
        text = texts
          .Where(e =>
            e.Key.EndsWith('*')
            && key.StartsWith(e.Key[..^1], StringComparison.Ordinal)
          )
          .OrderByDescending(e => e.Key.Length)
          .Select(e => e.Value)
          .FirstOrDefault();
      if (text == null)
        return key;
      return args.Length == 0 ? text : formatter.Apply(text, args);
    }
    var svc = Substitute.For<ITranslationService>();
    svc.LanguageCode.Returns("en");
    svc.Get(Arg.Any<string>(), Arg.Any<object[]>())
      .Returns(ci => Translate(ci.Arg<string>(), ci.Arg<object[]>()));
    svc.GetIfExists(Arg.Any<string>(), Arg.Any<object[]>())
      .Returns(ci => Translate(ci.Arg<string>(), ci.Arg<object[]>()));
    svc.GetUnformatted(Arg.Any<string>())
      .Returns(ci => Translate(ci.Arg<string>(), []));
    svc.GetMatching(Arg.Any<string>(), Arg.Any<object[]>())
      .Returns(ci => Translate(ci.Arg<string>(), ci.Arg<object[]>()));
    svc.GetMatchingIfExists(Arg.Any<string>(), Arg.Any<object[]>())
      .Returns(ci => Translate(ci.Arg<string>(), ci.Arg<object[]>()));
    svc.HasTranslation(Arg.Any<string>(), Arg.Any<bool>()).Returns(true);
    svc.HasTranslation(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<bool>())
      .Returns(true);
    return svc;
  }

  [Fact]
  public void Every_placed_block_prints_status_only() {
    TestLang.Init();
    Lang.AvailableLanguages.TryGetValue("en", out ITranslationService? before);
    Lang.AvailableLanguages["en"] = IiexLang();
    var harmony = new Harmony(Id);
    harmony.CreateClassProcessor(typeof(PlacedDescriptionPatch)).Patch();
    PlacedDescriptionPatch.Resolve(
      new TestModLoader().Add("iiex", "1.0.0", true, "exlib")
    );
    try {
      BlockLaws.Law law = BlockLaws.Run(
        "iiex",
        BlockLawGuards.Defs.Value,
        Assemblies,
        Prepare,
        BlockLaws.GroupsFor(
          Environment.ProcessorCount,
          BlockLaws.FreeMemoryBytes()
        ),
        ["status"]
      )["status"];
      Premise.NotEmpty(Enumerable.Range(0, law.Blocks), "iiex blocktypes read");
      output.WriteLine(law.ToString());
      output.WriteLine(
        $"status seconds: {law.Elapsed.TotalSeconds:F1}, {law.Cases} cases"
      );
      foreach (string finding in law.Findings)
        output.WriteLine("  " + finding);
      FindingLists.Assert(
        law.Findings,
        Allowed,
        new Dictionary<string, string>()
      );
    } finally {
      harmony.UnpatchAll(Id);
      PlacedDescriptionPatch.Resolve(new TestModLoader());
      if (before != null)
        Lang.AvailableLanguages["en"] = before;
    }
  }
}
