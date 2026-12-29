using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.MechanicalPower;
using Vintagestory.API.Client;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The links a chain is laid in, <see cref="ChainMesh.Build"/>.</summary>
public class ChainMeshTests {
  private const float Pitch = 1.55f;
  private const float Link = 2.2f;
  private const float Tolerance = 1e-3f;

  // Two flat links of four corners each, the second one pitch over the first.
  private static MeshData Pair() {
    MeshData mesh = new(8, 12, false, true, true, true);
    foreach (float foot in new[] { 0f, Pitch }) {
      int start = mesh.VerticesCount;
      mesh.AddVertex(-0.7f / 16f, foot / 16f, 0f, 0f, 0f);
      mesh.AddVertex(0.7f / 16f, foot / 16f, 0f, 1f, 0f);
      mesh.AddVertex(0.7f / 16f, (foot + Link) / 16f, 0f, 1f, 1f);
      mesh.AddVertex(-0.7f / 16f, (foot + Link) / 16f, 0f, 0f, 1f);
      foreach (int i in new[] { 0, 1, 2, 0, 2, 3 })
        mesh.AddIndex(start + i);
    }
    return mesh;
  }

  // The foot and top of every link a mesh holds, in voxels.
  private static IEnumerable<(float Foot, float Top)> Links(MeshData mesh) {
    for (int i = 0; i < mesh.VerticesCount; i += 4)
      yield return (mesh.xyz[i * 3 + 1] * 16f, mesh.xyz[(i + 2) * 3 + 1] * 16f);
  }

  // The eight heights. Fails when the pairs are scaled to the length, when the count is floored (pitch 1.5707 at
  // 144.5), or when a pair is put in two meshes or in the mesh its foot, not its middle, is in.
  [Theory]
  [InlineData(144.5f)]
  [InlineData(160.5f)]
  [InlineData(176.5f)]
  [InlineData(192.5f)]
  [InlineData(208.5f)]
  [InlineData(224.5f)]
  [InlineData(240.5f)]
  [InlineData(256.5f)]
  public void A_chain_is_whole_pairs_at_a_refitted_pitch(float length) {
    MeshData pair = Pair();

    MeshData[] cells = ChainMesh.Build(pair, length, Pitch);

    var links = cells
      .SelectMany((mesh, cell) => Links(mesh).Select(l => (cell, l)))
      .OrderBy(x => x.l.Foot)
      .ToList();
    int pairs = links.Count / 2;
    float fitted = length / pairs / 2f;
    Assert.InRange(fitted, 1.53f, 1.57f);
    Assert.Equal(0, links.Count % 2);
    Assert.Equal(pairs * pair.VerticesCount, cells.Sum(m => m.VerticesCount));
    Assert.Equal(pairs * pair.IndicesCount, cells.Sum(m => m.IndicesCount));
    for (int k = 0; k < pairs; k++) {
      var (cell, first) = links[2 * k];
      var (secondCell, second) = links[2 * k + 1];
      Assert.Equal(k * 2f * fitted, first.Foot, Tolerance);
      Assert.Equal(first.Foot + Pitch, second.Foot, Tolerance);
      Assert.Equal(first.Foot + Link, first.Top, Tolerance);
      Assert.Equal(second.Foot + Link, second.Top, Tolerance);
      Assert.Equal((int)((first.Foot + (Pitch + Link) / 2f) / 16f), cell);
      Assert.Equal(cell, secondCell);
    }
    Assert.Equal(links[^1].cell + 1, cells.Length);
    Assert.Equal(8, pair.VerticesCount);
    Assert.Equal(0f, pair.xyz[1]);
  }

  // Each mesh's indices reach its own vertices only, every one of them. Fails when a pair's indices are not moved
  // past the vertices already in the mesh.
  [Fact]
  public void Every_link_of_a_mesh_is_indexed() {
    MeshData[] cells = ChainMesh.Build(Pair(), 144.5f, Pitch);

    Assert.All(
      cells,
      mesh =>
        Assert.Equal(
          Enumerable.Range(0, mesh.VerticesCount),
          mesh.Indices.Take(mesh.IndicesCount).Distinct().Order()
        )
    );
  }
}
