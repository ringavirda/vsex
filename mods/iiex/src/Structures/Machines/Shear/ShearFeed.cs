using System;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Stock;

namespace IronIndustryExpanded.Structures.Machines.Shear;

/// <summary>Why a piece offered to the blades was or was not cut.</summary>
public enum ShearVerdict {
  /// <summary>The blades take it: one product leaves and the remainder stays stock, or a stock job parts the piece.</summary>
  Ok,

  /// <summary>No blade set is fitted.</summary>
  NoBladeSet,

  /// <summary>Nothing is declared for this piece at this gauge on this branch.</summary>
  NoJob,

  /// <summary>The piece is worked out: every crop its job declares has already been taken.</summary>
  Spent,

  /// <summary>The fitted blade is tempered below what the job asks.</summary>
  BladeTooSoft,

  /// <summary>The shear is unbuilt or a stroke is already under way.</summary>
  Busy,
}

/// <summary>The outcome of offering a piece to the blades.</summary>
/// <param name="Verdict">Whether the blades take it, and why not if they do not.</param>
/// <param name="Job">The job that matched, or null when none did.</param>
public readonly record struct ShearDecision(
  ShearVerdict Verdict,
  StrokeJob? Job
) {
  public bool Accepted => Verdict == ShearVerdict.Ok;
}

/// <summary>Resolves what happens when a player offers stock to the shear. Pure functions, callable without
/// a world, the same shape as <see cref="MillFeed"/>.</summary>
public static class ShearFeed {
  /// <summary>How much harder a cut at <paramref name="tempC"/> parts the stock than one at rolling heat: 1 at
  /// or above <paramref name="rollingTempC"/>, <paramref name="coldMultiplier"/> (at least 1) below it.</summary>
  public static float ColdFactor(
    float tempC,
    float rollingTempC,
    float coldMultiplier
  ) => tempC >= rollingTempC ? 1f : MathF.Max(1f, coldMultiplier);

  /// <summary>Energy (J) of one cut: the hot shear strength (J per vx^3) times the section cut
  /// (<paramref name="widthVx"/> x <paramref name="depthVx"/>, vx^2) times the depth cut (vx) times
  /// <paramref name="coldFactor"/>.</summary>
  public static float CutEnergy(
    float strength,
    float widthVx,
    float depthVx,
    float coldFactor
  ) => strength * coldFactor * widthVx * depthVx * depthVx;

  /// <summary>Whether the blades cut <paramref name="piece"/> under <paramref name="job"/>.</summary>
  /// <param name="piece">Null for a whole-item job, which takes the stack as it is.</param>
  /// <param name="bladeTier">The fitted blade's temper, checked against the job's floor.</param>
  public static ShearDecision Decide(
    bool hasBladeSet,
    int bladeTier,
    StrokeJob? job,
    WorkPiece? piece
  ) {
    if (!hasBladeSet)
      return new ShearDecision(ShearVerdict.NoBladeSet, null);
    if (job == null)
      return new ShearDecision(ShearVerdict.NoJob, null);
    // Only a staged job can be spent; a whole-item job consumes its input outright.
    if (job.Stage != null) {
      if (piece == null)
        return new ShearDecision(ShearVerdict.NoJob, null);
      if (piece.IsSpent(job.Count))
        return new ShearDecision(ShearVerdict.Spent, job);
    }
    if (bladeTier < job.MinTier)
      return new ShearDecision(ShearVerdict.BladeTooSoft, job);

    return new ShearDecision(ShearVerdict.Ok, job);
  }
}
