using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace PipesAndPowerExpanded.Tests;

/// <summary>
/// Where a replayed trace departs from its committed text: the tick of the first line that differs,
/// and the sorted names of the fields whose values differ anywhere in the trace. A line whose tick,
/// words or field names differ, or that one side lacks, adds <c>lines</c>; a scene that recorded no
/// trace is <c>unrecorded</c>, from the committed trace's first tick.
/// </summary>
internal sealed record TraceDiff(int FirstTick, string Moved) {
  /// <summary>
  /// The difference, or null when <paramref name="replayed"/> equals
  /// <paramref name="committed"/>. A null <paramref name="replayed"/> is a scene that recorded no trace.
  /// </summary>
  public static TraceDiff? Of(string committed, string? replayed) {
    if (replayed == committed)
      return null;
    string[] was = Lines(committed);
    if (replayed == null)
      return new(was.Skip(1).Select(Tick).FirstOrDefault(), "unrecorded");
    string[] now = Lines(replayed);
    var moved = new SortedSet<string>(StringComparer.Ordinal);
    int? first = null;
    for (int i = 0; i < Math.Max(was.Length, now.Length); i++) {
      string? a = i < was.Length ? was[i] : null;
      string? b = i < now.Length ? now[i] : null;
      if (a == b)
        continue;
      first ??= Tick((a ?? b)!);
      if (a == null || b == null) {
        moved.Add("lines");
        continue;
      }
      var (wordsA, fieldsA) = Parse(a);
      var (wordsB, fieldsB) = Parse(b);
      if (
        wordsA != wordsB
        || !fieldsA.Select(f => f.Key).SequenceEqual(fieldsB.Select(f => f.Key))
      ) {
        moved.Add("lines");
        continue;
      }
      for (int f = 0; f < fieldsA.Count; f++)
        if (fieldsA[f].Value != fieldsB[f].Value)
          moved.Add(fieldsA[f].Key);
    }
    return new(first ?? 0, string.Join(',', moved));
  }

  private static string[] Lines(string text) =>
    text.Split('\n', StringSplitOptions.RemoveEmptyEntries);

  /// <summary>The line's leading tick, or 0 for the header.</summary>
  private static int Tick(string line) =>
    int.TryParse(line.Split(' ')[0], out int tick) ? tick : 0;

  /// <summary>The tick and bare words of a line, and its <c>key=value</c> fields in order.</summary>
  private static (
    string Words,
    List<KeyValuePair<string, string>> Fields
  ) Parse(string line) {
    var words = new List<string>();
    var fields = new List<KeyValuePair<string, string>>();
    foreach (string token in line.Split(' ')) {
      int eq = token.IndexOf('=');
      if (eq < 0)
        words.Add(token);
      else
        fields.Add(new(token[..eq], token[(eq + 1)..]));
    }
    return (string.Join(' ', words), fields);
  }
}

/// <summary>A committed trace replayed by its scene and held to its verdict.</summary>
internal static class TraceReplay {
  public const string Same = "same";

  /// <summary>Runs <paramref name="scene"/> and fails unless the trace <paramref name="trace"/> it
  /// records departs from the committed one from <paramref name="firstTick"/>, in the fields
  /// <paramref name="moved"/> names; with the verdict <see cref="Same"/>, unless it equals it.</summary>
  public static void Holds(
    string trace,
    Action scene,
    string verdict,
    string cause,
    int firstTick,
    string moved
  ) {
    string committed = File.ReadAllText(
      Path.Combine(Trace.Folder(Trace.Owner(trace)), trace + ".trace")
    );
    var (traces, error) = Trace.Record(scene);
    string? replayed = traces.SingleOrDefault(t => t.Name == trace)?.Text;

    TraceDiff? diff = TraceDiff.Of(committed, replayed);

    TraceDiff? expected = verdict == Same ? null : new(firstTick, moved);
    Assert.True(
      expected == diff,
      $"{trace} ({cause}): expected {expected?.ToString() ?? Same}, replayed "
        + $"{diff?.ToString() ?? Same}; scene ended by "
        + (error?.GetType().Name ?? "its last line")
    );
  }

  /// <summary>Fails unless every committed trace of <paramref name="mod"/> has one verdict and one
  /// scene.</summary>
  public static void Covers(
    string mod,
    IEnumerable<string> verdicts,
    IEnumerable<string> scenes
  ) {
    string[] committed =
    [
      .. Directory
        .GetFiles(Trace.Folder(mod), "*.trace")
        .Where(f => !f.EndsWith(".received.trace", StringComparison.Ordinal))
        .Select(f => Path.GetFileNameWithoutExtension(f))
        .Order(StringComparer.Ordinal),
    ];
    Assert.Equal(committed, verdicts.Order(StringComparer.Ordinal));
    Assert.Equal(committed, scenes.Order(StringComparer.Ordinal));
  }
}
