using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.BlockStructures.Forming;

/// <summary>The <c>padwork</c> work schema, the jobs of the belly helve's pad (<see cref="MachineKey"/>): one item is
/// laid as voxels and either forged into a box or broken into chunks.</summary>
/// <remarks>Keys of a job's <c>work</c> block, in voxels of the 16 x 6 x 16 pad, a box being
/// <c>[x1, y1, z1, x2, y2, z2]</c> with the second corner excluded:
/// <list type="bullet">
/// <item><c>lay</c>: <c>"ball"</c> for a loose puddled ball, or a list of boxes of metal.</item>
/// <item><c>form</c>: the box on layer 0 the metal is forged into, holding as many voxels as are laid. The job makes
/// one output stack and no byproducts.</item>
/// <item><c>break</c>: instead of <c>form</c>, the voxels in one chunk, a divisor of the laid ones. Each chunk pays an
/// output, the last on the pad the byproduct if any, else one more. The output's quantity counts those paid.</item>
/// <item><c>grade</c>: beside <c>form</c>, <c>one</c> (default) for grade 1, <c>raise</c> one above the laid.</item>
/// <item><c>recipe</c>: optional code of the smithing recipe that does the same work on an anvil.</item>
/// </list>
/// <c>needs.temperature</c> is the least heat to lay and strike; at 0, half the melting point forged, any broken.
/// </remarks>
public sealed class PadworkSchema : IJobWorkSchema {
  /// <summary>The schema's <see cref="Id"/>.</summary>
  public const string SchemaId = "padwork";

  /// <summary>The <see cref="JobMachine.Key"/> the belly helve's pad takes its jobs from.</summary>
  public const string MachineKey = "iiex:bellyhelve";

  private const string Ball = "ball";
  private const string Raise = "raise";
  private static readonly int[] Grid = [16, 6, 16];
  private static readonly string[] WorkKeys =
  [
    "lay",
    "form",
    "break",
    "grade",
    "recipe",
  ];

  /// <inheritdoc />
  public string Id => SchemaId;

  /// <inheritdoc />
  public IReadOnlyList<string> Reads { get; } = ["needs.temperature"];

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
    if (job.Inputs is not [{ Type: "item", Quantity: 1 }])
      return ("inputs", "the pad takes one item");
    if (job.Outputs is not [{ Type: "item" } product])
      return ("outputs", "the pad makes one kind of item");
    if (job.Work?.Token is not JObject work)
      return ("work", "is missing");
    if (
      work.Properties().FirstOrDefault(p => !WorkKeys.Contains(p.Name)) is { } unknown
    )
      return (
        $"work.{unknown.Name}",
        $"is not a key of 'work' ({string.Join(", ", WorkKeys)})"
      );

    int laid;
    if (
      work["lay"] is { Type: JTokenType.String } word
      && (string?)word == Ball
    )
      laid = Shingling.BallVoxels;
    else if (
      work["lay"] is JArray { Count: > 0 } boxes
      && boxes.All(b => Box(b) != null)
    )
      laid = PadJob.Cells(boxes.Select(b => Box(b)!)).Count();
    else
      return ("work.lay", "is neither \"ball\" nor a list of boxes on the pad");

    if (work["form"] == null == (work["break"] == null))
      return ("work.form", "one of 'form' and 'break' is needed");
    if (work["recipe"] is { } recipe && recipe.Type != JTokenType.String)
      return ("work.recipe", "is not a text");

    if (work["form"] is { } form) {
      if (Box(form) is not [var x1, 0, var z1, var x2, var y2, var z2])
        return ("work.form", "is not a box on layer 0 of the pad");
      if ((x2 - x1) * y2 * (z2 - z1) != laid)
        return ("work.form", $"does not hold the {laid} voxels laid");
      if (job.Byproducts.Length > 0)
        return ("byproducts", "a forged piece sheds nothing");
      if (
        work["grade"] is { } grade
        && !(
          grade.Type == JTokenType.String && (string?)grade is "one" or Raise
        )
      )
        return ("work.grade", "is not one of one, raise");
      return (null, null);
    }

