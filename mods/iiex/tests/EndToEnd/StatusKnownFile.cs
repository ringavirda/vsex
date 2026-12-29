using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;

namespace IronIndustryExpanded.Tests.Setups;

/// <summary>The status findings the setups do not fail on, read from <c>tests/Rules/Lists/status-known.txt</c>.</summary>
public static class StatusKnownFile {
  /// <summary>The known findings of the file: each line is <c>&lt;setup&gt;: &lt;finding&gt;</c>, a tab and the
  /// family lane that empties it; blank lines and lines opening with <c>#</c> are skipped.</summary>
  /// <exception cref="IOException">The file cannot be read.</exception>
  /// <exception cref="FormatException">A line has no tab or no lane after it.</exception>
  public static IReadOnlyDictionary<string, string> Read() =>
    From(
      File.ReadLines(
        Path.Combine(
          RepoPaths.Root,
          "mods",
          "iiex",
          "tests",
          "Rules",
          "Lists",
          "status-known.txt"
        )
      )
    );

  /// <summary>The known findings of <paramref name="lines"/>, as <see cref="Read"/> reads a file.</summary>
  /// <exception cref="FormatException">A line has no tab or no lane after it.</exception>
  public static IReadOnlyDictionary<string, string> From(
    IEnumerable<string> lines
  ) =>
    lines
      .Where(l => l.Length > 0 && l[0] != '#')
      .Select(l =>
        l.Split('\t') is [{ Length: > 0 } finding, { Length: > 0 } lane]
          ? (finding, lane)
          : throw new FormatException($"status-known line needs a lane: {l}")
      )
      .ToDictionary(e => e.finding, e => e.lane);
}
