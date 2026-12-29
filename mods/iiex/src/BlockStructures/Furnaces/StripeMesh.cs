using System;
using Vintagestory.API.Client;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>Cuts the mesh of a full cube into a horizontal stripe of it, as the game's layered blocks are cut:
/// the side faces show the rows of their texture that lie at the stripe's height, not the whole texture squeezed.</summary>
public static class StripeMesh {
  private const int FaceVertices = 4;
  private const float Eps = 1e-4f;

  /// <summary>Cuts <paramref name="cube"/> to the stripe between two heights, in place.</summary>
  /// <param name="cube">The mesh of a cube spanning y 0 to 1, six faces of four vertices in a row each, each side
  /// face's texture covering its whole face. Changed in place; the caller clones a shared mesh first.</param>
  /// <param name="fromY">Height of the stripe's floor within the block, 0 to 1.</param>
  /// <param name="toY">Height of the stripe's top within the block, 0 to 1, above <paramref name="fromY"/>.</param>
  public static void Cut(MeshData cube, float fromY, float toY) {
    for (
      int first = 0;
      first + FaceVertices <= cube.VerticesCount;
      first += FaceVertices
    ) {
      bool flat = true;
      for (int i = 1; i < FaceVertices; i++)
        flat &=
          Math.Abs(cube.xyz[((first + i) * 3) + 1] - cube.xyz[(first * 3) + 1])
          < Eps;

      if (flat) {
        for (int i = 0; i < FaceVertices; i++) {
          int y = ((first + i) * 3) + 1;
          cube.xyz[y] = cube.xyz[y] > 0.5f ? toY : fromY;
        }
        continue;
      }

      float vFloor = 0f;
      float vTop = 0f;
      for (int i = 0; i < FaceVertices; i++) {
        int vertex = first + i;
        if (cube.xyz[(vertex * 3) + 1] > 0.5f)
          vTop = cube.Uv[(vertex * 2) + 1];
        else
          vFloor = cube.Uv[(vertex * 2) + 1];
      }
      for (int i = 0; i < FaceVertices; i++) {
        int vertex = first + i;
        int y = (vertex * 3) + 1;
        float height = cube.xyz[y] > 0.5f ? toY : fromY;
        cube.xyz[y] = height;
        cube.Uv[(vertex * 2) + 1] = vFloor + (height * (vTop - vFloor));
      }
    }
  }
}