    if (work["grade"] != null)
      return ("work.grade", "is read only beside 'form'");
    int chunk = work["break"] is { } size
      ? JobLoader.WholeNumber(size) ?? 0
      : 0;
    if (chunk < 1 || laid % chunk != 0)
      return ("work.break", $"does not divide the {laid} voxels laid");
    if (job.Byproducts is not ([] or [{ Type: "item" }]))
      return ("byproducts", "a broken piece sheds one kind of item at most");
    int paid = laid / chunk - job.Byproducts.Length;
    return product.Quantity == paid
      ? (null, null)
      : ("outputs[0].quantity", $"the pad pays {paid}");
  }

  // The six numbers of a box that lies on the pad; null otherwise.
  private static int[]? Box(JToken token) {
    if (
      token is not JArray { Count: 6 } list
      || list.Any(n => JobLoader.WholeNumber(n) == null)
    )
      return null;
    int[] box = [.. list.Select(n => JobLoader.WholeNumber(n)!.Value)];
    for (int axis = 0; axis < 3; axis++)
      if (
        box[axis] < 0
        || box[axis] >= box[axis + 3]
        || box[axis + 3] > Grid[axis]
      )
        return null;
    return box;
  }

  /// <summary>Always 0: the helve's blows are not steps a player makes.</summary>
  public int Steps(Job job) => 0;

  /// <summary>Takes nothing over: the pad reads its jobs from the registry.</summary>
  public void Accept(JobMachine machine, IReadOnlyList<Job> jobs) { }

  /// <summary>The jobs that take the piece of an earlier job: the same code, ignoring case, or a named piece a
  /// wildcard of the other matches.</summary>
  public IReadOnlyList<(Job First, Job Later)> Clashes(
    JobMachine machine,
    IReadOnlyList<Job> jobs
  ) =>
    [
      .. jobs.SelectMany(
        (later, i) =>
          jobs.Take(i)
            .Where(first => Overlap(first.Piece, later.Piece))
            .Take(1)
            .Select(first => (first, later))
      ),
    ];

  private static bool Overlap(JobStack a, JobStack b) =>
    string.Equals(a.Code, b.Code, StringComparison.OrdinalIgnoreCase)
    || !b.Code.Contains('*') && PadJob.Takes(a, b.Code)
    || !a.Code.Contains('*') && PadJob.Takes(b, a.Code);

  /// <summary>False: the anvil's smithing recipes word this work.</summary>
  public bool PrintsJobs => false;

  /// <summary>False: the anvil's smithing recipes bill this work.</summary>
  public bool BillsJobs => false;
}

/// <summary>A <see cref="PadworkSchema"/> job as the pad works it.</summary>
/// <param name="Job">The job, accepted by the schema.</param>
internal sealed record PadJob(Job Job) {
  private JObject Work => (JObject)Job.Work!.Token;

  /// <summary>Whether the piece is laid as a loose ball.</summary>
  public bool IsBall => Work["lay"]!.Type == JTokenType.String;

  /// <summary>The metal voxels a piece that is no ball is laid as.</summary>
  public IEnumerable<(int X, int Y, int Z)> LaidCells =>
    Cells(Work["lay"]!.Select(b => b.Select(n => (int)n).ToArray()));

  /// <summary>The box the metal is forged into; null for a piece that is broken.</summary>
  public Shingling.FormBox? Form =>
    Work["form"] is { } f
      ? new(
        (int)f[0]!,
        (int)f[2]!,
        (int)f[3]! - (int)f[0]!,
        (int)f[5]! - (int)f[2]!,
        (int)f[4]!
      )
      : null;

  /// <summary>Voxels in one chunk of a broken piece; 0 for a forged one.</summary>
  public int Break => (int?)Work["break"] ?? 0;

  /// <summary>Whether the product stands one grade above the laid piece.</summary>
  public bool RaisesGrade => (string?)Work["grade"] == "raise";

  public static IEnumerable<(int X, int Y, int Z)> Cells(
    IEnumerable<int[]> boxes
  ) =>
    boxes
      .SelectMany(b =>
        from x in Enumerable.Range(b[0], b[3] - b[0])
        from y in Enumerable.Range(b[1], b[4] - b[1])
        from z in Enumerable.Range(b[2], b[5] - b[2])
        select (x, y, z)
      )
      .Distinct();

  public static bool Takes(JobStack piece, string code) =>
    WildcardUtil.Match(
      new AssetLocation(piece.Code),
      new AssetLocation(code),
      piece.AllowedVariants
    );

  /// <summary>The first job of the pad that takes <paramref name="piece"/>; null for none, and for a block, which the
  /// pad never takes.</summary>
  public static PadJob? Taking(JobRegistry jobs, CollectibleObject? piece) =>
    piece is Item ? For(jobs, piece.Code?.ToString()) : null;

  /// <summary>The first job of the pad that takes the item <paramref name="code"/> names; null for none.</summary>
  public static PadJob? For(JobRegistry jobs, string? code) =>
    code != null
    && jobs.JobsOf(PadworkSchema.MachineKey)
      .FirstOrDefault(j => Takes(j.Piece, code))
      is { } job
      ? new(job)
      : null;
}
