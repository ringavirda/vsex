using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Forming;
using IronIndustryExpanded.Structures.Machines.Stock;

namespace IronIndustryExpanded.Structures.Machines.RollingMill;

/// <summary>Why a piece offered to the rolls was or was not taken.</summary>
public enum FeedVerdict {
  /// <summary>The rolls bite: the strip is reduced to the chosen gap.</summary>
  Ok,

  /// <summary>No roll set is fitted.</summary>
  NoRollSet,

  /// <summary>The fitted set does not accept this form of stock.</summary>
  WrongForm,

  /// <summary>Nothing to take off: the gap is no narrower than the piece, and the piece is no unwelded pile at that
  /// gauge.</summary>
  NoReduction,

  /// <summary>The reduction is deeper than friction can drag in (<c>d_max = mu^2R</c>).</summary>
  WontBite,

  /// <summary>Part of the piece has already been cut off it.</summary>
  PartCropped,

  /// <summary>The piece is wider than the fitted set's barrel.</summary>
  TooWide,

  /// <summary>An unwelded pile too cold for the first pass to weld it.</summary>
  WontWeld,

  /// <summary>The top roll of a flat or grooved set is raised clear.</summary>
  Raised,

  /// <summary>A piece is under the rolls: the mill takes no other until its pass ends.</summary>
  Busy,
}

/// <summary>The outcome of offering a piece to the rolls, and the draft it will take if accepted.</summary>
/// <param name="Verdict">Whether the rolls take it, and why not if they do not.</param>
/// <param name="Draft">Thickness in voxels this round loads the rolls by: what it takes off - half the way to the gap,
/// then the rest - or <see cref="MillFeed.WeldDraft"/> for a welding pass, which takes nothing off. Zero unless
/// <see cref="FeedVerdict.Ok"/> or <see cref="FeedVerdict.WontBite"/>.</param>
public readonly record struct FeedDecision(FeedVerdict Verdict, float Draft) {
  public bool Accepted => Verdict == FeedVerdict.Ok;
}

/// <summary>What a click on the input deck does with a piece on the fitted set.</summary>
public enum FeedPlanKind {
  /// <summary>No roll set is fitted.</summary>
  NoSet,

  /// <summary>No shipped roll set rolls this form of stock.</summary>
  Unrollable,

  /// <summary>The fitted set cannot roll the piece but another shipped set can.</summary>
  WrongSet,

  /// <summary>The piece is already at or under the last gauge of the fitted set.</summary>
  Finished,

  /// <summary>The wide set's screw sits at no rung of the piece's route.</summary>
  NoRung,

  /// <summary>The piece goes to the next rung of its route.</summary>
  Next,
}

/// <summary>The rung a piece is fed at and the groove it runs in, or why it is refused.</summary>
/// <param name="Kind">Which of the outcomes this is.</param>
/// <param name="Rung">Index into the schedule's gaps; -1 unless <see cref="FeedPlanKind.Next"/>.</param>
/// <param name="From">The piece's thickness in voxels, for <see cref="FeedPlanKind.Next"/>.</param>
/// <param name="To">The gauge of the rung in voxels, for <see cref="FeedPlanKind.Next"/>.</param>
/// <param name="GrooveX">Middle of the groove the piece runs in, in voxels across the barrel; the barrel's middle where the set draws no groove at that gauge.</param>
/// <param name="Needed">The family of a roll set that rolls the piece, for <see cref="FeedPlanKind.WrongSet"/>.</param>
/// <param name="LastGauge">The last gauge of the fitted set's route in voxels, for <see cref="FeedPlanKind.Finished"/>.</param>
/// <param name="Want">The gap in voxels the piece's next pass is set at: the screw's gap is not it when the piece would skid or the screw stands at no rung. Zero when the route has no rung left. For <see cref="FeedPlanKind.Next"/> and <see cref="FeedPlanKind.NoRung"/>.</param>
public readonly record struct FeedPlan(
  FeedPlanKind Kind,
  int Rung = -1,
  float From = 0f,
  float To = 0f,
  float GrooveX = MillPieceLayout.BarrelCentreX,
  string? Needed = null,
  float LastGauge = 0f,
  float Want = 0f
);

/// <summary>
/// Resolves what happens when a player offers a piece of stock to the rolls. Pure functions, callable
/// without a world.
/// </summary>
public static class MillFeed {
  /// <summary>Draft in voxels a welding pass loads the rolls by, the pile's gauge unchanged.</summary>
  public const float WeldDraft = 0.25f;

