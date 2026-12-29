using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.BlastFurnace;

/// <summary>Leans the mesh of a laid brick: its outer half moves in by <see cref="Slope"/> for each voxel of height,
/// from the depth of its course's foot, so that courses one over another show one sloping wall.</summary>
public static class LeaningBrickMesh {
  /// <summary>Voxels the wall comes in for each voxel up.</summary>
  public const float Slope = 0.2f;

  private const int FaceVertices = 4;
  private const float Voxels = 16f;
  private const float Eps = 1e-4f;
  private const float Behind = 0.02f / Voxels;

  /// <summary>How far inside its cell the wall's face stands at the foot of a leaning course.</summary>
  /// <param name="course">The course over the hearth's principal, 4 to 8.</param>
  /// <returns>Voxels inward from the cell's side; negative where the wall stands outside the cell.</returns>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="course"/> is not a leaning course.</exception>
  public static float FootDepth(int course) =>
    course switch {
      4 => 0f,
      5 => 3.2f,
      6 => -9.6f,
      7 => -6.4f,
      8 => -3.2f,
      _ => throw new ArgumentOutOfRangeException(nameof(course)),
    };

  /// <summary>A copy of <paramref name="source"/> leaning in from each open side. Texture coordinates are cut with
  /// the faces that shrink and held at the texture's edge on faces that grow; a tilted face takes its own normal.
  /// The faces the tesselator culls by are left as they were.
  /// A chunk mesh draws each face as a parallelogram from three of its corners, so a face the lean makes a
  /// trapezoid comes out as two: one in its place and one added at the end, just behind it.</summary>
  /// <param name="source">The mesh of a block, block units, faces of four vertices in a row. Not changed.</param>
  /// <param name="open">The horizontal sides that lean. Only vertices beyond the block's middle towards a side
  /// move for it.</param>
  /// <param name="footDepth">Voxels the face stands inside the cell's side at height 0, see <see cref="FootDepth"/>.</param>
  /// <returns>The leaning mesh.</returns>
  public static MeshData Lean(
    MeshData source,
    BlockFacing[] open,
    float footDepth
  ) {
    MeshData mesh = source.Clone();
    var trapezoids = new List<int>();
    for (
      int first = 0;
      first + FaceVertices <= source.VerticesCount;
      first += FaceVertices
    ) {
      bool moved = false;
      foreach (BlockFacing side in open) {
        int axis = side.Axis == EnumAxis.X ? 0 : 2;
        int outward = side.Normali.X + side.Normali.Z;
        (float u, float v) = UvPerBlock(source, first, axis);
        for (int vertex = first; vertex < first + FaceVertices; vertex++) {
          if ((source.xyz[(vertex * 3) + axis] - 0.5f) * outward <= Eps)
            continue;
          float height = source.xyz[(vertex * 3) + 1];
          float shift = -outward * ((footDepth / Voxels) + (Slope * height));
          mesh.xyz[(vertex * 3) + axis] += shift;
          mesh.Uv[vertex * 2] += u * shift;
          mesh.Uv[(vertex * 2) + 1] += v * shift;
          moved = true;
        }
      }
      if (!moved)
        continue;
      HoldUv(source, mesh, first);
      Tilt(source, mesh, first);
      trapezoids.Add(first);
    }
    foreach (int first in trapezoids)
      Split(source, mesh, first);
    return mesh;
  }

