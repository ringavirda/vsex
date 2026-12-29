using System;
using ExpandedLib.Catalogues;

namespace IronIndustryExpanded.Text.Progress;

/// <summary>Words how far a vice route's current step has gone, in the step's own terms.</summary>
public static class ViceProgressText {
  /// <summary>Whole percent of a step done.</summary>
  /// <param name="step">The step as its route declares it.</param>
  /// <param name="within">Hits done for a counted step, seconds held for a timed one; 0 or more.</param>
  /// <returns>From 0 to 100.</returns>
  public static int Percent(CraftStep step, float within) {
    float total = step.Hits > 0 ? step.Hits : step.Seconds;
    return total <= 0f
      ? 0
      : Math.Clamp((int)MathF.Round(within / total * 100f), 0, 100);
  }

  /// <summary>What a step's progress shows: the hits done of a counted step, the percent of a timed one.</summary>
  /// <param name="step">The step as its route declares it.</param>
  /// <param name="within">As <see cref="Percent"/>.</param>
  /// <returns>Two values are the same exactly when <see cref="Line"/> words them alike.</returns>
  public static int Shown(CraftStep step, float within) =>
    step.Hits > 0 ? Math.Min((int)within, step.Hits) : Percent(step, within);

  /// <summary>The progress line of a step.</summary>
  /// <param name="step">The step as its route declares it.</param>
  /// <param name="within">As <see cref="Percent"/>.</param>
  /// <param name="say">Translates a full lang key with its arguments.</param>
  /// <param name="has">Whether a full lang key has a translation.</param>
  /// <param name="teeth">Teeth the route cuts, or 0 for a route that cuts none.</param>
  /// <returns>The step's own line when its help key has a <c>-progress</c> companion, taking hits done, hits
  /// in all and percent, or with <paramref name="teeth"/> above 0 teeth cut, teeth in all and percent, the hits
  /// shared evenly over the teeth; otherwise the generic counted or timed line.</returns>
  public static string Line(
    CraftStep step,
    float within,
    Func<string, object[], string> say,
    Func<string, bool> has,
    int teeth = 0
  ) {
    int percent = Percent(step, within);
    if (step.Hits <= 0)
      return say(IiexLang.WorkbenchInfoTimed, [percent]);
    string own = step.Help + "-progress";
    bool named = step.Help != null && has(own);
    return say(
      named ? own : IiexLang.WorkbenchInfoHits,
      named && teeth > 0
        ? [(int)((long)Shown(step, within) * teeth / step.Hits), teeth, percent]
        : [Shown(step, within), step.Hits, percent]
    );
  }
}
