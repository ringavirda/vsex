using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>No iiex machine takes a sign or a phase from the solved speed or angle of a run reading: what a machine
/// shows follows the drawn sense, which is <c>DrawnSpeedRadS</c>, <c>DrawnAngleRad</c> and <c>DrawnSense</c>.</summary>
public class SolvedSenseGuards {
  private static readonly Regex[] Signed =
  [
    // The angle a helve saves for TryRestoreAngle is the solved one.
    new(
      @"^(?!\s*_runAngle = Run\.AngleRad;$).*\b(?:Run|run|reading|drive)\.AngleRad\b"
    ),
    new(@"\bSign\([^;]*\.SpeedRadS\b"),
    new(@"\.SpeedRadS\s*[<>]"),
    new(@"[<>]=?\s*[\w.()]*\.SpeedRadS\b"),
  ];

  /// <summary>Whether a source line takes a sign or a phase from a solved speed or angle.</summary>
  /// <param name="line">One line of source.</param>
  /// <returns>True when the line reads the sign of <c>SpeedRadS</c> or the solved <c>AngleRad</c>.</returns>
  public static bool Takes(string line) => Signed.Any(r => r.IsMatch(line));

  // Fails when a line that reads a solved sign or angle is let through (mutant: Takes returns false).
  [Theory]
  [PlantedDefect(typeof(SolvedSenseGuards), nameof(Takes))]
  [InlineData("ShapeSign * _membership.ReadRun().SpeedRadS < 0f;", true)]
  [InlineData("MathF.Sign(Run.SpeedRadS),", true)]
  [InlineData("Run.AngleRad * _drawnSense,", true)]
  [InlineData("return a > run.SpeedRadS;", true)]
  [InlineData("_runAngle = Run.AngleRad * _drawnSense;", true)]
  [InlineData("      _runAngle = Run.AngleRad;", false)]
  [InlineData("MathF.Abs(Run.SpeedRadS);", false)]
  [InlineData("Run.DrawnAngleRad;", false)]
  [InlineData("MathF.Sign(Run.DrawnSpeedRadS),", false)]
  public void The_rule_reads_a_solved_sign(string line, bool taken) =>
    Assert.Equal(taken, Takes(line));

  // Fails when a machine reads the sign of the solved speed or the solved angle of a run reading.
  [Fact]
  public void No_machine_reads_a_sign_from_the_solved_speed() {
    string src = Path.Combine(RepoPaths.Mod("iiex"), "src");
    List<string> found = [];
    foreach (
      string file in Premise.NotEmpty(
        Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories),
        "iiex sources"
      )
    )
      if (
        !file.Contains(
          $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"
        )
      )
        foreach (
          (string line, int n) in File.ReadLines(file)
            .Select((l, i) => (l, i + 1))
        )
          if (!line.TrimStart().StartsWith("//") && Takes(line))
            found.Add($"{Path.GetRelativePath(src, file)}:{n}: {line.Trim()}");

    Assert.True(found.Count == 0, string.Join("\n", found));
  }
}
