using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The game series this repository builds and tests is 1.22: <c>versions.json</c> lists no other, no
/// target framework or CI row names 1.20's net7.0.</summary>
public class GameSeriesTests {
  private static readonly Regex Legacy = new(
    @"net7\.0|\b7\.0\.x|""1\.20(\.0)?"""
  );

  private static string Read(params string[] path) =>
    File.ReadAllText(Path.Combine([RepoPaths.Root, .. path]));

  /// <summary>A version table's series list that is not 1.22 alone.</summary>
  /// <param name="series">The table's series, in order.</param>
  /// <returns>The list as written, one entry; empty when it is exactly 1.22.</returns>
  public static IReadOnlyList<string> SeriesFaults(
    IReadOnlyList<string?> series
  ) => series.SequenceEqual(["1.22"]) ? [] : [string.Join(", ", series)];

  /// <summary>The 1.20 target names in a build or CI file's text.</summary>
  /// <param name="text">The file's text.</param>
  /// <returns>One entry per match; empty when the file names none.</returns>
  public static IReadOnlyList<string> LegacyTargets(string text) =>
    [.. Legacy.Matches(text).Select(m => m.Value)];

  // Fails when the series of versions.json name another beside 1.22.
  [Fact]
  public void The_version_table_lists_series_1_22_only() {
    using JsonDocument doc = JsonDocument.Parse(Read("versions.json"));
    IReadOnlyList<string?> series = Premise.NotEmpty(
      doc.RootElement.GetProperty("game")
        .GetProperty("series")
        .EnumerateArray()
        .Select(s => s.GetString()),
      "game series"
    );

    Assert.Empty(SeriesFaults(series));
  }

  // Fails when a series list that names another beside 1.22 passes (mutant: SeriesFaults returns an empty list).
  [Fact]
  [PlantedDefect(typeof(GameSeriesTests), nameof(SeriesFaults))]
  public void A_series_list_with_another_series_is_named() {
    Assert.Empty(SeriesFaults(["1.22"]));
    Assert.Equal(["1.22, 1.21"], SeriesFaults(["1.22", "1.21"]));
    Assert.Equal(["1.21"], SeriesFaults(["1.21"]));
  }

  // Fails when a build file's target-framework list names net7.0 or 1.20.
  [Theory]
  [InlineData("Directory.Build.props")]
  [InlineData("lib/build/ExpandedLib.props")]
  public void No_build_file_names_the_1_20_target(string file) {
    string text = Premise.NotEmpty([Read(file.Split('/'))], "build file")[0];

    Assert.Empty(LegacyTargets(text));
  }

  // Fails when a CI workflow's matrix names net7.0 or 1.20.
  [Fact]
  public void No_ci_workflow_names_the_1_20_target() {
    IReadOnlyList<string> files = Premise.NotEmpty(
      Directory.EnumerateFiles(
        Path.Combine(RepoPaths.Root, ".github", "workflows"),
        "*.yml"
      ),
      "CI workflows"
    );

    Assert.Empty(files.SelectMany(f => LegacyTargets(File.ReadAllText(f))));
  }

  // Fails when a net7.0 target or a 1.20 row passes (mutant: LegacyTargets returns an empty list).
  [Fact]
  [PlantedDefect(typeof(GameSeriesTests), nameof(LegacyTargets))]
  public void A_net7_target_or_a_1_20_row_is_named() {
    Assert.Equal(
      ["net7.0"],
      LegacyTargets("<TargetFrameworks>net7.0</TargetFrameworks>")
    );
    Assert.Equal(["\"1.20\""], LegacyTargets("game: [\"1.20\", \"1.22\"]"));
    Assert.Empty(LegacyTargets("<TargetFrameworks>net10.0</TargetFrameworks>"));
  }
}
