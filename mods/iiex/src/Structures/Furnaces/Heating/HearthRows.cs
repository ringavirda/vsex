using System;
using System.Collections.Generic;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Heating;

/// <summary>
/// Which row of a reverberatory hearth a click lands on, and whether that row can be reached. A
/// loaded centre row blocks both flanks.
/// </summary>
public static class HearthRows {
  /// <summary>The three rows across a hearth bed, left to right as the player faces the door.</summary>
  public enum Row {
    Left = 0,
    Centre = 1,
    Right = 2,
  }

  /// <summary>Every row, in the order a UI or a drop should walk them.</summary>
  public static readonly Row[] All = [Row.Left, Row.Centre, Row.Right];

  /// <summary>The shape element group, nested under <c>Fillings</c>, that draws <paramref name="row"/>'s
  /// contents: <c>Items1</c> left, <c>Items3</c> centre, <c>Items2</c> right (not positional
  /// order).</summary>
  public static string ElementGroup(Row row) =>
    row switch {
      Row.Left => "Fillings/Items1",
      Row.Centre => "Fillings/Items3",
      Row.Right => "Fillings/Items2",
      _ => throw new ArgumentOutOfRangeException(nameof(row)),
    };

  /// <summary>The row a hearth cell is, from its local X offset from the principal; null for a cell
  /// outside the bed.</summary>
  public static Row? FromLocalOffset(Vec3i local) =>
    local.Y != 0
      ? null
      : local.X switch {
        -1 => Row.Left,
        0 => Row.Centre,
        1 => Row.Right,
        _ => null,
      };

  /// <summary>Whether <paramref name="row"/> can be worked right now; the centre is always
  /// reachable, but a loaded centre blocks both flanks.</summary>
  public static bool CanReach(Row row, bool centreLoaded) =>
    row == Row.Centre || !centreLoaded;

  /// <summary>
  /// The rows reachable given the centre's state: the flanks drop out of the list once the centre is
  /// loaded.
  /// </summary>
  public static IEnumerable<Row> Reachable(bool centreLoaded) {
    foreach (Row row in All)
      if (CanReach(row, centreLoaded))
        yield return row;
  }
}
