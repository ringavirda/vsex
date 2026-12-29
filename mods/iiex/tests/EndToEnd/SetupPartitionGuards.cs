using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests.Setups;

/// <summary>Each setup row runs in exactly one of the <c>setup</c> parts that <c>exmod.json</c>
/// cuts the test assembly into.</summary>
public class SetupPartitionGuards {
  private const string Assembly = "IronIndustryExpanded.Tests";

  // Fails when a row is in no setup part (its term dropped from exmod.json) or in two (its term
  // added to a second part).
  [Fact]
  public void EverySetupRow_IsInOneSetupPart() {
    List<(string Name, string[] Terms)> parts = Parts();
    var bad = new List<string>();
    List<string> rows = SetupCases
      .In(
        Path.Combine(
          RepoPaths.Root,
          "mods",
          "iiex",
          "tests",
          "EndToEnd",
          "live",
          "setups"
        )
      )
      .Select(r => r[0].ToString()!)
      .ToList();
    foreach (string row in rows) {
      string method = typeof(IiexSetupTests).FullName + ".Case";
      string[] holding = parts
        .Where(p =>
          p.Terms.Any(t => Selects(t, method, $"{method}(row: {row})"))
        )
        .Select(p => p.Name)
        .ToArray();
      if (
        holding.Length != 1
        || !holding[0].StartsWith("setup", StringComparison.Ordinal)
      )
        bad.Add($"{row}: [{string.Join(", ", holding)}]");
    }

    Assert.NotEmpty(rows);
    Assert.Empty(bad);
  }

  // The parts that name a filter; a part cut by paths holds no setup row, and the last part takes
  // what no other does.
  private static List<(string Name, string[] Terms)> Parts() {
    using JsonDocument manifest = JsonDocument.Parse(
      File.ReadAllText(Path.Combine(RepoPaths.Root, "exmod.json"))
    );
    return manifest
      .RootElement.GetProperty("partitions")
      .GetProperty(Assembly)
      .GetProperty("parts")
      .EnumerateArray()
      .Where(p => p.TryGetProperty("filter", out _))
      .Select(p =>
        (
          p.GetProperty("name").GetString()!,
          p.GetProperty("filter").GetString()!.Split('|')
        )
      )
      .ToList();
  }

  // VSTest's `~`, a case-blind substring; a partition filter has no other operator.
  private static bool Selects(string term, string fqn, string display) {
    string[] sides = term.Split('~', 2);
    string subject = sides[0] == "DisplayName" ? display : fqn;
    return subject.Contains(sides[1], StringComparison.OrdinalIgnoreCase);
  }
}
