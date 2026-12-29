using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ExpandedLib.Scenarios;

namespace ExpandedLib.DevTools;

/// <summary>A case named <c>SETUP@STEP</c>: the run up to one top-level step, numbered from 1 as the run
/// prints it; a label inside a <c>repeat</c> stands for its top-level step.</summary>
internal static class ScenarioReplay {
  private const char Mark = '@';

  /// <summary><paramref name="name"/> without its step.</summary>
  public static string Setup(string name) => name.Split(Mark)[0];

  /// <summary>The step <paramref name="name"/> ends at, or 0 when it names none.</summary>
  /// <param name="name">The case's name as asked for.</param>
  /// <param name="steps">How many top-level steps the setup has.</param>
  /// <param name="where">The setup's file, for the failure.</param>
  /// <exception cref="SetupFileException">The text after the mark is no step of the setup.</exception>
  public static int StepOf(string name, int steps, SetupJson.Where where) {
    int mark = name.IndexOf(Mark);
    if (mark < 0)
      return 0;
    string label = name[(mark + 1)..];
    return
      int.TryParse(
        label.Split('.')[0],
        NumberStyles.None,
        CultureInfo.InvariantCulture,
        out int step
      )
      && step >= 1
      && step <= steps
      ? step
      : throw where.Fail($"has no step \"{label}\"; it has {steps}.");
  }

  /// <summary>How a replay of <paramref name="at"/> runs <paramref name="steps"/>.</summary>
  /// <returns><c>ServerBefore</c>: how many leading steps the server does, up to the last <c>place</c>
  /// at or before the step, or all but the step when none places. <c>End</c>: how many steps run, the step
  /// and the <c>expect</c>s right after it.</returns>
  public static (int ServerBefore, int End) Span(
    IReadOnlyList<SetupStep> steps,
    int at
  ) {
    int from = at - 1;
    for (int i = at - 1; i >= 0; i--)
      if (steps[i].Kind == "place") {
        from = i;
        break;
      }
    int end = at;
    while (end < steps.Count && steps[end].Kind == "expect")
      end++;
    return (from, end);
  }

  /// <summary>The tests of the <c>expect</c>s right after step <paramref name="index"/>, from 0; empty
  /// when one of them holds no test that can be asked early.</summary>
  public static IReadOnlyList<ReadingTest> After(
    IReadOnlyList<SetupStep> steps,
    int index
  ) {
    SetupStep[] expects =
    [
      .. steps.Skip(index + 1).TakeWhile(s => s.Kind == "expect"),
    ];
    return expects.Any(s => s.Tests.Count == 0)
      ? []
      : [.. expects.SelectMany(s => s.Tests)];
  }

  /// <summary>Whether every test holds; false where one cannot be read yet.</summary>
  public static bool Holds(
    IReadOnlyList<ReadingTest> tests,
    ReadingContext reading
  ) {
    try {
      return tests.All(t => t.Holds(reading));
    } catch (SetupReadingException) {
      return false;
    }
  }
}
