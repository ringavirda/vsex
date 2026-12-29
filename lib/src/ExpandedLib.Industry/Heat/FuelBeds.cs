using System;
using System.Collections.Generic;
using ExpandedLib.Blocks;

namespace ExpandedLib.Industry.Heat;

/// <summary>The fuel beds of one furnace as one <see cref="IFurnaceHeat"/>. The stack draws once for the furnace,
/// so extra beds add capacity and not consumption.</summary>
/// <param name="itemMassKg">Mass (kg, over 0) of one item of a fuel, by its item code.</param>
public sealed class FuelBeds(Func<string?, float> itemMassKg) : IFurnaceHeat {
  /// <summary>The beds the furnace stands over now, in the order equals burn. The furnace sets them before it
  /// asks anything.</summary>
  public IReadOnlyList<BEBehaviorFuelBed> Beds { get; set; } = [];

  /// <summary>Kilograms of fuel the stack has drawn but no item has yet burnt for.</summary>
  public float OwedKg { get; internal set; }

  /// <summary>Whether any bed holds fuel.</summary>
  public bool HasHeat {
    get {
      foreach (BEBehaviorFuelBed bed in Beds)
        if (bed.Units > 0)
          return true;
      return false;
    }
  }

  /// <summary>Adds the ask's <see cref="HeatAsk.FuelKg"/> to <see cref="OwedKg"/> and, while that reaches one
  /// item's mass of the fullest bed (the first of equals), burns one item of it. Beds that run empty owe
  /// nothing.</summary>
  /// <returns>1 when any bed held fuel at the ask, else 0.</returns>
  public float Give(HeatAsk ask) {
    float met = HasHeat ? 1f : 0f;
    OwedKg += ask.FuelKg;
    while (true) {
      BEBehaviorFuelBed? fullest = null;
      foreach (BEBehaviorFuelBed bed in Beds)
        if (bed.Units > 0 && (fullest is null || bed.Units > fullest.Units))
          fullest = bed;
      if (fullest is null) {
        OwedKg = 0f;
        return met;
      }
      float mass = itemMassKg(fullest.FuelCode);
      if (OwedKg < mass)
        return met;
      OwedKg -= mass;
      fullest.Consume(1);
    }
  }

  // A fire that is out owes nothing.
  void IFurnaceHeat.SetLit(bool lit) {
    if (!lit)
      OwedKg = 0f;
    foreach (BEBehaviorFuelBed bed in Beds)
      bed.SetLit(lit);
  }

  /// <summary>Declares <see cref="OwedKg"/> as one float under <paramref name="key"/>; a tree without it reads
  /// 0. The beds save themselves.</summary>
  /// <param name="state">The host's declared state.</param>
  /// <param name="key">Tree key the host saves the debt under.</param>
  public void Declare(ExBlockState state, string key) =>
    state.Float(key, () => OwedKg, v => OwedKg = v);
}
