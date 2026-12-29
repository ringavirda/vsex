using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>iiex's handbook page files (<see cref="HandbookFiles"/>): every page in every language and every
/// page link resolving.</summary>
public class HandbookParityTests {
  [Fact]
  public void Every_handbook_page_is_whole_and_its_links_resolve() {
    var problems = HandbookFiles.Problems("iiex");
    Assert.True(problems.Count == 0, string.Join("\n", problems));
  }

  [Fact]
  public void Translated_handbook_pages_keep_the_english_paragraph_count() {
    IReadOnlyDictionary<string, string> en = HandbookFiles.Texts("iiex", "en");
    var failures = new List<string>();
    foreach (string locale in new[] { "ru", "uk" }) {
      IReadOnlyDictionary<string, string> translated = HandbookFiles.Texts(
        "iiex",
        locale
      );
      foreach ((string page, string text) in en) {
        int expected = Paragraphs(text);
        int actual = Paragraphs(translated.GetValueOrDefault(page));
        if (actual != expected)
          failures.Add(
            $"{locale}/{page}: {actual} paragraph break(s), en has {expected}"
          );
      }
    }

    Assert.True(failures.Count == 0, string.Join("\n", failures));
  }

  private static int Paragraphs(string? text) =>
    Regex.Matches(text ?? "", @"<br>\s*<br>").Count;

  [Fact]
  public void Iiex_ships_at_least_one_handbook_page() {
    Assert.NotEmpty(HandbookFiles.Texts("iiex", "en"));
  }
}
