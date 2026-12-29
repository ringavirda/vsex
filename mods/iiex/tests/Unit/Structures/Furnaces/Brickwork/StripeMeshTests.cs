using IronIndustryExpanded.BlockStructures.Furnaces;
using Vintagestory.API.Client;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A stripe cut of a cube shows the rows of the side texture at the stripe's height; its flat faces move to the stripe's ends.</summary>
public class StripeMeshTests {
  private static MeshData Faces() {
    var mesh = new MeshData(8, 12) { VerticesCount = 8 };
    mesh.xyz = new float[]
    {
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
    };
    mesh.Uv = new float[] { 0, 0, 1, 0, 1, 1, 0, 1, 0, 1, 1, 1, 1, 0, 0, 0 };
    return mesh;
  }

  // Fails when a flat face keeps its height (mutant: the flat branch's `toY : fromY` swapped to the old y).
  [Fact]
  public void The_top_face_moves_to_the_stripe_top() {
    MeshData mesh = Faces();

    StripeMesh.Cut(mesh, 0.25f, 0.75f);

    for (int i = 0; i < 4; i++)
      Assert.Equal(0.75f, mesh.xyz[(i * 3) + 1]);
  }

  // Fails when a side face's texture is squeezed instead of cut (mutant: the v rewrite `vFloor + (height * (vTop - vFloor))` replaced by the old v).
  [Fact]
  public void A_side_face_shows_the_texture_rows_at_the_stripe_height() {
    MeshData mesh = Faces();

    StripeMesh.Cut(mesh, 0.25f, 0.75f);

    Assert.Equal(0.25f, mesh.xyz[(4 * 3) + 1]);
    Assert.Equal(0.75f, mesh.xyz[(6 * 3) + 1]);
    Assert.Equal(0.75f, mesh.Uv[(4 * 2) + 1], 4);
    Assert.Equal(0.75f, mesh.Uv[(5 * 2) + 1], 4);
    Assert.Equal(0.25f, mesh.Uv[(6 * 2) + 1], 4);
    Assert.Equal(0.25f, mesh.Uv[(7 * 2) + 1], 4);
  }
}
