namespace IronIndustryExpanded.Structures.Machines.Stock;

/// <summary>The sizes of stock the places that heat it take, read off a <see cref="WorkPiece"/>. All in voxels.</summary>
public static class HandlingLimits {
  /// <summary>The vanilla forge's floor, long.</summary>
  public const float ForgeLength = 10f;

  /// <summary>The vanilla forge's floor, wide.</summary>
  public const float ForgeWidth = 10f;

  /// <summary>The hollow fire's hollow, long.</summary>
  public const float HollowLength = 40f;

  /// <summary>The widest a piece in the hollow fire can be: the plate place, across both rows.</summary>
  public const float HollowWidth = 20f;

  /// <summary>The thickest a piece can be and lie in layers in the hollow fire; a thicker one lies alone.</summary>
  public const float HollowThickness = 3f;

  /// <summary>The thickest a piece the hollow fire takes can be: the height of its mouth.</summary>
  public const float HollowMouthThickness = 7f;

  // Lengths come out of float arithmetic; a piece at exactly a limit must not be refused by its last bit.
  private const float Tolerance = 1e-3f;

  /// <summary>Whether <paramref name="piece"/> fits the vanilla forge: at most <see cref="ForgeLength"/> long and
  /// <see cref="ForgeWidth"/> wide.</summary>
  public static bool ForgeFits(WorkPiece piece) =>
    piece.Length <= ForgeLength + Tolerance
    && piece.Width <= ForgeWidth + Tolerance;

  /// <summary>Whether <paramref name="piece"/> fits the hollow fire: at most <see cref="HollowLength"/> long,
  /// <see cref="HollowWidth"/> wide and <see cref="HollowThickness"/> thick.</summary>
  public static bool HollowFits(WorkPiece piece) =>
    HollowFits(piece.Length, piece.Width, piece.Thickness);

  /// <summary>Whether a piece of this size fits the hollow fire, in voxels.</summary>
  public static bool HollowFits(float length, float width, float thickness) =>
    length <= HollowLength + Tolerance
    && width <= HollowWidth + Tolerance
    && thickness <= HollowThickness + Tolerance;
}
