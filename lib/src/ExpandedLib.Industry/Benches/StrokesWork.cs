using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Industry.Benches;

/// <summary>
/// The <c>strokes</c> work schema, the jobs of a stroke bench: one item goes in and one kind comes out after a count of
/// strokes. Machines read the jobs through <see cref="StrokeJobs"/>.
/// </summary>
/// <remarks>Every key of a job's <c>work</c> block is optional, and so is the block: <c>strokes</c> (whole, at least 1,
/// 1 when absent), <c>stage</c> (the gauge the input must be at, above 0; absent for a whole item), <c>family</c> (the
/// roll set branch of a staged job), <c>stocksPerPile</c> (whole, at least 1, 1 when absent) and <c>cut</c> (what a
/// stroke does: <c>kind</c> as <see cref="BenchCut.Kind"/>, then <c>widthVx</c>, <c>depthVx</c>, <c>travelVx</c>,
/// <c>ratio</c> and <c>volumeVx3</c>, none below 0).</remarks>
public sealed class StrokesWork : IJobWorkSchema {
  /// <summary>The schema's <see cref="Id"/>.</summary>
  public const string SchemaId = "strokes";

  private static readonly string[] WorkKeys =
  [
    "strokes",
    "stage",
    "family",
    "stocksPerPile",
    "cut",
  ];
  private static readonly string[] CutKeys =
  [
    "kind",
    "widthVx",
    "depthVx",
    "travelVx",
    "ratio",
    "volumeVx3",
  ];
  private static readonly string[] Kinds =
  [
    BenchCut.CutKind,
    BenchCut.UpsetKind,
    BenchCut.ThreadKind,
  ];

  /// <inheritdoc />
  public string Id => SchemaId;

  /// <inheritdoc />
  public IReadOnlyList<string> Reads { get; } =
  ["needs.tool", "needs.tier", "needs.torque", "show.help"];

  /// <inheritdoc />
  public bool Check(
    Job job,
    JobMachine machine,
    out string? field,
    out string? error
  ) {
    (field, error) = Fault(job);
    return error == null;
  }

  private static (string? Field, string? Error) Fault(Job job) {
    if (job.Inputs is not [{ IsMetal: false } piece])
      return ("inputs", "strokes work one item or block");
    if (piece.Code.Contains('*'))
      return (
        "inputs[0].code",
        $"'{piece.Code}' is a wildcard, which strokes do not work"
      );
    if (job.Outputs is not [{ IsMetal: false }])
      return ("outputs", "strokes make one item or block");
    if (job.Byproducts.Length > 0)
      return ("byproducts", "strokes shed nothing");
    if (job.Work?.Token is not JObject work)
      return (null, null);
    if (Unknown(work, WorkKeys) is { } key)
      return (
        $"work.{key}",
        $"is not a key of 'work' ({string.Join(", ", WorkKeys)}){NameHints.DidYouMean(key, WorkKeys)}"
      );
    foreach (string count in (string[])["strokes", "stocksPerPile"])
      if (work[count] is { } whole && !(JobLoader.WholeNumber(whole) >= 1))
        return (
          $"work.{count}",
          JobLoader.TooLarge(whole) ?? "is not a whole number of at least 1"
        );
    if (
      work["stage"] is { } stage
      && !(JobLoader.Number(stage) && (float)stage > 0f)
    )
      return ("work.stage", "is not a number above 0");
    if (work["family"] is { } family) {
      if (
        family.Type != JTokenType.String
        || string.IsNullOrWhiteSpace((string?)family)
      )
        return ("work.family", "is not a text");
      if (work["stage"] == null)
        return ("work.family", "is read only beside 'stage'");
    }
    return work["cut"] is { } cut ? CutFault(cut) : (null, null);
  }

  private static (string? Field, string? Error) CutFault(JToken token) {
    if (token is not JObject cut)
      return ("work.cut", "is not an object");
    if (Unknown(cut, CutKeys) is { } key)
      return (
        $"work.cut.{key}",
        $"is not a key of a cut ({string.Join(", ", CutKeys)}){NameHints.DidYouMean(key, CutKeys)}"
      );
    if (cut["kind"] is not { Type: JTokenType.String } kind)
      return ("work.cut.kind", "is missing");
    if (!Kinds.Contains((string)kind!))
      return (
        "work.cut.kind",
        $"'{kind}' is not one of {string.Join(", ", Kinds)}{NameHints.DidYouMean((string)kind!, Kinds)}"
      );
    foreach (string figure in CutKeys.Skip(1))
      if (
        cut[figure] is { } value
        && !(JobLoader.Number(value) && (float)value >= 0f)
      )
        return ($"work.cut.{figure}", "is not a number of 0 or more");
    return (null, null);
  }

  private static string? Unknown(JObject node, string[] keys) =>
    node.Properties().FirstOrDefault(p => !keys.Contains(p.Name))?.Name;

  /// <summary>Always 0: a bench's strokes are not steps a player makes.</summary>
  public int Steps(Job job) => 0;

  /// <summary>Takes nothing over: a bench reads its jobs from the registry.</summary>
  public void Accept(JobMachine machine, IReadOnlyList<Job> jobs) { }

  /// <summary>The jobs with the tool, input, stage and family of an earlier job of the machine, codes and families
  /// compared ignoring case.</summary>
  public IReadOnlyList<(Job First, Job Later)> Clashes(
    JobMachine machine,
    IReadOnlyList<Job> jobs
  ) {
    var taken = new List<StrokeJob>();
    var clashes = new List<(Job, Job)>();
    foreach (StrokeJob job in jobs.Select(StrokeJob.Of)) {
      StrokeJob? first = taken.FirstOrDefault(t => SameWork(t, job));
      if (first == null)
        taken.Add(job);
      else
        clashes.Add((first.Job, job.Job));
    }
    return clashes;
  }

  private static bool SameWork(StrokeJob a, StrokeJob b) =>
    Same(a.Job.Needs.Tool, b.Job.Needs.Tool)
    && Same(a.Input, b.Input)
    && Same(a.Family, b.Family)
    && (
      a.Stage is { } one && b.Stage is { } other
        ? ProcessRoute.SameThickness(one, other)
        : a.Stage == b.Stage
    );

  private static bool Same(string? a, string? b) =>
    string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

  /// <summary>True for a staged job: the gauge is not told on an item's tooltip.</summary>
  public bool HandbookOnly(Job job) => StrokeJob.Of(job).Stage != null;

  /// <summary>True: a bill keeps the bench.</summary>
  public bool BillsMachine => true;
}
