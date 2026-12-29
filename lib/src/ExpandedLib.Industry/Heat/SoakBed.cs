using System;
using ExpandedLib.Blocks;

namespace ExpandedLib.Industry.Heat;

/// <summary>
/// The heats of pieces soaking in a chamber, one per place of a bed. The host knows what lies where; the bed
/// keeps each place's heat, moves it toward the chamber's and saves it.
/// </summary>
/// <remarks><see cref="Toward"/> is the up-only law for a piece whose heat is kept elsewhere, such as on its
/// item stack.</remarks>
public sealed class SoakBed {
  private readonly System.Func<int, bool> _lies;
  private readonly float _coldC;
  private readonly float[] _heat;

  /// <summary>A bed of <paramref name="places"/> places, each reading 0 C until laid, taken or loaded.</summary>
  /// <param name="places">The number of places, 0 or more.</param>
  /// <param name="lies">Whether something lies at a place; asked by <see cref="Soak"/>.</param>
  /// <param name="coldC">Degrees C an emptied place reads, and one the tree has no key for.</param>
  public SoakBed(int places, System.Func<int, bool> lies, float coldC) {
    _lies = lies;
    _coldC = coldC;
    _heat = new float[places];
  }

  /// <summary>The heat of <paramref name="place"/>, degrees C, whether or not anything lies there.</summary>
  /// <param name="place">0 to the number of places less one.</param>
  /// <exception cref="IndexOutOfRangeException"><paramref name="place"/> is outside the bed.</exception>
  public float HeatAt(int place) => _heat[place];

  /// <summary>Sets the heat of <paramref name="place"/> to that of what is laid there.</summary>
  /// <param name="place">0 to the number of places less one.</param>
  /// <param name="heatC">Degrees C.</param>
  /// <exception cref="IndexOutOfRangeException"><paramref name="place"/> is outside the bed.</exception>
  public void Lay(int place, float heatC) => _heat[place] = heatC;

  /// <summary>Gives up the heat of an emptied <paramref name="place"/>, which reads cold after.</summary>
  /// <param name="place">0 to the number of places less one.</param>
  /// <returns>The heat the place had, degrees C.</returns>
  /// <exception cref="IndexOutOfRangeException"><paramref name="place"/> is outside the bed.</exception>
  public float Take(int place) {
    float heat = _heat[place];
    _heat[place] = _coldC;
    return heat;
  }

  /// <summary>Moves the heat of every place something lies at toward the chamber's.</summary>
  /// <param name="chamberC">The chamber's heat, degrees C.</param>
  /// <param name="ratePerHour">Conductance to the chamber per game hour; 0 or less moves nothing.</param>
  /// <param name="hours">Game hours that have passed; 0 or less moves nothing.</param>
  /// <param name="bothWays">True to cool a piece hotter than the chamber; false to leave it.</param>
  /// <param name="capacity">Heat capacity the conductance works against; 0 or less moves nothing.</param>
  /// <returns>The largest change of any place, degrees C.</returns>
  public float Soak(
    float chamberC,
    float ratePerHour,
    float hours,
    bool bothWays,
    float capacity = 1f
  ) {
    float moved = 0f;
    for (int i = 0; i < _heat.Length; i++) {
      float heat = _heat[i];
      if (!_lies(i) || (!bothWays && heat >= chamberC))
        continue;
      _heat[i] = (float)
        HeatFlow.Approach(heat, chamberC, capacity, ratePerHour, hours);
      moved = Math.Max(moved, Math.Abs(_heat[i] - heat));
    }
    return moved;
  }

  /// <summary>Declares the places' keys on the host's state. A tree without a key loads that place cold.</summary>
  /// <param name="state">The host's state.</param>
  /// <param name="name">The name of the entry on <paramref name="state"/>; not written to the tree.</param>
  /// <param name="keys">One tree key per place, in place order.</param>
  public void Declare(ExBlockState state, string name, params string[] keys) =>
    state.Tree(
      name,
      tree => {
        for (int i = 0; i < keys.Length; i++)
          tree.SetFloat(keys[i], _heat[i]);
      },
      (tree, _) => {
        for (int i = 0; i < keys.Length; i++)
          _heat[i] = tree.GetFloat(keys[i], _coldC);
      }
    );

  /// <summary>The heat of a piece after soaking in a chamber, which only ever adds heat.</summary>
  /// <param name="heatC">The piece's heat, degrees C.</param>
  /// <param name="chamberC">The chamber's heat, degrees C.</param>
  /// <param name="ratePerHour">The share of the gap closed, per game hour (exponential).</param>
  /// <param name="hours">Game hours in the chamber.</param>
  /// <returns>The new heat in C; <paramref name="heatC"/> when it is at or over the chamber's, or when the rate
  /// or the hours are 0 or less.</returns>
  public static float Toward(
    float heatC,
    float chamberC,
    float ratePerHour,
    float hours
  ) =>
    heatC >= chamberC
      ? heatC
      : (float)HeatFlow.Approach(heatC, chamberC, 1.0, ratePerHour, hours);
}
