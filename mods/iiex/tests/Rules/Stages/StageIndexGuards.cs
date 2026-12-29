using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>No iiex or ExpandedLib.Industry source names a construction stage by its number: no <c>int</c> constant,
/// static or literal property ending in Stage and no comparison of <c>CurrentCompletedStage</c> or
/// <c>StageIndex</c>. A milestone is a stage's name, asked of
/// <c>StructureStanding.Reached</c>.</summary>
public class StageIndexGuards {
  private static readonly Regex Numbered = new(
    @"\bconst\s+int\s+\w*Stage\b"
      + @"|\bstatic\s+readonly\s+int\s+\w*Stage\b"
      + @"|\bint\s+\w*Stage\s*=>\s*\d"
      + @"|\b(?:CurrentCompletedStage|StageIndex)\s*(?:==|!=|<|>|:|\bis\b)"
      + @"|\bCurrentCompletedStage\s*\?\?\s*\w+\s*\)\s*(?:==|!=|<|>)"
      + @"|(?:==|!=|<=|(?<!=)>=?|<)\s*(?:[\w.]+\??\.)?(?:CurrentCompletedStage|StageIndex)\b"
      + @"|\bStage\s*(?:==|!=|<=?|>=?)\s*(?:[2-9]|\d\d)\b"
  );

  /// <summary>File and source line, and whose stages the line numbers.</summary>
  private static readonly Dictionary<string, string> Known = new();

  /// <summary>Each line of <paramref name="source"/> that numbers a stage, comments skipped.</summary>
  public static IEnumerable<string> Findings(string source) {
    string code = Regex.Replace(
      source,
      @"^\s*//.*$",
      "",
      RegexOptions.Multiline
    );
    foreach (Match match in Numbered.Matches(code)) {
      int from = code.LastIndexOf('\n', match.Index) + 1;
      int to = code.IndexOf('\n', match.Index + match.Length);
      string lines = code[from..(to < 0 ? code.Length : to)];
      yield return Regex.Replace(lines, @"\s+", " ").Trim();
    }
  }

  private static IReadOnlyList<string> Sources(string src) =>
    Premise.NotEmpty(
      Directory
        .EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
        .Where(f =>
          !Path.GetRelativePath(src, f)
            .Split(Path.DirectorySeparatorChar)
            .Any(part => part is "bin" or "obj")
        )
        .ToList(),
      src
    );

  // Fails when a milestone is written as an index again (mutant: the belly helve's RingStage constant put back).
  [Fact]
  public void No_source_numbers_a_stage() {
    IReadOnlyList<string> files =
    [
      .. Sources(Path.Combine(RepoPaths.Mod("iiex"), "src")),
      .. Sources(
        Path.Combine(RepoPaths.Root, "lib", "src", "ExpandedLib.Industry")
      ),
    ];
    FindingLists.Assert(
      files.SelectMany(f =>
        Findings(File.ReadAllText(f))
          .Select(line => $"{Path.GetFileName(f)}: {line}")
      ),
      new Dictionary<string, string>(),
      Known
    );
  }

  [Theory]
  [InlineData("public const int RingStage = 2;", true)]
  [InlineData("&& rcc.CurrentCompletedStage >= AxleStage;", true)]
  [InlineData("if (stage > construction.CurrentCompletedStage)", true)]
  [InlineData("=> ShaftStage <= rcc?.CurrentCompletedStage;", true)]
  [InlineData("is not { CurrentCompletedStage: 0 } construction", true)]
  [InlineData(
    "?.CurrentCompletedStage\n      is null\n        or >= Drag;",
    true
  )]
  [InlineData("return standing.StageIndex >= X;", true)]
  [InlineData("is { StageIndex: >= X };", true)]
  [InlineData("=> X <= standing.StageIndex;", true)]
  [InlineData("(rcc?.CurrentCompletedStage ?? 0) >= X", true)]
  [InlineData("protected override int XStage => 1;", true)]
  [InlineData("private static readonly int XStage = 1;", true)]
  [InlineData("if (hearth.Stage >= 5)", true)]
  [InlineData("public int StageIndex => rcc.CurrentCompletedStage;", false)]
  [InlineData("public int Stage => Rcc?.CurrentCompletedStage ?? 0;", false)]
  [InlineData("// rcc.CurrentCompletedStage >= 1", false)]
  [PlantedDefect(typeof(StageIndexGuards), nameof(Findings))]
  public void A_numbered_stage_is_found(string line, bool found) =>
    Assert.Equal(found, Findings(line).Any());
}
