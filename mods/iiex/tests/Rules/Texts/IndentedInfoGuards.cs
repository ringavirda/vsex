using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A line of a block's info that begins with spaces goes through <see cref="ExInfo.Indented"/>, which
/// makes the game's info box wide enough for it.</summary>
public class IndentedInfoGuards {
  // A line written with AppendLine, ExInfo.Lang or ExInfo.LangIf: its key as a constant or a literal, or its text.
  private static readonly Regex Written = new(
    @"\.(?:AppendLine\(\s*(?:Lang\.Get\(\s*)?|Lang\(\s*|LangIf\([^;]*?,\s*)"
      + @"(?:(?:IiexLang|ExlibLang)\.(?<name>\w+)|\$?""(?<text>[^""]*)"")"
  );

  private static HashSet<string> IndentedKeys() =>
    [
      .. new[]
      {
        Path.Combine(RepoPaths.Assets("iiex"), "lang", "en.json"),
        Path.Combine(RepoPaths.Assets("exlib"), "lang", "en.json"),
      }
        .SelectMany(f => JObject.Parse(File.ReadAllText(f)).Properties())
        .Where(p => ((string?)p.Value)?.StartsWith("  ") == true)
        .Select(p => p.Name[(p.Name.IndexOf(':') + 1)..]),
    ];

  public static IEnumerable<string> Faults(string source, HashSet<string> keys) {
    HashSet<string> names = [.. keys.Select(k => k.Replace("-", ""))];
    return Written
      .Matches(source)
      .Where(m =>
        m.Groups["name"].Success
          ? names.Contains(m.Groups["name"].Value.ToLowerInvariant())
          : m.Groups["text"].Value is var text
            && (
              text.StartsWith("  ", StringComparison.Ordinal)
              || keys.Contains(text[(text.IndexOf(':') + 1)..])
            )
      )
      .Select(m => m.Value);
  }

  // Fails when a source file appends an indented line itself (mutant: the damper line of the firebox furnace put
  // back to AppendLine(Lang.Get(...))).
  [Fact]
  public void Every_indented_info_line_goes_through_Indented() {
    HashSet<string> keys = IndentedKeys();
    string[] files =
    [
      .. new[] { RepoPaths.Src("iiex"), RepoPaths.Src("exlib") }
        .SelectMany(d =>
          Directory.EnumerateFiles(d, "*.cs", SearchOption.AllDirectories)
        )
        .Where(f =>
          !f.Contains("/bin/", StringComparison.Ordinal)
          && !f.Contains("/obj/", StringComparison.Ordinal)
        ),
    ];

    Premise.NotEmpty(keys, "lang texts that begin with two spaces");
    Premise.NotEmpty(
      files.Where(f => File.ReadAllText(f).Contains(".Indented(")),
      "source files that write an indented line"
    );
    Assert.Empty(
      files.SelectMany(f =>
        Faults(File.ReadAllText(f), keys)
          .Select(fault => $"{Path.GetFileName(f)}: {fault}")
      )
    );
  }

  [Theory]
  [PlantedDefect(typeof(IndentedInfoGuards), nameof(Faults))]
  [InlineData("sb.AppendLine(Lang.Get(IiexLang.SomeLine));", 1)]
  [InlineData("sb.AppendLine(\n  Lang.Get(\n    ExlibLang.SomeLine, 2));", 1)]
  [InlineData("sb.Lang(IiexLang.SomeLine);", 1)]
  [InlineData("sb.LangIf(Open(1, 2), IiexLang.SomeLine);", 1)]
  [InlineData("sb.AppendLine(Lang.Get(\"iiex:some-line\"));", 1)]
  [InlineData("sb.AppendLine($\"  {count} left\");", 1)]
  [InlineData("sb.Indented(IiexLang.SomeLine);", 0)]
  [InlineData("sb.AppendLine(Lang.Get(IiexLang.OtherLine));", 0)]
  public void A_line_written_past_Indented_is_found(
    string source,
    int faults
  ) => Assert.Equal(faults, Faults(source, ["some-line"]).Count());
}
