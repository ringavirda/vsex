using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using Vintagestory.API.Client;
using Xunit;

namespace IronIndustryExpanded.Tests;

public class BenchStockMeshTests {
  // Fails when a stock drawn after strokes is not shorter by that share (mutant: LengthKept ignores done), or when
  // the last stroke's piece vanishes (mutant: the clamp to strokes - 1 removed).
  [Theory]
  [InlineData(0, 4, 1f)]
  [InlineData(1, 4, 0.75f)]
  [InlineData(2, 4, 0.5f)]
  [InlineData(4, 4, 0.25f)]
  [InlineData(2, 0, 1f)]
  public void A_worked_stock_keeps_the_share_of_its_length_left(
    int done,
    int strokes,
    float kept
  ) {
    Assert.Equal(kept, ItemBenchStock.LengthKept(done, strokes), 3);
  }

  // Fails when the shortening takes the wrong axis (mutant: always z) or touches the other extents
  // (mutant: scales all three).
  [Theory]
  [InlineData(0, 5f, 1f, 2f)]
  [InlineData(1, 1f, 6f, 2f)]
  [InlineData(2, 1f, 2f, 7f)]
  public void The_shortened_mesh_scales_its_longest_axis_about_its_middle(
    int axis,
    float x,
    float y,
    float z
  ) {
    var mesh = new MeshData(2, 0);
    mesh.AddVertex(0f, 0f, 0f, 0f, 0f);
    mesh.AddVertex(x, y, z, 0f, 0f);

    MeshData shorter = ItemBenchStock.Shortened(mesh, 0.5f);

    float[] size = [x, y, z];
    for (int a = 0; a < 3; a++) {
      float got = shorter.xyz[3 + a] - shorter.xyz[a];
      Assert.Equal(a == axis ? size[a] * 0.5f : size[a], got, 3);
    }
    Assert.Equal(size[axis], shorter.xyz[axis] + shorter.xyz[3 + axis], 3);
    Assert.Equal(x, mesh.xyz[3]);
  }
}
