using System;
using System.Linq;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The leaning courses of a wall meet head to foot; only the outer half of a brick moves.</summary>
public class LeaningBrickMeshTests {
  private static readonly BlockFacing[] North = [BlockFacing.NORTH];

  // The north face of a cube, then its up face, then an upright face through the block's middle.
  private static MeshData Faces() {
    var mesh = new MeshData(12, 18) { VerticesCount = 12, Flags = new int[12] };
    mesh.xyz =
    [
      0,
      0,
      0,
      1,
      0,
      0,
      1,
      1,
      0,
      0,
      1,
      0,
      0,
      1,
      0,
      1,
      1,
      0,
      1,
      1,
      1,
      0,
      1,
      1,
      0,
      0,
      0.5f,
      1,
      0,
      0.5f,
      1,
      1,
      0.5f,
      0,
      1,
      0.5f,
    ];
    mesh.Uv =
    [
      0,
      0,
      1,
      0,
      1,
      1,
      0,
      1,
      0,
      0,
      1,
      0,
      1,
      1,
      0,
      1,
      0,
      0,
      1,
      0,
      1,
      1,
      0,
      1,
    ];
    for (int i = 0; i < 4; i++) {
      mesh.Flags[i] = VertexFlags.PackNormal(0, 0, -1) | 5;
      mesh.Flags[4 + i] = VertexFlags.PackNormal(0, 1, 0);
    }
    return mesh;
  }

  // Voxels from the furnace's middle to the north face at a height, in the cells of ring `reach`.
  private static float Out(int course, int reach, float height) {
    MeshData mesh = LeaningBrickMesh.Lean(
      Faces(),
      North,
      LeaningBrickMesh.FootDepth(course)
    );
    int vertex = height == 0 ? 0 : 2;
    return (reach * 16) + 8 - (mesh.xyz[(vertex * 3) + 2] * 16);
  }

  // Fails under another slope (mutant: Slope = 0.25f) or a wrong foot depth.
  [Fact]
  public void Each_courses_head_meets_the_foot_of_the_next() {
    (int Course, int Reach)[] courses =
    [
      (4, 3),
      (5, 3),
      (6, 2),
      (7, 2),
      (8, 2),
    ];

    Assert.Equal(56f, Out(4, 3, 0), 3);
    for (int i = 0; i + 1 < courses.Length; i++)
      Assert.Equal(
        Out(courses[i].Course, courses[i].Reach, 1),
        Out(courses[i + 1].Course, courses[i + 1].Reach, 0),
        3
      );
    Assert.Equal(40f, Out(8, 2, 1), 3);
  }

  // Fails when the inner half moves too (mutant: the `<= Eps` skip removed).
  [Fact]
  public void The_inner_half_does_not_move() {
    MeshData source = Faces();

    MeshData mesh = LeaningBrickMesh.Lean(source, North, 3.2f);

    for (int vertex = 6; vertex < 12; vertex++)
      for (int axis = 0; axis < 3; axis++)
        Assert.Equal(
          source.xyz[(vertex * 3) + axis],
          mesh.xyz[(vertex * 3) + axis]
        );
    Assert.Equal(0.2f, mesh.xyz[(0 * 3) + 2], 4);
    Assert.Equal(0f, source.xyz[2]);
  }

  // Fails when the up face keeps its texture coordinates (mutant: the `v * shift` line removed).
  [Fact]
  public void The_up_face_is_cut_not_squeezed() {
    MeshData mesh = LeaningBrickMesh.Lean(Faces(), North, 3.2f);

    Assert.Equal(0.4f, mesh.xyz[(4 * 3) + 2], 4);
    Assert.Equal(0.4f, mesh.Uv[(4 * 2) + 1], 4);
    Assert.Equal(1f, mesh.Uv[(6 * 2) + 1], 4);
    Assert.Equal(1f, mesh.Uv[(2 * 2) + 1], 4);
  }

  // Fails when a grown face runs off its texture (mutant: the HoldUv call removed).
  [Fact]
  public void A_grown_face_stays_on_its_texture() {
    MeshData mesh = LeaningBrickMesh.Lean(Faces(), North, -9.6f);

    Assert.Equal(-0.4f, mesh.xyz[(4 * 3) + 2], 4);
    Assert.Equal(0f, mesh.Uv[(4 * 2) + 1], 4);
  }

  // Fails when the leaning face keeps its upright normal (mutant: the Tilt call removed).
  [Fact]
  public void The_leaning_face_takes_the_slopes_normal() {
    MeshData mesh = LeaningBrickMesh.Lean(Faces(), North, 0f);
    float length = MathF.Sqrt(1.04f);

    Assert.Equal(
      VertexFlags.PackNormal(0, 0.2f / length, -1f / length),
      mesh.Flags[0] & VertexFlags.NormalBitMask
    );
    Assert.NotEqual(
      VertexFlags.PackNormal(0, 0, -1),
      mesh.Flags[0] & VertexFlags.NormalBitMask
    );
    Assert.Equal(5, mesh.Flags[0] & 0xFF);
  }

  // The east side face of a cube.
  private static MeshData Side() {
    var mesh = new MeshData(4, 6) { VerticesCount = 4, Flags = new int[4] };
    mesh.xyz = [1, 0, 1, 1, 0, 0, 1, 1, 0, 1, 1, 1];
    mesh.Uv = [0, 0, 1, 0, 1, 1, 0, 1];
    mesh.Indices = [0, 1, 2, 0, 2, 3];
    mesh.IndicesCount = 6;
    mesh.XyzFaces = [2];
    mesh.XyzFacesCount = 1;
    for (int i = 0; i < 4; i++)
      mesh.Flags[i] = VertexFlags.PackNormal(1, 0, 0);
    return mesh;
  }

  // Fails when a trapezoid stays one quad (mutant: the Split call removed).
  [Fact]
  public void A_trapezoid_face_is_drawn_as_two_parallelograms() {
    MeshData mesh = LeaningBrickMesh.Lean(Side(), North, 0f);

    Assert.Equal(8, mesh.VerticesCount);
    Assert.Equal(12, mesh.IndicesCount);
    Assert.Equal(2, mesh.XyzFacesCount);
    for (int first = 0; first < 8; first += 4)
      for (int axis = 0; axis < 3; axis++)
        Assert.Equal(
          mesh.xyz[(first * 3) + axis] + mesh.xyz[((first + 2) * 3) + axis],
          mesh.xyz[((first + 1) * 3) + axis] + mesh.xyz[((first + 3) * 3) + axis],
          4
        );
    foreach (
      (float y, float z) in new[] { (0f, 1f), (0f, 0f), (1f, 0.2f), (1f, 1f) }
    )
      Assert.Contains(
        Enumerable.Range(0, 8),
        v =>
          Math.Abs(mesh.xyz[(v * 3) + 1] - y) < 1e-4
          && Math.Abs(mesh.xyz[(v * 3) + 2] - z) < 1e-4
      );
  }
}
