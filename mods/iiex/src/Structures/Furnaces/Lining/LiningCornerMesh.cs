using System;
using System.Collections.Concurrent;
using System.Linq;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using Vintagestory.API.Client;
using Vintagestory.API.Client.Tesselation;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Lining;

/// <summary>Draws the corner brick of a lining course with the lining's missing 6 x 6 voxel corner.</summary>
internal static class LiningCornerMesh {
  private const int FaceVertices = 4;
  private const float Depth = 6f / 16f;
  private const float Eps = 1e-4f;

  private readonly record struct Bounds(float Low, float High) {
    public static readonly Bounds All = new(float.MinValue, float.MaxValue);
  }

  /// <summary>Swaps in the closed mesh for a brick on a corner of <see cref="LiningCourse.CornerAt"/> whose two
  /// neighbours along the corner's sides are linings, and draws its ledges, see <see cref="LiningLedgeMesh"/>. A brick that is refractory is left as
  /// it is. Call on the client only.</summary>
  /// <param name="brick">The brick of the block, an element of <see cref="BandedBrick.Bricks"/>; its kind is not
  /// a lined one.</param>
  /// <param name="cache">The closed meshes of the calling block, by source mesh and the sides changed in it.</param>
  public static void Draw(
    ICoreAPI api,
    string brick,
    ref MeshData sourceMesh,
    BlockPos pos,
    Block[] chunkExtBlocks,
    int extIndex3d,
    ConcurrentDictionary<(MeshData Source, int Sides), MeshData> cache
  ) {
    if (
      LiningCourse.CornerAt(EnumAppSide.Client, pos) is not var (first, second)
      || BandedBrick.RefractoryBricks.Contains(brick)
      || !LiningCourse.IsLining(Beside(first))
      || !LiningCourse.IsLining(Beside(second))
    )
      return;
    MeshData whole = sourceMesh;
    sourceMesh = cache.GetOrAdd(
      (whole, (1 << first.Index) | (1 << second.Index)),
      _ => {
        // A lined corner drawn on the north lines the west and south strips, one drawn on the west the south and
        // east: between them every corner.
        string side =
          (first == BlockFacing.EAST && second == BlockFacing.NORTH)
            ? "w"
            : "n";
        MeshData lined = (
          (ICoreClientAPI)api
        ).TesselatorManager.GetDefaultBlockMesh(
          api.World.GetBlock(
            new AssetLocation(
              BandedBrick.Code(BandedBrick.LinedCorner, brick, side)
            )
          )
        );
        return Close(whole, lined, first, second);
      }
    );
    LiningLedgeMesh.Draw(
      api,
      ref sourceMesh,
      [first, second],
      chunkExtBlocks,
      extIndex3d,
      cache
    );

    Block Beside(BlockFacing face) =>
      chunkExtBlocks[extIndex3d + TileSideEnum.MoveIndex[face.Index]];
  }

  /// <summary>A copy of <paramref name="brick"/> with what stands in the corner taken out, its faces cut at the
  /// corner's edges, and the corner filled with the faces <paramref name="lined"/> has there. A face that is not
  /// square to the block is left whole.</summary>
  /// <param name="brick">A block mesh in block units, faces of four vertices in a row. Not changed.</param>
  /// <param name="lined">As <paramref name="brick"/>, of a block lined over the whole corner. Not changed.</param>
  /// <param name="x">The corner's side on the west or east.</param>
  /// <param name="z">The corner's side on the north or south.</param>
  public static MeshData Close(
    MeshData brick,
    MeshData lined,
    BlockFacing x,
    BlockFacing z
  ) {
    (Bounds inX, Bounds outX) = Split(x.Normali.X);
    (Bounds inZ, Bounds outZ) = Split(z.Normali.Z);
    MeshData mesh = brick.Clone();
    for (
      int first = 0;
      first + FaceVertices <= brick.VerticesCount;
      first += FaceVertices
    ) {
      if (!Enters(brick, first, inX, inZ) || !Square(brick, first))
        continue;
      bool placed = false;
      foreach (
        (Bounds px, Bounds pz) in ((Bounds, Bounds)[])
          [(outX, Bounds.All), (inX, outZ)]
      ) {
        if (Piece(brick, first, px, pz) is not var (corners, uv))
          continue;
        if (placed)
          Add(mesh, brick, first, corners, uv);
        else
          Write(mesh, first, corners, uv);
        placed = true;
      }
      if (!placed)
        Blank(mesh, first);
    }
    for (
      int first = 0;
      first + FaceVertices <= lined.VerticesCount;
      first += FaceVertices
    )
      if (
        Enters(lined, first, inX, inZ)
        && Piece(lined, first, inX, inZ) is var (corners, uv)
      )
        Add(mesh, lined, first, corners, uv);
    return mesh;
  }

  // The corner's strip along one axis and the rest of the block, for the side's sign on it.
  private static (Bounds In, Bounds Out) Split(int sign) =>
    sign < 0
      ? (new Bounds(float.MinValue, Depth), new Bounds(Depth, float.MaxValue))
      : (
        new Bounds(1 - Depth, float.MaxValue),
        new Bounds(float.MinValue, 1 - Depth)
      );

