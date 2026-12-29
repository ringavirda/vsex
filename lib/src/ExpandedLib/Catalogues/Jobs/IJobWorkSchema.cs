using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Catalogues;

/// <summary>
/// Checks the <see cref="Job.Work"/> block of the jobs of the machines that name it, and tells the shared readers how
/// many steps a job has. One schema per kind of work: hand steps, a cut profile, strokes.
/// </summary>
public interface IJobWorkSchema {
  /// <summary>The id a <see cref="JobMachine.Work"/> names.</summary>
  string Id { get; }

  /// <summary>The optional envelope fields the machine reads, such as <c>show.seat</c> or <c>needs.tier</c>; a job that
  /// sets another is refused.</summary>
  IReadOnlyList<string> Reads { get; }

  /// <summary>Checks a job's work block.</summary>
  /// <param name="job">The job, its envelope already checked.</param>
  /// <param name="machine">The job's machine, whose <see cref="JobMachine.Data"/> the schema may read.</param>
  /// <param name="field">The field at fault, as a path from the file's root; null when it is accepted.</param>
  /// <param name="error">Why the block is refused; null when it is accepted.</param>
  /// <returns>True when the block is valid for this schema.</returns>
  bool Check(Job job, JobMachine machine, out string? field, out string? error);

  /// <summary>Checks the <see cref="JobMachine.Data"/> of a machine that names this schema, when it is declared. The
  /// default accepts any.</summary>
  /// <param name="machine">The machine.</param>
  /// <param name="field">The field at fault, as a path from the file's root; null when it is accepted.</param>
  /// <param name="error">Why the machine is refused; null when it is accepted.</param>
  /// <returns>True when the data is valid for this schema.</returns>
  bool CheckMachine(JobMachine machine, out string? field, out string? error) {
    (field, error) = (null, null);
    return true;
  }

  /// <summary>How many steps the job's work takes, for the process lines; 0 when the work has no steps.</summary>
  int Steps(Job job);

  /// <summary>Hands the accepted jobs of one machine to whatever runs them, after every job has loaded, and again
  /// whenever the machine gains a job.</summary>
  /// <param name="machine">The machine.</param>
  /// <param name="jobs">All its accepted jobs, in load order, those of earlier calls included.</param>
  void Accept(JobMachine machine, IReadOnlyList<Job> jobs);

  /// <summary>The jobs of one machine that claim what an earlier one already takes; <see cref="JobLoader"/> names each
  /// pair by its files and the earlier job is the one that works. None unless the schema says otherwise.</summary>
  /// <param name="machine">The machine.</param>
  /// <param name="jobs">Its accepted jobs, in load order.</param>
  /// <returns>Each later job with the first one it clashes with.</returns>
  IReadOnlyList<(Job First, Job Later)> Clashes(
    JobMachine machine,
    IReadOnlyList<Job> jobs
  ) => [];

  /// <summary>The field at fault and the words of one clash <see cref="Clashes"/> found, which
  /// <see cref="JobLoader"/> puts after "clashes with" and the earlier job's file. <c>inputs</c> and "which works the
  /// same piece" unless the schema says otherwise.</summary>
  /// <param name="first">The job that works.</param>
  /// <param name="later">The job reported.</param>
  (string Field, string Text) ClashReport(Job first, Job later) =>
    ("inputs", "which works the same piece");

  /// <summary>Whether the job's process line belongs to the handbook alone, not to an item's tooltip; false unless the
  /// schema says otherwise.</summary>
  /// <param name="job">An accepted job.</param>
  bool HandbookOnly(Job job) => false;

  /// <summary>Whether a bill keeps the machine's first block beside the inputs of each job; false unless the schema
  /// says otherwise.</summary>
  bool BillsMachine => false;

  /// <summary>Whether <see cref="JobTextSource"/> prints a line per job; false when another source of the process text
  /// words these jobs, and then a bill lists their edges after the other jobs'. True unless the schema says
  /// otherwise.</summary>
  bool PrintsJobs => true;

