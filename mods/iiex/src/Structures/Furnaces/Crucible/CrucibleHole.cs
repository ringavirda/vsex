using System;

namespace IronIndustryExpanded.Structures.Furnaces.Crucible;

/// <summary>
/// One melting hole of a crucible hearth: the pot standing in it, what is in the pot, and how far
/// through its heat it is. The block entity supplies the clock, the world and the items.
/// </summary>
public sealed class CrucibleHole {
  /// <summary>Whether a pot stands on this hole's clay stand.</summary>
  public bool Pot { get; private set; }

  /// <summary>Heats the seated pot has already given.</summary>
  public int Firings { get; private set; }

  /// <summary>Blister-steel units in the pot, up to <see cref="IiexValues.CruciblePotChargeUnits"/>.</summary>
  public int Charge { get; private set; }

  /// <summary>Game hours of gentle heat the pot has taken.</summary>
  public float Preheat { get; private set; }

  /// <summary>Game hours of melting accrued once the pot is preheated and charged.</summary>
  public float Melt { get; private set; }

  /// <summary>Finished crucible-steel units standing in the pot, or zero before the melt completes.</summary>
  public int Metal { get; private set; }

  /// <summary>A pot with its full charge in it.</summary>
  public bool Charged => Charge >= IiexValues.CruciblePotChargeUnits;

  /// <summary>A pot that has come up gently and will no longer crack in the full fire.</summary>
  public bool Preheated => Preheat >= IiexValues.CruciblePreheatHours;

  /// <summary>A pot holding finished metal, ready to be pulled.</summary>
  public bool Molten => Metal > 0;

  /// <summary>Whether this hole has anything in it at all.</summary>
  public bool Occupied => Pot;

  /// <summary>How far through its melt the pot is, 0..1, for the readout.</summary>
  public float MeltFraction =>
    Math.Min(1f, Melt / IiexValues.CrucibleMeltHours);

  /// <summary>How far through its preheat the pot is, 0..1, for the readout.</summary>
  public float PreheatFraction =>
    Math.Min(1f, Preheat / IiexValues.CruciblePreheatHours);

  /// <summary>Stands a pot of <paramref name="firings"/> heats on the stand; refuses a hole that
  /// already holds one.</summary>
  public bool Seat(int firings) {
    if (Pot)
      return false;
    Pot = true;
    Firings = Math.Max(0, firings);
    return true;
  }

  /// <summary>Takes <paramref name="offered"/> units of blister steel into the pot, whole or not at
  /// all, and returns how many were taken.</summary>
  public int TakeCharge(int offered) {
    if (
      !Pot
      || Molten
      || offered <= 0
      || Charge + offered > IiexValues.CruciblePotChargeUnits
    )
      return 0;
    Charge += offered;
    return offered;
  }

  /// <summary>
  /// One tick of gentle heat, for <paramref name="hours"/> game hours, with the damper shut. Only a pot that has not yet come up takes it; a
  /// preheated one is simply left alone.
  /// </summary>
  public void SoakTick(float hours) {
    if (Pot && !Preheated && hours > 0f)
      Preheat += hours;
  }

  /// <summary>Whether the full fire would destroy the pot standing here: one that is in the middle
  /// of coming up. An empty hole or a pot that has finished its preheat is safe.</summary>
  public bool CracksInFullDraught => Pot && !Preheated;

  /// <summary>
  /// Advances the melt by <paramref name="hours"/> game hours and reports whether the pot finished on this step.
  /// A pot that is not charged, not preheated or already molten does not move.
  /// </summary>
  public bool MeltStep(float hours) {
    if (!Pot || Molten || !Charged || !Preheated || hours <= 0f)
      return false;

    Melt += hours;
    if (Melt < IiexValues.CrucibleMeltHours)
      return false;

    Melt = 0f;
    Charge = 0;
    Metal = IiexValues.CruciblePotYieldUnits;
    return true;
  }

  /// <summary>Breaks the pot and returns the blister-steel units it was holding; the pot does
  /// not survive.</summary>
  public int Crack() {
    int spilled = Charge;
    Clear();
    return spilled;
  }

  /// <summary>Empties the hole completely.</summary>
  public void Clear() {
    Pot = false;
    Firings = 0;
    Charge = 0;
    Preheat = 0f;
    Melt = 0f;
    Metal = 0;
  }

  /// <summary>Restores a hole from stored values, for the block entity's own deserialization.</summary>
  public void Restore(
    bool pot,
    int firings,
    int charge,
    float preheat,
    float melt,
    int metal
  ) {
    Pot = pot;
    Firings = Math.Max(0, firings);
    Charge = Math.Max(0, charge);
    Preheat = Math.Max(0f, preheat);
    Melt = Math.Max(0f, melt);
    Metal = Math.Max(0, metal);
  }
}
