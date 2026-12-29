using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Molten.Puddles;

/// <summary>Builds the mesh of one puddle level: a top quad per box and a side quad per side the shape file enables.</summary>
public static class PuddleMesh {
  /// <summary>The texture coordinate along a world axis for <paramref name="local"/> in [0, 1] inside the cell at <paramref name="cell"/> on that axis; every odd cell runs it backwards, so the texture is continuous over each edge two cells share.</summary>
  public static float Fold(float local, int cell) =>
    (cell & 1) == 0 ? local : 1f - local;

  /// <summary>
  /// The mesh of <paramref name="boxes"/> in block units. The top quad sits at the box's top and projects the texture
  /// top-down; each side quad runs from the box's bottom to its top, its uv along the edge by the top 1 px band of the
  /// texture. No bottom quad.
  /// </summary>
  /// <param name="boxes">The level's boxes in 0-16 pixel space.</param>
  /// <param name="sides">Per box the sides to close, bit 1 north, 2 east, 4 south, 8 west.</param>
  /// <param name="cellX">World x of the cell; the texture runs across cells by it, see <see cref="Fold"/>.</param>
  /// <param name="cellZ">World z of the cell.</param>
  public static MeshData Build(
    Cuboidf[] boxes,
    int[] sides,
    int cellX,
    int cellZ
  ) {
    var mesh = new MeshData(boxes.Length * 20, boxes.Length * 30);
    for (int i = 0; i < boxes.Length; i++) {
      Cuboidf b = boxes[i];
      float y0 = b.Y1 / 16f;
      float y1 = b.Y2 / 16f;
      float x1 = b.X1 / 16f;
      float x2 = b.X2 / 16f;
      float z1 = b.Z1 / 16f;
      float z2 = b.Z2 / 16f;

      float fx1 = Fold(x1, cellX);
      float fx2 = Fold(x2, cellX);
      float fz1 = Fold(z1, cellZ);
      float fz2 = Fold(z2, cellZ);

      Quad(
        mesh,
        (x1, y1, z1, fx1, fz1),
        (x2, y1, z1, fx2, fz1),
        (x2, y1, z2, fx2, fz2),
        (x1, y1, z2, fx1, fz2)
      );
      if ((sides[i] & 1) != 0)
        Quad(
          mesh,
          (x1, y0, z1, fx1, 0f),
          (x2, y0, z1, fx2, 0f),
          (x2, y1, z1, fx2, y1 - y0),
          (x1, y1, z1, fx1, y1 - y0)
        );
      if ((sides[i] & 2) != 0)
        Quad(
          mesh,
          (x2, y0, z1, fz1, 0f),
          (x2, y0, z2, fz2, 0f),
          (x2, y1, z2, fz2, y1 - y0),
          (x2, y1, z1, fz1, y1 - y0)
        );
      if ((sides[i] & 4) != 0)
        Quad(
          mesh,
          (x1, y0, z2, fx1, 0f),
          (x2, y0, z2, fx2, 0f),
          (x2, y1, z2, fx2, y1 - y0),
          (x1, y1, z2, fx1, y1 - y0)
        );
      if ((sides[i] & 8) != 0)
        Quad(
          mesh,
          (x1, y0, z1, fz1, 0f),
          (x1, y0, z2, fz2, 0f),
          (x1, y1, z2, fz2, y1 - y0),
          (x1, y1, z1, fz1, y1 - y0)
        );
    }
    return mesh;
  }

  private static void Quad(
    MeshData mesh,
    params (float X, float Y, float Z, float U, float V)[] corners
  ) {
    int first = mesh.VerticesCount;
    foreach ((float x, float y, float z, float u, float v) in corners) {
      mesh.AddVertexWithFlags(x, y, z, u, v, ColorUtil.WhiteArgb, 0);
    }
    foreach (int offset in new[] { 0, 1, 2, 0, 2, 3 })
      mesh.AddIndex(first + offset);
  }
}
