using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Forming;

namespace IronIndustryExpanded.Structures.Machines.RollingMill;

/// <summary>
/// What a fitted roll set can do to one stock family: the branch of that family's
/// <see cref="ProcessRoute"/> the set's roller family accepts, walked thickest first.
/// </summary>
public sealed class MillSchedule {
  private MillSchedule(
    RollSetSpec set,
    ProcessRoute route,
    IReadOnlyList<ProcessStage> stages
  ) {
    Set = set;
    Route = route;
    Stages = stages;
    Gaps = [.. stages.Select(s => s.Thickness)];
  }

  /// <summary>The fitted set.</summary>
  public RollSetSpec Set { get; }

  /// <summary>The stock family's whole route, both branches of a fork included.</summary>
  public ProcessRoute Route { get; }

  /// <summary>The stages this set works, thickest first - the order the piece walks them.</summary>
  public IReadOnlyList<ProcessStage> Stages { get; }

  /// <summary>The gauges of <see cref="Stages"/>, in the same order. What the deck's gap zones index.</summary>
  public float[] Gaps { get; }

  /// <summary>A single-rung branch: one gap filling the whole barrel.</summary>
  public bool IsWide => Stages.Count == 1;

  /// <summary>
  /// The schedule a set fitted to a mill has for stock of <paramref name="form"/>, or null when there is
  /// none - no set fitted, tooling that will not bite that stock, a stock family with no route, or a
  /// route with no stage this set's family accepts.
  /// </summary>
  public static MillSchedule? For(
    RollSetSpec? set,
    string? form,
    ProcessRouteRegistry? registry = null
  ) {
    if (set == null || !set.AcceptsForm(form))
      return null;

    ProcessRoute? route = (registry ?? ProcessRouteRegistry.Shared).Route(form);
    if (route == null)
      return null;

    ProcessStage[] stages = [.. route.RungsFor(set.Family)];
    return stages.Length == 0 ? null : new MillSchedule(set, route, stages);
  }

  /// <summary>The next gap for stock at <paramref name="thickness"/>: the first rung strictly thinner
  /// than it, or null once the stock has passed the last one.</summary>
  public float? NextGap(float thickness) {
    foreach (float gap in Gaps)
      if (gap < thickness)
        return gap;
    return null;
  }

  /// <summary>The index in <see cref="Gaps"/> of the rung at <paramref name="gap"/>, or -1 when the
  /// route has no rung there.</summary>
  public int RungAt(float gap) {
    for (int i = 0; i < Gaps.Length; i++)
      if (ProcessRoute.SameThickness(Gaps[i], gap))
        return i;
    return -1;
  }

  /// <summary>The draft (reduction) the next pass takes, or 0 when the stock is finished.</summary>
  public float NextDraft(float thickness) =>
    NextGap(thickness) is { } gap ? thickness - gap : 0f;

  /// <summary>What stock pulled at <paramref name="thickness"/> reads as, or null when that stage names
  /// no code.</summary>
  public string? OutputAt(float thickness) =>
    Route.StageAt(thickness, Set.Family)?.Code;
}
