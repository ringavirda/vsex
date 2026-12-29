using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Vintagestory.API.Client;

namespace ExpandedLib.Testing;

/// <summary>The faces of tesselated shapes as text, to compare meshes whose faces stand in another order.</summary>
internal static class MeshFaces {
  private const int Corners = 4;

  /// <summary>One line a face of <paramref name="meshes"/> together, sorted: its corners' places in blocks and
  /// their texture places, rounded to a ten thousandth.</summary>
  /// <param name="meshes">Meshes of four-cornered faces, as the shape tesselator makes them.</param>
  internal static string[] Of(params IEnumerable<MeshData> meshes) =>
    [
      .. meshes
        .SelectMany(mesh =>
          Enumerable
            .Range(0, mesh.VerticesCount / Corners)
            .Select(face => Face(mesh, face * Corners))
        )
        .Order(System.StringComparer.Ordinal),
    ];

  private static string Face(MeshData mesh, int first) =>
    string.Join(
      ' ',
      Enumerable
        .Range(first, Corners)
        .Select(v =>
          $"{At(mesh.xyz, v * 3)},{At(mesh.xyz, v * 3 + 1)},{At(mesh.xyz, v * 3 + 2)}"
          + $"@{At(mesh.Uv, v * 2)},{At(mesh.Uv, v * 2 + 1)}"
        )
    );

  // Adding zero turns a rounded -0 into 0.
  private static string At(float[] values, int index) =>
    (System.MathF.Round(values[index], 4) + 0f).ToString(
      "F4",
      CultureInfo.InvariantCulture
    );
}
