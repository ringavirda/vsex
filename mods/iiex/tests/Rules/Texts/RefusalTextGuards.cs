using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every <c>ingameerror-*</c> and <c>placefailure-*</c> value of iiex's lang files takes
/// the form of a refusal; the rule is <see cref="RefusalText"/>. The findings awaiting a fix are in
/// <c>refusal-known.json</c>.</summary>
[GuardOf(typeof(RefusalText), nameof(RefusalText.Check))]
public class RefusalTextGuards {
  private static readonly Dictionary<string, string> Allowed = new();

  private static Dictionary<string, string> KnownFindings() =>
    JsonConvert.DeserializeObject<Dictionary<string, string>>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Mod("iiex"),
          "tests",
          "Rules",
          "Lists",
          "refusal-known.json"
        )
      )
    )!;

  // Fails when a refusal of iiex's lang breaks the form and is not known, or a known entry no longer breaks it.
  [Fact]
  public void Every_refusal_takes_the_form() {
    string lang = Path.Combine(RepoPaths.Assets("iiex"), "lang");
    Premise.NotEmpty(
      JObject
        .Parse(File.ReadAllText(Path.Combine(lang, "en.json")))
        .Properties()
        .Where(p => p.Name.Contains("ingameerror-")),
      "en refusals"
    );

    FindingLists.Assert(RefusalText.Check(lang), Allowed, KnownFindings());
  }
}
