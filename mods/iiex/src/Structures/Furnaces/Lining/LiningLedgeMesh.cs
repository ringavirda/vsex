using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using Vintagestory.API.Client;
using Vintagestory.API.Client.Tesselation;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Lining;

/// <summary>Draws the underside and the top of a lined brick in refractory over the whole face where it is a ledge
/// of the shaft: the shaft goes on before the brick's lining, and masonry stands behind the open cell.</summary>
internal static class LiningLedgeMesh {
  private const int FaceVertices = 4;
  private const float Eps = 1e-4f;

  /// <summary>Swaps in the mesh with its ledges in refractory; a brick with none is left as it is. Call on the
  /// client only.</summary>
  /// <param name="lining">The sides of the brick its lining is on.</param>
  /// <param name="cache">The meshes of the calling block, by source mesh and the sides changed in it. May be the one
  /// handed to <see cref="LiningCornerMesh.Draw"/>.</param>
  public static void Draw(
    ICoreAPI api,
    ref MeshData sourceMesh,
    IReadOnlyList<BlockFacing> lining,
    Block[] chunkExtBlocks,
    int extIndex3d,
    ConcurrentDictionary<(MeshData Source, int Sides), MeshData> cache
  ) {
    BlockFacing[] ledges =
    [
      .. BlockFacing.VERTICALS.Where(face =>
        IsLedge(
          face,
          lining,
          side =>
            chunkExtBlocks[
              extIndex3d
                + TileSideEnum.MoveIndex[face.Index]
                + (side == null ? 0 : TileSideEnum.MoveIndex[side.Index])
            ]
        )
      ),
    ];
    if (ledges.Length == 0)
      return;
    MeshData whole = sourceMesh;
    sourceMesh = cache.GetOrAdd(
      (whole, ledges.Sum(f => 1 << f.Index)),
      _ =>
        Face(
          whole,
          ((ICoreClientAPI)api).TesselatorManager.GetDefaultBlockMesh(
            api.World.GetBlock(
              new AssetLocation(
                BandedBrick.Code(BandedBrick.Plain, "tier1", "n")
              )
            )
          ),
          ledges
        )
    );
  }

  /// <summary>Whether the top or the underside of a lined brick looks into the shaft: the cell on that face is open,
  /// and beside it the cell on one of the lining's sides is open and the one across from that is masonry.</summary>
  /// <param name="face">Up or down.</param>
  /// <param name="lining">The sides of the brick its lining is on.</param>
  /// <param name="beyond">The block on <paramref name="face"/>, or the one beside that on the side given.</param>
  public static bool IsLedge(
    BlockFacing face,
    IReadOnlyList<BlockFacing> lining,
    System.Func<BlockFacing?, Block> beyond
  ) =>
    IsOpen(beyond(null), face)
    && lining.Any(side =>
      IsOpen(beyond(side), face) && !IsOpen(beyond(side.Opposite), face)
    );

  private static bool IsOpen(Block block, BlockFacing face) =>
    block.BlockId == 0 || !block.SideSolid[face.Opposite.Index];

  /// <summary>A copy of <paramref name="brick"/> whose level faces on the given sides of the block carry the
  /// texture of <paramref name="refractory"/> there, their outline kept.</summary>
  /// <param name="brick">A block mesh in block units, faces of four vertices in a row. Not changed.</param>
  /// <param name="refractory">As <paramref name="brick"/>, of a full block. Not changed.</param>
  /// <param name="sides">Up, down or both.</param>
  public static MeshData Face(
    MeshData brick,
    MeshData refractory,
    IReadOnlyList<BlockFacing> sides
  ) {
    MeshData mesh = brick.Clone();
    foreach (BlockFacing side in sides) {
      int from = FacesOn(refractory, side).First();
      Vec3f origin = LiningCornerMesh.At(refractory, from);
      Vec3f one = LiningCornerMesh.At(refractory, from + 1).Sub(origin);
      Vec3f other = LiningCornerMesh.At(refractory, from + 3).Sub(origin);
      foreach (int first in FacesOn(brick, side)) {
        var corners = new Vec3f[FaceVertices];
        float[] uv = new float[FaceVertices * 2];
        for (int i = 0; i < FaceVertices; i++) {
          corners[i] = LiningCornerMesh.At(brick, first + i);
          Vec3f run = corners[i].Clone().Sub(origin);
          float a = run.Dot(one) / one.Dot(one);
          float b = run.Dot(other) / other.Dot(other);
          for (int c = 0; c < 2; c++) {
            float start = refractory.Uv[(from * 2) + c];
            uv[(i * 2) + c] =
              start
              + (a * (refractory.Uv[((from + 1) * 2) + c] - start))
              + (b * (refractory.Uv[((from + 3) * 2) + c] - start));
          }
        }
        LiningCornerMesh.Add(mesh, refractory, from, corners, uv);
        LiningCornerMesh.Blank(mesh, first);
      }
    }
    return mesh;
  }

  // The first vertices of the faces that lie in the top or bottom plane of the block.
  private static IEnumerable<int> FacesOn(MeshData mesh, BlockFacing side) {
    float plane = side == BlockFacing.UP ? 1 : 0;
    for (
      int first = 0;
      first + FaceVertices <= mesh.VerticesCount;
      first += FaceVertices
    ) {
      (float low, float high) = LiningCornerMesh.Extent(mesh, first, 1);
      if (Math.Abs(low - plane) < Eps && Math.Abs(high - plane) < Eps)
        yield return first;
    }
  }
}
