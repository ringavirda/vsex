using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;

/// <summary>The cased cells of the puddling furnace's walls: each cell's place in the hearth's north frame, the
/// kind of casing it takes, the wall it is on and the part that holds it.</summary>
public static class PuddlingCasingLayout {
  /// <summary>The part that holds the fire end's cells.</summary>
  public const string FirePart = "F";

  /// <summary>The part that holds the hearth's cells.</summary>
  public const string HearthPart = "H";

  /// <summary>The fire end part's principal cell, in the hearth's north frame.</summary>
  public static readonly Vec3i FirePrincipal = new(-2, 0, 0);

  /// <summary>One cased cell.</summary>
  /// <param name="Cell">The cell's offset from the hearth's principal cell, in the north frame.</param>
  /// <param name="Kind">The code of its <see cref="FurnaceCasing.Kind"/>.</param>
  /// <param name="Side">The wall it is on in the north frame, <c>n</c>, <c>e</c>, <c>s</c> or <c>w</c>.</param>
  /// <param name="Part">The part that holds its fit, <see cref="FirePart"/> or <see cref="HearthPart"/>.</param>
  public sealed record Row(Vec3i Cell, string Kind, string Side, string Part);

  /// <summary>The 26 cased cells, the fire end's first.</summary>
  public static readonly Row[] Rows =
  [
    new(new(-3, 0, -2), "casingcornerw", "n", FirePart),
    new(new(-3, 1, -2), "casingcornerw", "n", FirePart),
    new(new(-3, 2, -2), "casingcornertopw", "n", FirePart),
    new(new(-2, 0, -2), "casing", "n", FirePart),
    new(new(-2, 1, -2), "casing", "n", FirePart),
    new(new(-1, 0, -2), "casing", "n", FirePart),
    new(new(-1, 1, -2), "casing", "n", FirePart),
    new(new(-2, 2, -2), "casingtop", "n", FirePart),
    new(new(-1, 2, -2), "casingtop", "n", FirePart),
    new(new(-3, 0, 0), "casingcornere", "s", FirePart),
    new(new(-3, 1, 0), "casingcornere", "s", FirePart),
    new(new(-3, 2, 0), "casingcornertope", "s", FirePart),
    new(new(-2, 0, 0), "casing", "s", FirePart),
    new(new(-1, 0, 0), "casing", "s", FirePart),
    new(new(-1, 1, 0), "casing", "s", FirePart),
    new(new(-2, 2, 0), "casingtop", "s", FirePart),
    new(new(-1, 2, 0), "casingtop", "s", FirePart),
    new(new(-3, 1, -1), "casingend", "w", FirePart),
    new(new(-3, 2, -1), "casingendtop", "w", FirePart),
    new(new(0, 0, -2), "casingvent", "n", HearthPart),
    new(new(1, 0, -2), "casingventoff", "n", HearthPart),
    new(new(0, 1, -2), "casing", "n", HearthPart),
    new(new(1, 1, -2), "casingoff", "n", HearthPart),
    new(new(0, 2, -2), "casingtopnorod", "n", HearthPart),
    new(new(1, 2, -2), "casingtopoff", "n", HearthPart),
    new(new(1, 2, 0), "casingrodonly", "s", HearthPart),
  ];

  /// <summary>The rows a part holds, in <see cref="Rows"/> order.</summary>
  /// <param name="part"><see cref="FirePart"/> or <see cref="HearthPart"/>.</param>
  public static IReadOnlyList<Row> RowsOf(string part) =>
    [.. Rows.Where(r => r.Part == part)];

  /// <summary>A cell's offset from its part's principal cell, in the hearth's north frame.</summary>
  public static Vec3i LocalOf(Row row) =>
    row.Part == FirePart
      ? new Vec3i(
        row.Cell.X - FirePrincipal.X,
        row.Cell.Y - FirePrincipal.Y,
        row.Cell.Z - FirePrincipal.Z
      )
      : row.Cell;
}
