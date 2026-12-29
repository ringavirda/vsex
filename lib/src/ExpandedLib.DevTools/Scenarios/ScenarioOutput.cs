using System;
using System.Collections.Generic;
using System.Globalization;
using Vintagestory.API.MathTools;

namespace ExpandedLib.DevTools;

/// <summary>The fixed English lines a run logs; the exmod tool parses them.</summary>
internal static class ScenarioOutput {
  public const string Prefix = "[scenario]";

  public static string Run(
    int scenarios,
    int cases,
    double budgetSeconds,
    string gameVersion
  ) =>
    $"{Prefix} run: {scenarios} scenario(s), {cases} case(s), budget {Seconds(Math.Ceiling(budgetSeconds), 0)} s, game {gameVersion}";

  /// <summary>The case's plot origin, absolute.</summary>
  public static string Case(string name, BlockPos origin) =>
    $"{Prefix} case {name} plot {origin.X} {origin.Y} {origin.Z}";

  public static string StepOk(
    string label,
    string kind,
    string what,
    string? value
  ) =>
    $"{Prefix}   {label} {kind} {what} ok"
    + (value == null ? "" : $": {value}");

  /// <summary>Whether <paramref name="line"/> is a <see cref="StepOk"/> line: a step line that
  /// neither failed nor is a detail line.</summary>
  public static bool IsStepOk(string line) =>
    line.StartsWith($"{Prefix}   ")
    && !line.StartsWith($"{Prefix}   | ")
    && !line.Contains(" FAIL: ")
    && (line.EndsWith(" ok") || line.Contains(" ok: "));

  public static string StepFail(
    string label,
    string kind,
    string what,
    string reason
  ) => $"{Prefix}   {label} {kind} {what} FAIL: {reason}";

  public static string Skipped(string label, string kind, string what) =>
    $"{Prefix}   {label} {kind} {what} skipped";

  public static string Detail(string line) =>
    $"{Prefix}   | {line.Replace('\r', ' ').Replace('\n', ' ')}";

  /// <summary>The detail line of an act the server did in place of the client's hand.</summary>
  public static string NotByHand(
    string label,
    string kind,
    string what,
    string reason
  ) => Detail($"not by hand {label} {kind} {what}: {reason}");

  /// <summary>How many acts of a run under the client's hand the server did instead.</summary>
  public static string NotByHand(int acts) =>
    $"{Prefix} not by hand: {acts} act(s)";

  /// <summary>The first line of a run from a checkpoint.</summary>
  /// <param name="age">How old the checkpoint's world is.</param>
  /// <param name="built">The mods whose files differ from the ones the checkpoint was made with.</param>
  public static string From(
    string name,
    int step,
    TimeSpan age,
    IReadOnlyList<string> built
  ) =>
    $"{Prefix} from step {step} of {name}, world {Seconds(age.TotalMinutes, 0)} min old"
    + (built.Count == 0 ? "" : $", built since: {string.Join(", ", built)}");

  /// <summary><paramref name="line"/>, a pass, fail or done line, as a run from step
  /// <paramref name="step"/> prints it, which no reader of whole runs takes for a result; a whole run's
  /// (<paramref name="step"/> 0) is left as it is.</summary>
  public static string Partial(string line, int step) =>
    step == 0
      ? line
      : $"{Prefix} from step {step}: {line[(Prefix.Length + 1)..]}";

  public static string Checkpoint(int step, double seconds, long bytes) =>
    $"{Prefix} checkpoint before step {step}: {Seconds(seconds, 2)} s, {Megabytes(bytes)}";

  /// <summary>The line at a case's end that says what its checkpoints cost.</summary>
  /// <param name="written">How many were written.</param>
  /// <param name="seconds">Real seconds of one, on average.</param>
  /// <param name="bytes">Size of the last one's world.</param>
  /// <param name="interval">Seconds from one to the next, as the last one's cost left it.</param>
  public static string Checkpoints(
    int written,
    double seconds,
    long bytes,
    double interval
  ) =>
    $"{Prefix} checkpoints: {written} written, {Seconds(seconds, 2)} s a save, {Megabytes(bytes)} a copy, one each {Seconds(interval, 0)} s";

  public static string NoCheckpoint(int step, string reason) =>
    $"{Prefix} no checkpoint before step {step}: {reason}";

  public static string Pass(string name, double seconds) =>
    $"{Prefix} pass {name} ({Seconds(seconds)} s)";

  public static string Fail(
    string name,
    string step,
    string suspect,
    double seconds
  ) =>
    $"{Prefix} fail {name} step {step} suspect {suspect} ({Seconds(seconds)} s)";

  public static string Error(string name, string reason) =>
    $"{Prefix} error {name}: {reason}";

  public static string Done(int run, int passed, int failed) =>
    $"{Prefix} done: {run} case(s) run, {passed} passed, {failed} failed.";

  /// <summary>The line as chat shows it: angle brackets escaped, since chat's markup cuts a
  /// line at one.</summary>
  public static string ForChat(string line) =>
    line.Replace("<", "&lt;").Replace(">", "&gt;");

  private static string Megabytes(long bytes) =>
    $"{Seconds(bytes / 1048576.0)} MB";

  private static string Seconds(double value, int digits = 1) =>
    value.ToString("F" + digits, CultureInfo.InvariantCulture);
}
