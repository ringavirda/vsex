using System;
using System.Collections.Generic;
using ExpandedLib.Industry.Heat;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>
/// What a crucible hearth holds, and which shape elements draw it. Four melting holes in a 2x2,
/// each a clay stand carrying one pot, packed round with the same fuel bed every firebox uses.
/// </summary>
public static class CrucibleHearthLayout {
  /// <summary>
  /// The four holes, named for where they sit in the block and numbered clockwise from the
  /// north-west corner, as the shape numbers them.
  /// </summary>
  public enum Hole {
    NorthWest,
    NorthEast,
    SouthEast,
    SouthWest,
  }

  /// <summary>Holes in one hearth.</summary>
  public const int Holes = 4;

  /// <summary>The holes in element order.</summary>
  public static readonly IReadOnlyList<Hole> All =
  [
    Hole.NorthWest,
    Hole.NorthEast,
    Hole.SouthEast,
    Hole.SouthWest,
  ];

  /// <summary>What stands in one hole. Drawn as four independent groups, not one state.</summary>
  /// <param name="Pot">A pot is seated on the stand.</param>
  /// <param name="Charge">The pot holds its blister-steel charge.</param>
  /// <param name="Slag">The thin slag cover floats on the charge.</param>
  /// <param name="Cover">The hole's lid is on.</param>
  public readonly record struct HoleContents(
    bool Pot,
    bool Charge,
    bool Slag,
    bool Cover
  );

  /// <summary>The structural groups, always drawn: the masonry rim, the firebars and the four stands.</summary>
  public const string BaseElement = BlockFirebox.BaseElement;

  /// <summary>The element drawing the pot seated in <paramref name="hole"/>.</summary>
  public static string Pot(Hole hole) => "Crucibles/Crucible" + Index(hole);

  /// <summary>The element drawing the blister-steel charge in <paramref name="hole"/>'s pot.</summary>
  public static string Charge(Hole hole) =>
    "FillingBlisterSteel/BlisterSteel" + Index(hole);

  /// <summary>The element drawing the slag cover floating on <paramref name="hole"/>'s charge.</summary>
  public static string Slag(Hole hole) => "FillingSlag/Slag" + Index(hole);

  /// <summary>The element drawing the lid over <paramref name="hole"/>.</summary>
  public static string Cover(Hole hole) => "Covers/Cover" + Index(hole);

  /// <summary>
  /// Every element to draw for the given hole contents over <paramref name="bed"/> standing
  /// <paramref name="bedLayers"/> courses: the structure and the bed always, then whatever each
  /// hole is carrying.
  /// </summary>
  public static string[] ElementsFor(
    IReadOnlyList<HoleContents> holes,
    BEBehaviorFuelBed? bed,
    int bedLayers
  ) {
    List<string> els = BlockFirebox.ElementsFor(bed, bedLayers);
    foreach (Hole hole in All) {
      HoleContents held = holes[(int)hole];
      if (held.Pot)
        els.Add(Pot(hole));
      if (held.Charge)
        els.Add(Charge(hole));
      if (held.Slag)
        els.Add(Slag(hole));
      if (held.Cover)
        els.Add(Cover(hole));
    }
    return [.. els];
  }

  // The shape numbers its groups from one, clockwise from the north-west; the enum matches that order.
  private static int Index(Hole hole) =>
    (int)hole is >= 0 and < Holes
      ? (int)hole + 1
      : throw new ArgumentOutOfRangeException(nameof(hole));
}
