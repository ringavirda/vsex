using System;
using ExpandedLib.Industry.Forming;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Machines.Stock;

/// <summary>Draws a work piece at whatever gauge it is standing on. The mesh is composed, not authored:
/// every state is the form's one base shape scaled using the same values the simulation uses
/// (<see cref="WorkPiece.WidthAt"/> / <see cref="WorkPiece.LengthAt"/>).</summary>
public static class StockMesh {
  /// <summary>The base shapes are authored centred on x = 8 in the usual 16-unit block space.</summary>
  public const float CentreX = 8f;

  /// <summary>Per-axis scale of the form's base shape that draws <paramref name="piece"/> at its current
  /// gauge: width, thickness, length. A piece lying across the barrel keeps the base shape's axes: its length
  /// scales x and its width z, and the mill turns the mesh at its seat.</summary>
  public static Vec3f ScaleOf(WorkPiece piece) {
    StockForm form = piece.Form;
    if (
      form.BaseWidth <= 0f
      || form.BaseThickness <= 0f
      || form.BaseLength <= 0f
    )
      return new Vec3f(1f, 1f, 1f);

    if (form.IsBroadsideOn(piece.Family))
      return new Vec3f(
        piece.Length / form.BaseWidth,
        piece.Thickness / form.BaseThickness,
        piece.Width / form.BaseLength
      );

    return new Vec3f(
      piece.Width / form.BaseWidth,
      piece.Thickness / form.BaseThickness,
      piece.Length / form.BaseLength
    );
  }

  /// <summary>Whether <paramref name="piece"/> is still at its form's authored base gauge, already drawn
  /// by the default item mesh.</summary>
  public static bool IsBaseState(WorkPiece piece) =>
    ExpandedLib.Catalogues.ProcessRoute.SameThickness(
      piece.Thickness,
      piece.Form.BaseThickness
    );

  /// <summary>Whether the default item mesh draws <paramref name="piece"/>: at its form's base gauge and with nothing cut
  /// off it.</summary>
  public static bool IsPlainMesh(WorkPiece piece) =>
    piece.Cropped == 0 && IsBaseState(piece);

  /// <summary>The share of its length a piece keeps once <paramref name="piece"/>'s crops are taken out of the
  /// <paramref name="count"/> its job yields.</summary>
  /// <param name="piece">The piece drawn.</param>
  /// <param name="count">Products the job yields, 0 or less for a piece no job crops.</param>
  /// <returns>1 for an uncropped piece or no job, else (count - cropped) / count, at least 1 / count.</returns>
  public static float LengthKept(WorkPiece piece, int count) =>
    piece.Cropped <= 0 || count <= 0
      ? 1f
      : Math.Max(count - piece.Cropped, 1) / (float)count;

  /// <summary>The shape element <paramref name="route"/> draws <paramref name="piece"/> at, or null when
  /// there is none and the composed mesh is the answer.</summary>
  public static string? ElementFor(
    ExpandedLib.Catalogues.ProcessRoute? route,
    WorkPiece piece
  ) =>
    route?.Shape == null || piece.Family == null
      ? null
      : route.StageAt(piece.Thickness, piece.Family)?.Element;

  /// <summary>The selective-element pattern that draws <paramref name="element"/> with its children; an
  /// exact name alone would drop them. A pattern already ending in <c>*</c> is returned as it is.</summary>
  internal static string SubtreeSelector(string element) =>
    element.EndsWith('*') ? element : element + "/*";

  /// <summary>A key identifying the geometry of <paramref name="piece"/>, for caching composed meshes: the
  /// form, the gauge, the branch and the crops taken. Never anything per-stack, or the handbook's per-frame clone leaks a
  /// mesh per frame.</summary>
  public static string CacheKey(WorkPiece piece) =>
    string.Concat(
      piece.Form.Name,
      "|",
      piece.Thickness.ToString(
        "0.###",
        System.Globalization.CultureInfo.InvariantCulture
      ),
      "|",
      piece.Family ?? "-",
      "|",
      piece.Cropped
    );
}
