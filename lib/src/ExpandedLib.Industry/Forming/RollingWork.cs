using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Industry.Forming;

/// <summary>
/// The <c>rolling</c> work schema, the jobs of a rolling mill: one stock piece goes in, one kind comes out after a count
/// of passes under one roll set branch. The mill itself runs the stage route and the roll set, not these jobs; they say
/// what a piece can become.
/// </summary>
/// <remarks>A job's <c>work</c> block holds exactly <c>setFamily</c> (the roll set branch of the stage route),
/// <c>from</c> (the stock's gauge in voxels, above 0), <c>to</c> (the finished gauge in voxels, above 0 and at most
/// <c>from</c>) and <c>feeds</c> (whole, at least 1: how often the piece goes through the rolls). Its jobs get no line
/// from <see cref="JobTextSource"/>.</remarks>
public sealed class RollingWork : IJobWorkSchema {
  /// <summary>The schema's <see cref="Id"/>.</summary>
  public const string SchemaId = "rolling";

  /// <summary>The work key of the roll set branch.</summary>
  public const string SetFamilyKey = "setFamily";

  /// <summary>The work key of the stock's gauge, in voxels.</summary>
  public const string FromKey = "from";

  /// <summary>The work key of the finished gauge, in voxels.</summary>
  public const string ToKey = "to";

  /// <summary>The work key of the count of passes through the rolls.</summary>
  public const string FeedsKey = "feeds";

  /// <summary>How often a piece goes through one gap that is narrower than the stock it was fed as.</summary>
  public const int FeedsPerGap = 2;

  private static readonly string[] WorkKeys =
  [
    SetFamilyKey,
    FromKey,
    ToKey,
    FeedsKey,
  ];

  /// <summary>How often a piece of <paramref name="form"/> goes through a gap: once when the gap is the form's own
  /// gauge, else <see cref="FeedsPerGap"/>.</summary>
  /// <param name="form">The stock form.</param>
  /// <param name="gap">The gap between the rolls, in voxels.</param>
  public static int FeedsAt(StockForm form, float gap) =>
    ProcessRoute.SameThickness(form.BaseThickness, gap) ? 1 : FeedsPerGap;

  /// <inheritdoc />
  public string Id => SchemaId;

  /// <inheritdoc />
  public IReadOnlyList<string> Reads { get; } = [];

  /// <inheritdoc />
  public bool PrintsJobs => false;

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
    if (job.Inputs is not [{ IsMetal: false, Quantity: 1 }])
      return ("inputs", "a mill rolls one piece");
    if (job.Outputs is not [{ IsMetal: false }])
      return ("outputs", "a mill makes one item or block");
    if (job.Byproducts.Length > 0)
      return ("byproducts", "rolling sheds nothing");
    if (job.Work?.Token is not JObject work)
      return ("work", "is missing");
    if (
      work.Properties().FirstOrDefault(p => !WorkKeys.Contains(p.Name)) is { } odd
    )
      return (
        $"work.{odd.Name}",
        $"is not a key of 'work' ({string.Join(", ", WorkKeys)}){NameHints.DidYouMean(odd.Name, WorkKeys)}"
      );
    if (
      work[SetFamilyKey] is not { Type: JTokenType.String } family
      || string.IsNullOrWhiteSpace((string?)family)
    )
      return ($"work.{SetFamilyKey}", "is not a text");
    foreach (string gauge in (string[])[FromKey, ToKey])
      if (!(work[gauge] is { } size && Number(size) && (float)size > 0f))
        return ($"work.{gauge}", "is not a number above 0");
    if ((float)work[ToKey]! > (float)work[FromKey]!)
      return ($"work.{ToKey}", $"is thicker than '{FromKey}'");
    if (
      work[FeedsKey] is not { Type: JTokenType.Integer } feeds
      || (int)feeds < 1
    )
      return ($"work.{FeedsKey}", "is not a whole number of at least 1");
    return (null, null);
  }

  private static bool Number(JToken token) =>
    token.Type is JTokenType.Integer or JTokenType.Float;

  /// <inheritdoc />
  public int Steps(Job job) => 0;

  /// <inheritdoc />
  public void Accept(JobMachine machine, IReadOnlyList<Job> jobs) { }
}
