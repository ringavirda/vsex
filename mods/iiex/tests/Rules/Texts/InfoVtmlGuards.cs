using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every lang value iiex ships parses as VTML: the client reads info and HUD text through
/// <see cref="VtmlParser"/>, which logs an error for a raw <c>&gt;</c>.</summary>
public class InfoVtmlGuards {
  private sealed class ErrorLogger : LoggerBase {
    public List<string> Errors { get; } = [];

    protected override void LogImpl(
      EnumLogType logType,
      string format,
      params object[] args
    ) {
      if (logType == EnumLogType.Error)
        Errors.Add(args.Length > 0 ? string.Format(format, args) : format);
    }
  }

  /// <summary>The errors <see cref="VtmlParser.Tokenize"/> logs for <paramref name="text"/>.</summary>
  /// <param name="text">A lang value.</param>
  /// <returns>One entry per logged error; empty when the text parses clean.</returns>
  public static IReadOnlyList<string> Errors(string text) {
    var logger = new ErrorLogger();
    VtmlParser.Tokenize(logger, text);
    return logger.Errors;
  }

  // Fails when an escaped '&gt;' or a balanced tag is reported as an error.
  [Theory]
  [InlineData("In the bin - 1 x Rivets")]
  [InlineData("<font color=\"#ff0000\">Cold</font> &gt; hot")]
  public void A_clean_text_parses(string text) => Assert.Empty(Errors(text));

  // Fails when a raw '>' or a closing tag with no opening one passes the check unseen (mutant: Errors returns an empty
  // list).
  [Theory]
  [PlantedDefect(typeof(InfoVtmlGuards), nameof(Errors))]
  [InlineData("Cold > hot")]
  [InlineData("</strong>stray")]
  public void A_raw_text_is_found(string text) => Assert.NotEmpty(Errors(text));

  // Fails when a handbook page file iiex ships carries a raw '>' or a tag that is never opened.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Every_shipped_handbook_page_parses_as_vtml(string locale) {
    var findings = new List<string>();
    foreach (
      (string page, string text) in Premise.NotEmpty(
        HandbookFiles.Texts("iiex", locale),
        $"{locale} handbook pages"
      )
    )
      findings.AddRange(Errors(text).Select(error => $"{page}: {error}"));
    Assert.True(findings.Count == 0, string.Join("\n", findings));
  }

  // Fails when a lang value iiex ships carries a raw '>' or a tag that is never opened.
  [Theory]
  [InlineData("iiex", "en")]
  [InlineData("iiex", "ru")]
  [InlineData("iiex", "uk")]
  [InlineData("game", "en")]
  [InlineData("game", "ru")]
  [InlineData("game", "uk")]
  public void Every_shipped_lang_value_parses_as_vtml(
    string domain,
    string locale
  ) {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "..",
      domain,
      "lang",
      locale + ".json"
    );
    var findings = new List<string>();
    foreach (
      JsonProperty entry in Premise.NotEmpty(
        JsonDocument
          .Parse(File.ReadAllText(path))
          .RootElement.EnumerateObject(),
        $"{domain} {locale} lang values"
      )
    )
      foreach (string error in Errors(entry.Value.GetString() ?? ""))
        findings.Add($"{entry.Name}: {error}");
    Assert.True(findings.Count == 0, string.Join("\n", findings));
  }
}
