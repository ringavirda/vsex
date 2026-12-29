namespace ExpandedLib.Industry.Heat;

/// <summary>Something that heats a furnace: its fuel beds, a gas burner, a heating element. A furnace asks it
/// for heat each tick while the fire burns.</summary>
public interface IFurnaceHeat {
  /// <summary>Whether <see cref="Give"/> would give anything now: fuel in the bed, gas in the pipe. The fire
  /// catches from a source that has heat and goes out when none does. Read on both sides.</summary>
  bool HasHeat { get; }

  /// <summary>Spends what the source burns for <paramref name="ask"/>. Server only, once a tick while the fire
  /// burns.</summary>
  /// <param name="ask">The heat the furnace wants from this source.</param>
  /// <returns>The share of the ask met, 0 to 1; 1 for an empty ask the source could have met. A furnace whose
  /// sources meet none of an ask goes out.</returns>
  float Give(HeatAsk ask);

  /// <summary>Shows the source burning or not. <see cref="Fire"/> alone calls it, every tick, so an unchanged
  /// value costs nothing.</summary>
  void SetLit(bool lit);
}

/// <summary>What a furnace asks of its heat sources over one tick, stated two ways; a source reads the one it
/// burns by.</summary>
/// <param name="FullFireHours">Game hours of the furnace at its rated fire, for a burner or an element. A stack
/// that pulls half its need asks half the tick's hours.</param>
/// <param name="FuelKg">Kilograms of fuel the stack draws air for, for a bed.</param>
public readonly record struct HeatAsk(float FullFireHours, float FuelKg);
