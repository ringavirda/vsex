using System;
using IronIndustryExpanded.BlockStructures.Forming.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Forming;

/// <summary>Where the mesh of a piece in the shear's nest comes from.</summary>
public enum ShearPieceSource {
  /// <summary>Nothing can be drawn for the stack.</summary>
  None,

  /// <summary>The stock's own mesh at its stage.</summary>
  Stage,

  /// <summary>The item's mesh as its shape has it.</summary>
  Item,
}

/// <summary>Draws a piece of the shear's nest and lays its mesh across the fixed blade.</summary>
public static class ShearPieceMesh {
  /// <summary>What draws <paramref name="stack"/> in the nest: a stock piece its stage, any other item its own shape.</summary>
  public static ShearPieceSource SourceOf(ItemStack? stack) =>
    stack?.Collectible switch {
      ItemStockPiece when WorkPiece.FromStack(stack) != null =>
        ShearPieceSource.Stage,
      Item => ShearPieceSource.Item,
      _ => ShearPieceSource.None,
    };

  // The stock's stage mesh, else the item's own.
  internal static MeshData? Of(ICoreClientAPI capi, ItemStack stack) {
    switch (SourceOf(stack)) {
      case ShearPieceSource.Stage:
        return ((ItemStockPiece)stack.Collectible).MeshFor(
          capi,
          WorkPiece.FromStack(stack)!
        );
      case ShearPieceSource.Item:
        capi.Tesselator.TesselateItem(
          (Item)stack.Collectible,
          out MeshData? mesh
        );
        return mesh;
      default:
        return null;
    }
  }

  /// <summary>A copy of <paramref name="mesh"/> turned to lie with its length across the blades, its underside at 0 and
  /// its middle on x = 0.5, with the length of one product past the blade's edge.</summary>
  /// <param name="mesh">The piece's mesh in block units, any length axis; left as it is.</param>
  /// <param name="cutsLeft">The cuts the piece still yields, at most 0 for a piece the blades do not cut.</param>
  /// <returns>A new mesh whose middle across the blades is at z = 0.5 plus
  /// <see cref="ShearPieceLayout.CentreOffsetZ"/>, for the seat to carry to the edge.</returns>
  public static MeshData Lay(MeshData mesh, int cutsLeft) {
    MeshData laid = mesh.Clone();
    Bounds b = BoundsOf(laid);
    if (b.MaxX - b.MinX > b.MaxZ - b.MinZ)
      laid.Rotate(
        new Vec3f((b.MinX + b.MaxX) / 2f, 0f, (b.MinZ + b.MaxZ) / 2f),
        0f,
        GameMath.PIHALF,
        0f
      );

    b = BoundsOf(laid);
    float offsetZ =
      ShearPieceLayout.CentreOffsetZ((b.MaxZ - b.MinZ) * 16f, cutsLeft) / 16f;
    laid.Translate(
      0.5f - (b.MinX + b.MaxX) / 2f,
      -b.MinY,
      0.5f + offsetZ - (b.MinZ + b.MaxZ) / 2f
    );
    return laid;
  }

  private readonly record struct Bounds(
    float MinX,
    float MaxX,
    float MinY,
    float MinZ,
    float MaxZ
  );

  private static Bounds BoundsOf(MeshData mesh) {
    float minX = float.MaxValue,
      maxX = float.MinValue,
      minY = float.MaxValue,
      minZ = float.MaxValue,
      maxZ = float.MinValue;
    for (int i = 0; i < mesh.VerticesCount; i++) {
      minX = Math.Min(minX, mesh.xyz[i * 3]);
      maxX = Math.Max(maxX, mesh.xyz[i * 3]);
      minY = Math.Min(minY, mesh.xyz[i * 3 + 1]);
      minZ = Math.Min(minZ, mesh.xyz[i * 3 + 2]);
      maxZ = Math.Max(maxZ, mesh.xyz[i * 3 + 2]);
    }
    return new Bounds(minX, maxX, minY, minZ, maxZ);
  }
}