  /// <summary>Whether a bill takes its edges from these jobs; false when another bill source covers what they make.
  /// True unless the schema says otherwise.</summary>
  bool BillsJobs => true;
}

// A work schema that also holds each job read from a file to the loaded world.
internal interface IJobWorldAudit {
  // One line per finding, each opening with the field.
  IEnumerable<string> Audit(Job job, IWorldAccessor world);
}

// A work schema that words and bills its accepted jobs itself, in place of a line and an edge per job.
internal interface IJobWorkWords {
  // The process edges of the schema's jobs in `registry`.
  IEnumerable<ProcessEdge> Text(JobRegistry registry, IWorldAccessor world);

  // Their bill edges, listed before those of the other jobs.
  IEnumerable<BillEdge> Bills(JobRegistry registry, IWorldAccessor world);
}

// The schemas of the registry's machines that word their own jobs, each once.
internal static class JobWorkWords {
  internal static IEnumerable<IJobWorkWords> Of(JobRegistry registry) =>
    registry
      .Machines.Select(m => registry.Schema(m.Work))
      .OfType<IJobWorkWords>()
      .Distinct();
}

/// <summary>
/// Hand-tool steps worked on a seated piece: the <c>steps</c>, <c>chips</c> and <c>teeth</c> of a craft sequence. Each
/// accepted job becomes the <see cref="CraftSequence"/> its machine runs, filed under its id and every alias, with the
/// job's byproducts.
/// </summary>
/// <param name="sequences">The registry the sequences are filed in; <see cref="CraftSequenceRegistry.Shared"/> when
/// null.</param>
public sealed class CraftStepsWork(CraftSequenceRegistry? sequences = null)
  : IJobWorkSchema {
  /// <summary>The schema's <see cref="Id"/>.</summary>
  public const string SchemaId = "craftsteps";

  /// <summary>The key of a machine's <see cref="JobMachine.Data"/> with the most pieces one job may take, all of one
  /// input; 1 when absent.</summary>
  public const string PiecesKey = "pieces";

  /// <summary>The key of a machine's <see cref="JobMachine.Data"/> that is true for a machine worked by blows alone:
  /// its jobs count every step in <c>hits</c> and have no byproducts; false when absent.</summary>
  public const string BlowsKey = "blows";

  private static readonly HashSet<string> WorkKeys =
  [
    "steps",
    "chips",
    "teeth",
  ];
  private static readonly HashSet<string> StepKeys =
  [
    "tool",
    "offhand",
    "hits",
    "seconds",
    "at",
    "help",
    "animation",
    "sound",
    "uses",
    "draws",
    "cuts",
    "shape",
  ];

  /// <inheritdoc />
  public string Id => SchemaId;

  /// <inheritdoc />
  public IReadOnlyList<string> Reads { get; } =
  ["show.seat", "show.pose", "show.turned", "show.boxes", "show.help"];

  /// <inheritdoc />
  public bool Check(
    Job job,
    JobMachine machine,
    out string? field,
    out string? error
  ) {
    (field, error) = Fault(job, machine);
    return error == null;
  }

  private static (string? Field, string? Error) Fault(
    Job job,
    JobMachine machine
  ) {
    if (
      machine.Data?[PiecesKey] is { } pieces
      && !CraftSequenceSet.Finite(pieces)
    )
      return (
        "machine",
        $"{machine.Key} has a 'data.{PiecesKey}' that is not a count"
      );
    int most = machine.Data?[PiecesKey].AsInt(1) ?? 1;
    if (job.Inputs is not [{ IsMetal: false } piece] || piece.Quantity > most)
      return (
        "inputs",
        $"hand steps work one item or block, a quantity of {(most > 1 ? "1 to " : "")}{most}"
      );
    if (machine.Seats.Count == 0 && job.Show.Drawn is { } drawn)
      return (
        $"show.{drawn}",
        $"{machine.Key} has no seats, so it does not read it"
      );
    if (job.Outputs is not [{ IsMetal: false }])
      return ("outputs", "hand steps make one item or block");
    if (Array.FindIndex(job.Byproducts, b => b.IsMetal) is >= 0 and var shed)
      return ($"byproducts[{shed}].type", "hand steps shed no molten metal");
    bool blows = machine.Data?[BlowsKey].AsBool() ?? false;
    if (blows && job.Byproducts.Length > 0)
      return (
        "byproducts",
        $"{machine.Key} is worked by blows, which shed nothing"
      );
    if (job.Work?.Token is not JObject work)
      return ("work", "is missing; it holds the steps");
    if (
      work.Properties().FirstOrDefault(p => !WorkKeys.Contains(p.Name)) is { } unknown
    )
      return (
        $"work.{unknown.Name}",
        $"is not a key of 'work' ({string.Join(", ", WorkKeys)}){NameHints.DidYouMean(unknown.Name, WorkKeys)}"
      );
    if (work["steps"] is not JArray { Count: > 0 } steps)
      return ("work.steps", "is not a list of at least one step");
    for (int i = 0; i < steps.Count; i++) {
      if (steps[i] is not JObject step)
        return ($"work.steps[{i}]", "is not an object");
      if (
        step.Properties().FirstOrDefault(p => !StepKeys.Contains(p.Name)) is { } odd
      )
        return (
          $"work.steps[{i}].{odd.Name}",
          $"is not a key of a step ({string.Join(", ", StepKeys)}){NameHints.DidYouMean(odd.Name, StepKeys)}"
        );
      if (blows && step.ContainsKey("seconds"))
        return (
          $"work.steps[{i}].seconds",
          $"{machine.Key} is worked by blows, which count 'hits' only"
        );
      var alone = (JObject)work.DeepClone();
      alone["steps"] = new JArray(step);
      if (
        !Sequence(
          job with {
            Work = new JsonObject(alone),
          },
          job.Id,
          out _,
          out string? error
        )
      )
        return ($"work.steps[{i}]", Bare(job, error));
    }
    return Sequence(job, job.Id, out _, out string? whole)
      ? (null, null)
      : ("work", Bare(job, whole));
  }

  private static string? Bare(Job job, string? error) =>
    error?.StartsWith(job.Machine + ": ") == true
      ? error[(job.Machine.Length + 2)..]
      : error;

  /// <inheritdoc />
  public int Steps(Job job) => job.Work?["steps"].AsArray()?.Length ?? 0;

  /// <inheritdoc />
  public void Accept(JobMachine machine, IReadOnlyList<Job> jobs) {
    var filed = new List<CraftSequence>();
    foreach (Job job in jobs)
      foreach (string key in (string[])[job.Id, .. job.Aliases])
        if (Sequence(job, key, out CraftSequence? sequence, out _))
          filed.Add(sequence!);
    (sequences ?? CraftSequenceRegistry.Shared).Contribute(
      new CraftSequenceSet(
        CraftSequenceSet.CurrentSchema,
        machine.Key,
        [.. filed]
      )
    );
  }

  // The tool and offhand codes of the steps of a job's work block; empty for another kind of work.
  internal static IEnumerable<string?> Tools(Job job) =>
    (job.Work?.Token?["steps"] as JArray ?? [])
      .OfType<JObject>()
      .SelectMany(s => new[] { (string?)s["tool"], (string?)s["offhand"] });

  /// <summary>The craft sequence a job's work stands for, filed under <paramref name="key"/>.</summary>
  /// <param name="job">The job.</param>
  /// <param name="key">The key the sequence is filed under: the job's id or an alias.</param>
  /// <param name="sequence">The sequence; null on failure.</param>
  /// <param name="error">Why the work is refused; null on success.</param>
  public static bool Sequence(
    Job job,
    string key,
    out CraftSequence? sequence,
    out string? error
  ) {
    var node = (JObject?)job.Work?.Token?.DeepClone() ?? [];
    node["byproducts"] = new JArray(
      job.Byproducts.Select(b => new JObject {
        ["type"] = b.Type,
        ["code"] = b.Code,
        ["quantity"] = b.Quantity,
      })
    );
    return CraftSequenceSet.TryParseSequence(
      job.Machine,
      key,
      new JsonObject(node),
      out sequence,
      out error
    );
  }
}
