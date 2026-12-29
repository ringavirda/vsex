using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Forming;
using IronIndustryExpanded.Structures.Machines.Shear;
using IronIndustryExpanded.Structures.Machines.Stock;

namespace IronIndustryExpanded.Structures.Machines.RollingMill;

/// <summary>What a stopping point gives.</summary>
public enum MillStopKind {
  /// <summary>The fitted set reaches no stopping point from the piece.</summary>
  None,

  /// <summary>The pass claims the finished item of its stage.</summary>
  Claim,

  /// <summary>The shear has a job for the piece at its gauge.</summary>
  Shear,
}

/// <summary>The next stopping point of a piece on a roll set.</summary>
/// <param name="Kind">What the stop gives, or <see cref="MillStopKind.None"/> when there is none.</param>
/// <param name="Code">The item code of the finished item for a claim, of the shear's product for a shear stop.</param>
/// <param name="Count">Products: one for a claim, the job's count for a shear stop.</param>
/// <param name="Feeds">Feeds from the piece as it stands until it lies at the stop; zero for no stop.</param>
public readonly record struct MillStop(
  MillStopKind Kind,
  string Code,
  int Count,
  int Feeds
) {
  /// <summary>No stopping point.</summary>
  public static readonly MillStop None = new(MillStopKind.None, "", 0, 0);
}

/// <summary>Where a piece stops on a roll set: a stage the mill claims as a finished item, or a gauge the shear has a
/// job for. Pure functions, callable without a world.</summary>
public static class MillStops {
  /// <summary>Feeds after which a walk gives up; no shipped route is near it.</summary>
  public const int FeedLimit = 64;

  /// <summary>The shear's job for <paramref name="piece"/> at its present gauge and roller family, or null.</summary>
  public static StrokeJob? ShearJobAt(JobRegistry jobs, WorkPiece piece) =>
    StrokeJobs.For(
      jobs,
      BlockEntityShear.MachineKey,
      null,
      $"iiex:stock-{piece.Form.Name}",
      piece.Thickness,
      piece.Family
    );

  /// <summary>
  /// The first stop the fitted <paramref name="set"/> brings <paramref name="piece"/> to, found by feeding it through
  /// <see cref="MillFeed.Plan"/> and <see cref="MillFeed.Rolled"/> until a pass claims the stage's item or leaves the
  /// piece at a gauge the shear cuts. The piece's own present gauge is not a stop.
  /// </summary>
  /// <param name="set">The fitted set; null for none.</param>
  /// <param name="routes">The stage catalogue.</param>
  /// <param name="jobs">The jobs, where the shear's are read.</param>
  /// <param name="piece">The piece as it stands.</param>
  /// <param name="wide">Whether the set's top roll is screwed. The screw is taken to be set to the rung each pass
  /// needs, as the player sets it.</param>
  /// <param name="screwGap">The wide set's present gap in voxels.</param>
  /// <returns>The stop, or <see cref="MillStop.None"/> when the set rolls the piece to no stop.</returns>
  public static MillStop Next(
    RollSetSpec? set,
    ProcessRouteRegistry routes,
    JobRegistry jobs,
    WorkPiece piece,
    bool wide,
    float screwGap
  ) => Walk(set, routes, jobs, piece, wide, screwGap, false);

  /// <summary>
  /// The last stop the fitted <paramref name="set"/> brings <paramref name="piece"/> to: the walk of
  /// <see cref="Next"/> carried on past each shear stop while the set still takes the piece, ending at a claim or at
  /// the last shear stop before the set takes the piece no further. The piece's own present gauge is not a stop.
  /// </summary>
  /// <param name="set">The fitted set; null for none.</param>
  /// <param name="routes">The stage catalogue.</param>
  /// <param name="jobs">The jobs, where the shear's are read.</param>
  /// <param name="piece">The piece as it stands.</param>
  /// <param name="wide">Whether the set's top roll is screwed.</param>
  /// <param name="screwGap">The wide set's present gap in voxels.</param>
  /// <returns>The stop with the feeds to it, or <see cref="MillStop.None"/> when the set rolls the piece to no stop.</returns>
  public static MillStop Last(
    RollSetSpec? set,
    ProcessRouteRegistry routes,
    JobRegistry jobs,
    WorkPiece piece,
    bool wide,
    float screwGap
  ) => Walk(set, routes, jobs, piece, wide, screwGap, true);

  private static MillStop Walk(
    RollSetSpec? set,
    ProcessRouteRegistry routes,
    JobRegistry jobs,
    WorkPiece piece,
    bool wide,
    float screwGap,
    bool pastShear
  ) {
    MillSchedule? schedule = MillSchedule.For(set, piece.Form.Name, routes);
    if (set == null || schedule == null)
      return MillStop.None;

    MillStop last = MillStop.None;
    for (int feeds = 1; feeds <= FeedLimit; feeds++) {
      FeedPlan plan = MillFeed.Plan(set, schedule, piece, wide, screwGap, null);
      if (wide)
        plan =
          plan.Want > 0f
            ? MillFeed.Plan(set, schedule, piece, wide, plan.Want, null)
            : new FeedPlan(FeedPlanKind.Finished);
      if (plan.Kind != FeedPlanKind.Next)
        return last;

      WorkPiece rolled = MillFeed.Rolled(
        piece,
        schedule.Gaps[plan.Rung],
        set.Family
      );
      if (
        MillFeed.Claims(piece, rolled)
        && schedule.OutputAt(rolled.Thickness) is { } code
      )
        return new MillStop(MillStopKind.Claim, code, 1, feeds);
      if (ShearJobAt(jobs, rolled) is { } job) {
        last = new MillStop(MillStopKind.Shear, job.Output, job.Count, feeds);
        if (!pastShear)
          return last;
      }
      piece = rolled;
    }
    return last;
  }
}