  /// <summary>Rewrites a trapezoid face as the parallelogram along its squarer leg and adds the one along the
  /// other leg, with the same texture. The two cover the trapezoid as long as its long edge is at most twice the
  /// short one.</summary>
  private static void Split(MeshData source, MeshData mesh, int first) {
    Vec3f At(int i) =>
      new(
        mesh.xyz[(first + (i % 4)) * 3],
        mesh.xyz[((first + (i % 4)) * 3) + 1],
        mesh.xyz[((first + (i % 4)) * 3) + 2]
      );
    Vec3f Edge(int from, int to) => At(to).Sub(At(from));

    int start = -1;
    for (int k = 0; k < 2 && start < 0; k++) {
      Vec3f near = Edge(k, k + 1);
      Vec3f far = Edge(k + 3, k + 2);
      float cross =
        Math.Abs((near.Y * far.Z) - (near.Z * far.Y))
        + Math.Abs((near.Z * far.X) - (near.X * far.Z))
        + Math.Abs((near.X * far.Y) - (near.Y * far.X));
      float longer = far.Length() - near.Length();
      if (cross < Eps && Math.Abs(longer) > Eps)
        start = longer > 0 ? k : k + 2;
    }
    if (start < 0)
      return;

    // a and b end the short edge; d and c are the long edge's ends beside them.
    int a = start % 4,
      b = (start + 1) % 4,
      c = (start + 2) % 4,
      d = (start + 3) % 4;
    Vec3f side = Edge(a, b);
    Vec3f[] alongA = [At(a), At(b), At(d).Add(side.X, side.Y, side.Z), At(d)];
    Vec3f[] alongB = [At(a), At(b), At(c), At(c).Sub(side)];
    bool aIsSquarer =
      Math.Abs(Edge(a, d).Dot(side)) <= Math.Abs(Edge(b, c).Dot(side));
    Vec3f[] main = aIsSquarer ? alongA : alongB;
    Vec3f[] under = aIsSquarer ? alongB : alongA;

    int[] order = [a, b, c, d];
    float[] uv = new float[8];
    for (int i = 0; i < 4; i++) {
      uv[i * 2] = mesh.Uv[(first + order[i]) * 2];
      uv[(i * 2) + 1] = mesh.Uv[((first + order[i]) * 2) + 1];
    }
    int moved = aIsSquarer ? 2 : 3;
    int kept = aIsSquarer ? 3 : 2;
    for (int axis = 0; axis < 2; axis++)
      uv[(moved * 2) + axis] =
        uv[(kept * 2) + axis]
        + (aIsSquarer ? 1 : -1) * (uv[2 + axis] - uv[axis]);

    Vec3f back = Normal(source, mesh, first)?.Mul(-Behind) ?? new Vec3f();
    int[] flags = new int[4];
    int[] colours = new int[4];
    for (int i = 0; i < 4; i++) {
      flags[i] = mesh.Flags?[first + order[i]] ?? 0;
      if (mesh.Rgba != null)
        colours[i] = BitConverter.ToInt32(mesh.Rgba, (first + order[i]) * 4);
    }
    for (int i = 0; i < 4; i++) {
      int at = first + i;
      (mesh.xyz[at * 3], mesh.xyz[(at * 3) + 1], mesh.xyz[(at * 3) + 2]) = (
        main[i].X,
        main[i].Y,
        main[i].Z
      );
      (mesh.Uv[at * 2], mesh.Uv[(at * 2) + 1]) = (uv[i * 2], uv[(i * 2) + 1]);
      if (mesh.Flags != null)
        mesh.Flags[at] = flags[i];
      if (mesh.Rgba != null)
        BitConverter.GetBytes(colours[i]).CopyTo(mesh.Rgba, at * 4);
    }
    Append(mesh, mesh, first / FaceVertices, under, back, uv, colours, flags);
  }

  /// <summary>Adds a face of four corners to <paramref name="mesh"/>, with what face <paramref name="face"/> of
  /// <paramref name="from"/> carries for culling, texture and render pass.</summary>
  internal static void Append(
    MeshData mesh,
    MeshData from,
    int face,
    Vec3f[] corners,
    Vec3f shift,
    float[] uv,
    int[] colours,
    int[] flags
  ) {
    int at = mesh.VerticesCount;
    for (int i = 0; i < FaceVertices; i++)
      mesh.AddVertexWithFlags(
        corners[i].X + shift.X,
        corners[i].Y + shift.Y,
        corners[i].Z + shift.Z,
        uv[i * 2],
        uv[(i * 2) + 1],
        colours[i],
        flags[i]
      );
    foreach (int corner in (int[])[0, 1, 2, 0, 2, 3])
      mesh.AddIndex(at + corner);
    if (face < from.XyzFacesCount)
      mesh.AddXyzFace(from.XyzFaces[face]);
    if (face < from.TextureIndicesCount)
      mesh.AddTextureId(from.TextureIds[from.TextureIndices[face]]);
    if (face < from.ColorMapIdsCount) {
      if (from.FrostableBits == null)
        mesh.AddColorMapIndex(
          from.ClimateColorMapIds[face],
          from.SeasonColorMapIds[face]
        );
      else
        mesh.AddColorMapIndex(
          from.ClimateColorMapIds[face],
          from.SeasonColorMapIds[face],
          from.FrostableBits[face]
        );
    }
    if (face < from.RenderPassCount)
      mesh.AddRenderPass(from.RenderPassesAndExtraBits[face]);
  }

