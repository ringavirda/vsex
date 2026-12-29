using System;
using ExpandedLib.Catalogues;

namespace ExpandedLib.Industry.Benches;

/// <summary>
/// A job of the <see cref="StrokesWork"/> schema as a stroke bench reads it. A staged job crops and the input survives;
/// a whole-item job converts and it does not.
/// </summary>
/// <param name="Input">Item code the bench takes.</param>
/// <param name="InputCount">Pieces of <paramref name="Input"/> the job waits for, at least one.</param>
/// <param name="Output">Item code it yields.</param>
/// <param name="Count">How many of the output the input is worth, at least one.</param>
/// <param name="Stage">Gauge in voxels the input must be at, or null when the whole item is the input.</param>
/// <param name="Family">Branch the input must be on, for a staged job at a fork.</param>
/// <param name="MinTorque">Drive torque the job needs, N m; 0 when it is not gated.</param>
/// <param name="MinTier">Least tier of the tool the job needs; 0 when any will do.</param>
/// <param name="Strokes">Strokes the bench makes on a piece before the job completes, at least one.</param>
/// <param name="StocksPerPile">Stock pieces whose strokes make one pile of the output, at least one.</param>
/// <param name="Cut">What one stroke does to the piece; null when the job names none.</param>
/// <param name="Job">The job the view reads.</param>
public sealed record StrokeJob(
  string Input,
  int InputCount,
  string Output,
  int Count,
  float? Stage,
  string? Family,
  float MinTorque,
  int MinTier,
  int Strokes,
  int StocksPerPile,
  BenchCut? Cut,
  Job Job
) {
  /// <summary>The view of <paramref name="job"/>, a job <see cref="StrokesWork"/> accepted.</summary>
  public static StrokeJob Of(Job job) =>
    new(
      job.Piece.Code,
      job.Piece.Quantity,
      job.Product.Code,
      job.Product.Quantity,
      job.Work?["stage"] is { Exists: true } stage ? stage.AsFloat() : null,
      job.Work?["family"].AsString(),
      job.Needs.Torque,
      job.Needs.Tier,
      job.Work?["strokes"].AsInt(1) ?? 1,
      job.Work?["stocksPerPile"].AsInt(1) ?? 1,
      BenchCut.TryRead(job.Work?["cut"]),
      job
    );

  /// <summary>Whether this job is the one for a piece of <paramref name="input"/> at <paramref name="stage"/> on
  /// <paramref name="family"/>. A whole-item job reads neither the stage nor the family.</summary>
  public bool Matches(string input, float? stage, string? family) {
    if (!string.Equals(Input, input, StringComparison.OrdinalIgnoreCase))
      return false;
    if (Stage == null)
      return true;
    return stage != null
      && ProcessRoute.SameThickness(Stage.Value, stage.Value)
      && string.Equals(Family, family, StringComparison.OrdinalIgnoreCase);
  }
}