  /// <summary>Draws a face of <paramref name="mesh"/> in to its first corner, so nothing of it shows.</summary>
  /// <param name="first">The face's first vertex.</param>
  internal static void Blank(MeshData mesh, int first) {
    Vec3f point = At(mesh, first);
    Write(
      mesh,
      first,
      [point, point, point, point],
      mesh.Uv[(first * 2)..((first + FaceVertices) * 2)]
    );
  }

  internal static Vec3f At(MeshData mesh, int vertex) =>
    new(
      mesh.xyz[vertex * 3],
      mesh.xyz[(vertex * 3) + 1],
      mesh.xyz[(vertex * 3) + 2]
    );

  internal static (float Low, float High) Extent(
    MeshData mesh,
    int first,
    int axis
  ) {
    float low = float.MaxValue;
    float high = float.MinValue;
    for (int i = first; i < first + FaceVertices; i++) {
      low = Math.Min(low, mesh.xyz[(i * 3) + axis]);
      high = Math.Max(high, mesh.xyz[(i * 3) + axis]);
    }
    return (low, high);
  }

  // Whether part of the face stands inside the corner, not only on its edge.
  private static bool Enters(MeshData mesh, int first, Bounds x, Bounds z) {
    bool Within(int axis, Bounds range) {
      (float low, float high) = Extent(mesh, first, axis);
      return high - low < Eps
        ? low > range.Low + Eps && low < range.High - Eps
        : Math.Min(high, range.High) - Math.Max(low, range.Low) > Eps;
    }
    return Within(0, x) && Within(2, z);
  }

  // Whether both edges of the face run along an axis.
  private static bool Square(MeshData mesh, int first) {
    bool Along(int vertex) {
      Vec3f edge = At(mesh, vertex).Sub(At(mesh, first));
      return (Math.Abs(edge.X) > Eps ? 1 : 0)
          + (Math.Abs(edge.Y) > Eps ? 1 : 0)
          + (Math.Abs(edge.Z) > Eps ? 1 : 0)
        <= 1;
    }
    return Along(first + 1) && Along(first + 3);
  }

  // The part of a square face within both ranges, its corners in the face's order, with their texture coordinates;
  // null when none of its area is.
  private static (Vec3f[] Corners, float[] Uv)? Piece(
    MeshData mesh,
    int first,
    Bounds x,
    Bounds z
  ) {
    foreach ((int axis, Bounds range) in ((int, Bounds)[])[(0, x), (2, z)]) {
      (float low, float high) = Extent(mesh, first, axis);
      float left = Math.Min(high, range.High) - Math.Max(low, range.Low);
      if (high - low < Eps ? left < -Eps : left < Eps)
        return null;
    }
    Vec3f origin = At(mesh, first);
    Vec3f one = At(mesh, first + 1).Sub(origin);
    Vec3f other = At(mesh, first + 3).Sub(origin);
    var corners = new Vec3f[FaceVertices];
    float[] uv = new float[FaceVertices * 2];
    for (int i = 0; i < FaceVertices; i++) {
      Vec3f at = At(mesh, first + i);
      at.X = GameMath.Clamp(at.X, x.Low, x.High);
      at.Z = GameMath.Clamp(at.Z, z.Low, z.High);
      corners[i] = at;
      Vec3f from = at.Clone().Sub(origin);
      float a = from.Dot(one) / one.Dot(one);
      float b = from.Dot(other) / other.Dot(other);
      for (int c = 0; c < 2; c++) {
        float start = mesh.Uv[(first * 2) + c];
        uv[(i * 2) + c] =
          start
          + (a * (mesh.Uv[((first + 1) * 2) + c] - start))
          + (b * (mesh.Uv[((first + 3) * 2) + c] - start));
      }
    }
    return (corners, uv);
  }

  private static void Write(
    MeshData mesh,
    int first,
    Vec3f[] corners,
    float[] uv
  ) {
    for (int i = 0; i < FaceVertices; i++) {
      int at = first + i;
      (mesh.xyz[at * 3], mesh.xyz[(at * 3) + 1], mesh.xyz[(at * 3) + 2]) = (
        corners[i].X,
        corners[i].Y,
        corners[i].Z
      );
      (mesh.Uv[at * 2], mesh.Uv[(at * 2) + 1]) = (uv[i * 2], uv[(i * 2) + 1]);
    }
  }

  internal static void Add(
    MeshData mesh,
    MeshData from,
    int first,
    Vec3f[] corners,
    float[] uv
  ) {
    int[] colours = new int[FaceVertices];
    int[] flags = new int[FaceVertices];
    for (int i = 0; i < FaceVertices; i++) {
      flags[i] = from.Flags?[first + i] ?? 0;
      if (from.Rgba != null)
        colours[i] = BitConverter.ToInt32(from.Rgba, (first + i) * 4);
    }
    LeaningBrickMesh.Append(
      mesh,
      from,
      first / FaceVertices,
      corners,
      new Vec3f(),
      uv,
      colours,
      flags
    );
  }
}
