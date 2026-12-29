namespace ExpandedLib.Industry.Benches;

/// <summary>Why a blank offered to a fastener bench was or was not worked.</summary>
public enum BenchVerdict {
  /// <summary>The press takes it: the blank is consumed and every bundle it is worth leaves at once.</summary>
  Ok,

  /// <summary>No tool is fitted; a bench without one has no work.</summary>
  NoDie,

  /// <summary>The fitted tool has no job for this blank: another bench's tool, or a blank this bench does not take.</summary>
  NoJob,

  /// <summary>A piece is already in work; the bench takes the next one when it is free.</summary>
  Busy,

  /// <summary>The bin has no room for the job's product, so no piece is taken.</summary>
  BinFull,
}

/// <summary>The outcome of offering a blank to a fastener bench.</summary>
/// <param name="Verdict">Whether the press takes it, and why not if it does not.</param>
/// <param name="Job">The job the fitted die matched, or null when none did.</param>
public readonly record struct BenchDecision(
  BenchVerdict Verdict,
  StrokeJob? Job
) {
  public bool Accepted => Verdict == BenchVerdict.Ok;
}

/// <summary>
/// Resolves what happens when a blank is offered to a fastener bench. Pure functions, callable
/// without a world.
/// </summary>
public static class BenchFeed {
  /// <summary>Whether the bench works <paramref name="job"/>; refusals are ordered as the player can
  /// fix them, machine then blank. The run's drive never refuses a press: a weak run slows the stroke
  /// and a stopped one holds it.</summary>
  public static BenchDecision Decide(bool hasDie, StrokeJob? job) {
    if (!hasDie)
      return new BenchDecision(BenchVerdict.NoDie, null);
    if (job == null)
      return new BenchDecision(BenchVerdict.NoJob, null);
    return new BenchDecision(BenchVerdict.Ok, job);
  }
}
