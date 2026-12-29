using System;
using System.Collections.Generic;
using ExpandedLib.Blocks;

namespace ExpandedLib.Industry.Heat;

/// <summary>Whether one machine burns. The machine's flag is the truth and a source's own is a drawn copy, which
/// only this class writes, by <see cref="IFurnaceHeat.SetLit"/>.</summary>
public sealed class Fire {
  /// <summary>Whether the fire burns.</summary>
  public bool Lit { get; private set; }

  /// <summary>Whether any of <paramref name="sources"/> has heat to give; false for none.</summary>
  public static bool HasHeat(IReadOnlyList<IFurnaceHeat> sources) {
    foreach (IFurnaceHeat source in sources)
      if (source.HasHeat)
        return true;
    return false;
  }

  /// <summary>Lights the fire and shows it on every source.</summary>
  /// <param name="sources">What the fire burns, or null for a machine that keeps its own fuel and has looked
  /// at it.</param>
  /// <returns>False, with nothing changed, when it burns already or no source has heat.</returns>
  public bool TryLight(IReadOnlyList<IFurnaceHeat>? sources = null) {
    if (Lit || (sources != null && !HasHeat(sources)))
      return false;
    Lit = true;
    if (sources != null)
      Show(sources);
    return true;
  }

  /// <summary>Puts the fire out and shows it on every source.</summary>
  /// <param name="sources">What the fire burned, or null for a machine that keeps its own fuel.</param>
  public void GoOut(IReadOnlyList<IFurnaceHeat>? sources = null) {
    Lit = false;
    if (sources != null)
      Show(sources);
  }

  /// <summary>Hands <see cref="Lit"/> to every source. Called every tick, so a source set down or loaded since
  /// agrees with the machine.</summary>
  public void Show(IReadOnlyList<IFurnaceHeat> sources) {
    foreach (IFurnaceHeat source in sources)
      source.SetLit(Lit);
  }

  /// <summary>Asks each source in turn for what the ones before it left. The first is always asked; one after a
  /// fully met ask is not.</summary>
  /// <param name="sources">What the fire burns, in the order they are drawn on.</param>
  /// <param name="ask">The heat the machine wants over the tick.</param>
  /// <returns>The share of the ask met, 0 to 1; exactly 1 when the first source meets it whole.</returns>
  public static float Burn(IReadOnlyList<IFurnaceHeat> sources, HeatAsk ask) {
    float left = 1f;
    foreach (IFurnaceHeat source in sources) {
      float met = source.Give(
        new HeatAsk(ask.FullFireHours * left, ask.FuelKg * left)
      );
      left *= 1f - Math.Clamp(met, 0f, 1f);
      if (left <= 0f)
        break;
    }
    return 1f - left;
  }

  /// <summary>Declares <see cref="Lit"/> as one bool under <paramref name="key"/>; a tree without it reads
  /// unlit.</summary>
  /// <param name="state">The host's declared state.</param>
  /// <param name="key">Tree key the host saves the flag under.</param>
  public void Declare(ExBlockState state, string key) =>
    state.Bool(key, () => Lit, v => Lit = v);
}
