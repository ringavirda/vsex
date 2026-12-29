using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every <c>itemdesc-*</c> and <c>blockdesc-*</c> value of iiex's en, ru and uk lang files is one sentence
/// within its language's length, and takes the form of <see cref="DescriptionText"/>.</summary>
[GuardOf(typeof(DescriptionText), nameof(DescriptionText.Check))]
public class DescriptionTextGuards {
  private const int MaxEn = 60;
  private const int MaxRuUk = 80;

  private static readonly Dictionary<string, string> Allowed = new();
  private static readonly Dictionary<string, string> Known = new();

  private static readonly Regex DescriptionKey = new(
    @"^(?:[^:]+:)?(?:itemdesc|blockdesc)-"
  );
  private static readonly Regex Tags = new("<[^>]*>");
  private static readonly Regex SentenceEnd = new(@"(?<=[.!?])\s+(?=\S)");

  private static string LangDir =>
    Path.Combine(RepoPaths.Assets("iiex"), "lang");

  private static IEnumerable<string> Rows(string lang, string key, string value) {
    string visible = Tags.Replace(value, "").Trim();
    int max = lang == "en" ? MaxEn : MaxRuUk;
    if (visible.Length > max)
      yield return $"{lang}: {key}: over {max} characters";
    if (SentenceEnd.Split(visible).Length > 1)
      yield return $"{lang}: {key}: not one sentence";
  }

  // Fails when a description of the shipped en, ru or uk file is over its length or is more than one sentence.
  [Fact]
  public void Every_description_is_one_short_sentence() =>
    FindingLists.Assert(
      new[] { "en", "ru", "uk" }.SelectMany(lang =>
        Premise
          .NotEmpty(
            JObject
              .Parse(File.ReadAllText(Path.Combine(LangDir, lang + ".json")))
              .Properties()
              .Where(p => DescriptionKey.IsMatch(p.Name)),
            $"{lang} descriptions"
          )
          .SelectMany(p => Rows(lang, p.Name, (string)p.Value!))
      ),
      Allowed,
      Known
    );

  // Fails when the limits move: 60 characters in en and 80 in ru and uk, and a second sentence (mutant: a limit
  // back at 200).
  [Theory]
  [InlineData("en", 60, 0)]
  [InlineData("en", 61, 1)]
  [InlineData("ru", 80, 0)]
  [InlineData("ru", 81, 1)]
  [InlineData("uk", 80, 0)]
  [InlineData("uk", 81, 1)]
  public void A_description_over_its_length_is_a_finding(
    string lang,
    int length,
    int expected
  ) => Assert.Equal(expected, Rows(lang, "k", new string('a', length)).Count());

  [Fact]
  public void A_second_sentence_is_a_finding() =>
    Assert.Single(Rows("en", "k", "One. Two."));

  // Fails when an en description breaks a rule of the form beyond its length.
  [Fact]
  public void Every_description_takes_the_form() =>
    FindingLists.Assert(DescriptionText.Check(LangDir), Allowed, Known);
}
