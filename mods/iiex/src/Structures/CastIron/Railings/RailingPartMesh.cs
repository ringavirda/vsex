using System.Collections.Generic;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Structures.CastIron.Stairs;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.CastIron.Railings;

/// <summary>The mesh of railing parts, from the shapes under <c>castiron/railing-parts</c>. Client side.</summary>
internal static class RailingPartMesh {
  private const string PartsPath = "shapes/castiron/railing-parts/";

  /// <summary>The pieces tesselated with <paramref name="block"/>'s textures, each turned about the cell's middle
  /// and lifted by its <see cref="StairRails.Piece.Lift"/> in voxels.</summary>
  /// <returns>Null when no piece's shape loads; a piece whose shape is missing is left out.</returns>
  public static MeshData? Compose(
    ICoreClientAPI capi,
    ITesselatorAPI tesselator,
    Block block,
    IEnumerable<StairRails.Piece> pieces
  ) {
    MeshData? all = null;
    foreach (StairRails.Piece piece in pieces) {
      if (
        ExMeshCache.LoadShape(
          capi,
          new AssetLocation(block.Code.Domain, $"{PartsPath}{piece.Name}.json")
        )
        is not { } shape
      )
        continue;
      tesselator.TesselateShape(block, shape, out MeshData mesh);
      if (piece.RotationY != 0)
        mesh.Rotate(
          new Vec3f(0.5f, 0.5f, 0.5f),
          0,
          piece.RotationY * GameMath.DEG2RAD,
          0
        );
      if (piece.Lift != 0)
        mesh.Translate(0, piece.Lift / 16f, 0);
      if (all == null)
        all = mesh;
      else
        all.AddMeshData(mesh);
    }
    return all;
  }

  /// <summary>The pieces a cell draws once it holds <paramref name="after"/> that it does not draw holding
  /// <paramref name="before"/>, counted by name and turn: what a placement adds, with any piece it redraws.</summary>
  public static List<StairRails.Piece> Added(
    IEnumerable<StairRails.Piece> before,
    IEnumerable<StairRails.Piece> after
  ) {
    var left = new List<StairRails.Piece>(before);
    var added = new List<StairRails.Piece>();
    foreach (StairRails.Piece piece in after)
      if (!left.Remove(piece))
        added.Add(piece);
    return added;
  }
}