  /// <summary>How the face's texture coordinates run along an axis, zero for a face that does not span it.</summary>
  private static (float U, float V) UvPerBlock(
    MeshData mesh,
    int first,
    int axis
  ) {
    for (int a = first; a < first + FaceVertices; a++)
      for (int b = first; b < first + FaceVertices; b++) {
        float run = mesh.xyz[(b * 3) + axis] - mesh.xyz[(a * 3) + axis];
        bool alongAxis = run > Eps;
        for (int other = 0; other < 3; other++)
          alongAxis &=
            other == axis
            || Math.Abs(mesh.xyz[(b * 3) + other] - mesh.xyz[(a * 3) + other])
              < Eps;
        if (alongAxis)
          return (
            (mesh.Uv[b * 2] - mesh.Uv[a * 2]) / run,
            (mesh.Uv[(b * 2) + 1] - mesh.Uv[(a * 2) + 1]) / run
          );
      }
    return (0f, 0f);
  }

  private static void HoldUv(MeshData source, MeshData mesh, int first) {
    for (int coordinate = 0; coordinate < 2; coordinate++) {
      float low = float.MaxValue;
      float high = float.MinValue;
      for (int i = first; i < first + FaceVertices; i++) {
        low = Math.Min(low, source.Uv[(i * 2) + coordinate]);
        high = Math.Max(high, source.Uv[(i * 2) + coordinate]);
      }
      for (int i = first; i < first + FaceVertices; i++) {
        int at = (i * 2) + coordinate;
        mesh.Uv[at] = GameMath.Clamp(mesh.Uv[at], low, high);
      }
    }
  }

  private static void Tilt(MeshData source, MeshData mesh, int first) {
    Vec3f? now = Normal(source, mesh, first);
    if (now == null)
      return;
    int normal = VertexFlags.PackNormal(now.X, now.Y, now.Z);
    for (int i = first; i < first + FaceVertices; i++)
      mesh.Flags![i] =
        (mesh.Flags[i] & VertexFlags.ClearNormalBitMask) | normal;
  }

  /// <summary>The unit normal of a face of <paramref name="mesh"/>, on the side the source face's packed normal
  /// is on; null when the mesh carries none.</summary>
  private static Vec3f? Normal(MeshData source, MeshData mesh, int first) {
    if (mesh.Flags == null)
      return null;
    float[] packed = new float[3];
    VertexFlags.UnpackNormal(source.Flags[first], packed);
    Vec3f was = Cross(source, first);
    Vec3f now = Cross(mesh, first);
    float facing = was.X * packed[0] + was.Y * packed[1] + was.Z * packed[2];
    if (Math.Abs(facing) < Eps * Eps || now.Length() < Eps * Eps)
      return null;
    return now.Mul(Math.Sign(facing) / now.Length());
  }

  /// <summary>The cross product of the face's two diagonals, along its normal.</summary>
  private static Vec3f Cross(MeshData mesh, int first) {
    Vec3f Diagonal(int from) =>
      new(
        mesh.xyz[((first + from + 2) * 3)] - mesh.xyz[(first + from) * 3],
        mesh.xyz[((first + from + 2) * 3) + 1]
          - mesh.xyz[((first + from) * 3) + 1],
        mesh.xyz[((first + from + 2) * 3) + 2]
          - mesh.xyz[((first + from) * 3) + 2]
      );
    Vec3f a = Diagonal(0);
    Vec3f b = Diagonal(1);
    return new Vec3f(
      (a.Y * b.Z) - (a.Z * b.Y),
      (a.Z * b.X) - (a.X * b.Z),
      (a.X * b.Y) - (a.Y * b.X)
    );
  }
}
