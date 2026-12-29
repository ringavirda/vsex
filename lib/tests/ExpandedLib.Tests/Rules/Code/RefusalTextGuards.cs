using System.Collections.Generic;
using System.IO;
using ExpandedLib.Testing;
using Newtonsoft.Json;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Every <c>ingameerror-*</c> and <c>placefailure-*</c> value of exlib's lang files takes
/// the form of a refusal; the rule is <see cref="RefusalText"/>. The findings awaiting a fix are in
/// <c>refusal-known.json</c>.</summary>
[GuardOf(typeof(RefusalText), nameof(RefusalText.Check))]
public class RefusalTextGuards {
  private static readonly Dictionary<string, string> Allowed = new();

  private static Dictionary<string, string> KnownFindings() =>
    JsonConvert.DeserializeObject<Dictionary<string, string>>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Root,
          "lib",
          "tests",
          "ExpandedLib.Tests",
          "Rules",
          "Code",
          "refusal-known.json"
        )
      )
    )!;

  [Fact]
  public void Every_refusal_takes_the_form() {
    string lang = Path.Combine(RepoPaths.Assets("exlib"), "lang");
    Premise.NotEmpty(Directory.EnumerateFiles(lang, "*.json"), "lang files");
    FindingLists.Assert(RefusalText.Check(lang), Allowed, KnownFindings());
  }

  [Fact]
  public void Every_dev_tools_refusal_takes_the_form() {
    string lang = Path.Combine(LibTree.DevTools, "assets", "exlibdev", "lang");
    Premise.NotEmpty(Directory.EnumerateFiles(lang, "*.json"), "lang files");
    FindingLists.Assert(
      RefusalText.Check(lang),
      Allowed,
      new Dictionary<string, string>()
    );
  }
}