  /// <summary>
  /// Where <paramref name="piece"/> goes on the fitted <paramref name="set"/>: the rung one step down its route,
  /// or the rung at its own gauge for an unwelded pile that has one, and the groove drawn at that gauge, or the screw's gap on a wide set.
  /// </summary>
  /// <param name="schedule">The set's schedule for the piece; null when the set cannot roll it.</param>
  /// <param name="wide">Whether the set's top roll is screwed (the wide set), which takes the rung at <paramref name="screwGap"/>.</param>
  /// <param name="screwGap">The wide set's current gap in voxels.</param>
  /// <param name="needed">The family of a set that rolls the piece when <paramref name="schedule"/> is null, or null when none does.</param>
  public static FeedPlan Plan(
    RollSetSpec? set,
    MillSchedule? schedule,
    WorkPiece piece,
    bool wide,
    float screwGap,
    string? needed
  ) {
    if (set == null)
      return new FeedPlan(FeedPlanKind.NoSet);
    if (schedule == null)
      return needed == null
        ? new FeedPlan(FeedPlanKind.Unrollable)
        : new FeedPlan(FeedPlanKind.WrongSet, Needed: needed);

    RollPass[] drawn = wide ? [] : RollingMillLayout.PassesFor(set.Family);
    bool Drawn(float g) =>
      drawn.Length == 0 || drawn.Any(p => ProcessRoute.SameThickness(p.Gap, g));

    float gap;
    if (wide)
      gap = screwGap;
    else if (
      schedule
        .Gaps.Where(g => (g < piece.Thickness || piece.WeldsAt(g)) && Drawn(g))
        .ToArray()
      is [var next, ..]
    )
      gap = next;
    else
      return new FeedPlan(
        FeedPlanKind.Finished,
        LastGauge: schedule.Gaps.LastOrDefault(Drawn, schedule.Gaps[^1])
      );

    float want = wide ? NextRung(schedule, piece) ?? 0f : gap;
    int rung = schedule.RungAt(gap);
    if (rung < 0)
      return new FeedPlan(
        FeedPlanKind.NoRung,
        From: piece.Thickness,
        Want: want
      );

    float grooveX = MillPieceLayout.BarrelCentreX;
    foreach (RollPass pass in drawn)
      if (ProcessRoute.SameThickness(pass.Gap, gap)) {
        grooveX = (pass.X0 + pass.X1) / 2f;
        break;
      }
    return new FeedPlan(
      FeedPlanKind.Next,
      rung,
      piece.Thickness,
      schedule.Gaps[rung],
      grooveX,
      Want: want
    );
  }

  /// <summary>The rung the next pass of <paramref name="piece"/> is set at on <paramref name="schedule"/>: the gap
  /// it is half way through, else the rung it is welded at, else the first rung thinner than it.</summary>
  /// <returns>The gap in voxels; null once the piece is past the last rung.</returns>
  public static float? NextRung(MillSchedule schedule, WorkPiece piece) =>
    piece.Gap != 0f ? piece.Gap
    : schedule.Gaps.Any(piece.WeldsAt) ? piece.Thickness
    : schedule.NextGap(piece.Thickness);

  /// <summary>The piece after one pass at <paramref name="gap"/> on a set of <paramref name="family"/>: the stage
  /// lookup is keyed by (thickness, family), so the piece carries the family it was rolled on.</summary>
  public static WorkPiece Rolled(WorkPiece piece, float gap, string? family) =>
    piece.Feed(gap) with {
      Family = family ?? piece.Family,
    };

  /// <summary>Whether the pass that took <paramref name="before"/> to <paramref name="rolled"/> takes the finished item
  /// of the stage it lands on: the gauge moved, or the pass welded the pile.</summary>
  public static bool Claims(WorkPiece before, WorkPiece rolled) =>
    (!before.Welded && rolled.Welded) || rolled.Thickness < before.Thickness;

  /// <summary>Cells the feed deck spans along the barrel (the mill's footprint is three wide).</summary>
  public const int DeckCells = 3;

  /// <summary>Deck cell offsets in the mill's own frame run from here down to <c>DeckOriginOffset - DeckCells
  /// + 1</c>, the principal centred between them.</summary>
  public const int DeckOriginOffset = 1;

  /// <summary>
  /// Whether <paramref name="piece"/> is wider than the barrel of <paramref name="set"/>, measured as the width
  /// it has on that set's roller family. A piece as wide as the barrel fits; false when either is null.
  /// </summary>
  public static bool TooWide(RollSetSpec? set, WorkPiece? piece) =>
    set != null
    && piece != null
    && set.OverhangsBarrel(piece.WidthAt(piece.Thickness, set.Family));

  /// <summary>Whether the rolls take <paramref name="piece"/> at gap <paramref name="gapIndex"/> of
  /// <paramref name="schedule"/>, and the draft it takes. <paramref name="stockTempC"/> in C: under
  /// <see cref="IiexValues.RollingTempC"/> an unwelded pile is <see cref="FeedVerdict.WontWeld"/>; at or over it one at
  /// the gap's own gauge is taken for a welding pass.</summary>
  public static FeedDecision Decide(
    RollSetSpec? set,
    MillSchedule? schedule,
    WorkPiece? piece,
    int gapIndex,
    float stockTempC = float.PositiveInfinity
  ) {
    if (set == null)
      return new FeedDecision(FeedVerdict.NoRollSet, 0f);
    if (piece == null || schedule == null)
      return new FeedDecision(FeedVerdict.WrongForm, 0f);
    if (TooWide(set, piece))
      return new FeedDecision(FeedVerdict.TooWide, 0f);
    if (
      piece.Form.IsPile
      && !piece.Welded
      && stockTempC < IiexValues.RollingTempC
    )
      return new FeedDecision(FeedVerdict.WontWeld, 0f);
    if (gapIndex < 0 || gapIndex >= schedule.Gaps.Length)
      return new FeedDecision(FeedVerdict.NoReduction, 0f);
    // Checked before the gap: the objection is to the piece itself.
    if (piece.IsPartCropped)
      return new FeedDecision(FeedVerdict.PartCropped, 0f);

    float gap = schedule.Gaps[gapIndex];
    bool weld = piece.WeldsAt(gap);
    if (gap >= piece.Thickness && !weld)
      return new FeedDecision(FeedVerdict.NoReduction, 0f); // passes straight through

    float draft = weld ? WeldDraft : piece.Thickness - piece.RoundTarget(gap);
    return RollingPass.CanBite(draft, set.RollRadius)
      ? new FeedDecision(FeedVerdict.Ok, draft)
      : new FeedDecision(FeedVerdict.WontBite, draft);
  }
}
