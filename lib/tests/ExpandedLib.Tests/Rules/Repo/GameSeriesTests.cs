using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The one game series this repository builds and tests is 1.22: <c>versions.json</c>
/// lists no other, no target framework names 1.20's net7.0.</summary>
public class GameSeriesTests {
  private static readonly Regex Old = new(@"net7\.0|\b7\.0\.x|""1\.20(\.0)?""");

  private static string Read(params string[] path) =>
    File.ReadAllText(Path.Combine([RepoPaths.Root, .. path]));

  // Fails when the version table gains or loses a series.
  [Fact]
  public void The_version_table_lists_series_1_22_only() {
    using JsonDocument doc = JsonDocument.Parse(Read("versions.json"));
    var series = doc
      .RootElement.GetProperty("game")
      .GetProperty("series")
      .EnumerateArray()
      .Select(s => s.GetString())
      .ToArray();
    Assert.Equal(["1.22"], series);
  }

  // Fails when a target-framework list names net7.0 or 1.20.
  [Theory]
  [InlineData("Directory.Build.props")]
  [InlineData("lib/build/ExpandedLib.props")]
  public void No_build_file_names_the_1_20_target(string file) {
    IReadOnlyList<string> lines = Premise.NotEmpty(
      Read(file.Split('/')).Split('\n').Where(l => l.Trim().Length > 0),
      $"lines of {file}"
    );
    Assert.Empty(OldTargets(lines));
  }

  /// <summary>The lines of <paramref name="lines"/> that name net7.0, its SDK or a quoted 1.20.</summary>
  public static IReadOnlyList<string> OldTargets(IEnumerable<string> lines) =>
    [.. lines.Where(l => Old.IsMatch(l))];

  // Fails when OldTargets misses one of the three spellings, or names a series still built.
  [Fact]
  [PlantedDefect(typeof(GameSeriesTests), nameof(OldTargets))]
  public void Old_targets_are_named_in_each_spelling() {
    string[] old = ["<T>net7.0</T>", "dotnet: 7.0.x", "game: \"1.20.0\""];

    Assert.Equal(old, OldTargets([.. old, "<T>net8.0</T>", "game: \"1.21\""]));
  }
}
