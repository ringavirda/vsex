using System;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The boxes and the breaking cracks of a brick in a leaning place follow its lean.</summary>
[Collection(ItemViewsCollection.Name)]
public class LeaningWallBoxTests : IClassFixture<LinedBrickTests.Loaded> {
  private static TestWorld World => LinedBrickTests.Loaded.Current;

  private static int _row;

  // A hearth part of its own for each test, claiming its wall on the world's side.
  private static BlockPos Claimed() {
    BlockPos hearth = new(
      4000 + System.Threading.Interlocked.Increment(ref _row) * 16,
      40,
      2000
    );
    LeaningWall.Claim(World.Api, hearth, 0);
    return hearth;
  }

  private static Block Get(string code) =>
    World.World.GetBlock(new AssetLocation(code));

  private static BlockPos Set(string code, BlockPos pos) {
    World.Accessor.SetBlock(Get(code).BlockId, pos);
    return pos;
  }

  private static (float, float, float, float, float, float) Of(Cuboidf b) =>
    (b.X1, b.Y1, b.Z1, b.X2, b.Y2, b.Z2);

  private static void AssertBox(
    BlockPos pos,
    float x1,
    float z1,
    float x2,
    float z2
  ) {
    Block block = World.GetBlock(pos);
    foreach (
      Cuboidf[] boxes in new[]
      {
        block.GetCollisionBoxes(World.Accessor, pos),
        block.GetSelectionBoxes(World.Accessor, pos),
      }
    ) {
      var (bx1, by1, bz1, bx2, by2, bz2) = Of(Assert.Single(boxes));
      Assert.Equal(x1 / 16f, bx1, 5);
      Assert.Equal(0f, by1, 5);
      Assert.Equal(z1 / 16f, bz1, 5);
      Assert.Equal(x2 / 16f, bx2, 5);
      Assert.Equal(1f, by2, 5);
      Assert.Equal(z2 / 16f, bz2, 5);
    }
  }

  // Fails when the depth is the lean at the course's foot, or goes outside the cell above y5.
  [Theory]
  [InlineData(4, 1.6f)]
  [InlineData(5, 4.8f)]
  [InlineData(6, 0)]
  [InlineData(7, 0)]
  [InlineData(8, 0)]
  public void A_face_brick_is_set_in_by_the_lean_at_mid_height(
    int y,
    float depth
  ) {
    BlockPos hearth = Claimed();
    int z = y < 6 ? -3 : -2;
    BlockPos at = Set("iiex:bandedbrick-face-red-n", hearth.AddCopy(0, y, z));

    AssertBox(at, 0, depth, 16, 16);
  }

  // Fails when a box is set in from another side than the brick's open one.
  [Theory]
  [InlineData("face-red-n", 0, -3, 0, 1.6f, 16, 16)]
  [InlineData("face-red-s", 0, 3, 0, 0, 16, 14.4f)]
  [InlineData("face-red-w", -3, 0, 1.6f, 0, 16, 16)]
  [InlineData("face-red-e", 3, 0, 0, 0, 14.4f, 16)]
  [InlineData("corner-red-n", 3, -3, 0, 1.6f, 14.4f, 16)]
  [InlineData("corner-red-s", -3, 3, 1.6f, 0, 16, 14.4f)]
  public void A_box_is_set_in_from_each_leaning_side(
    string brick,
    int x,
    int z,
    float x1,
    float z1,
    float x2,
    float z2
  ) {
    BlockPos hearth = Claimed();
    BlockPos at = Set("iiex:bandedbrick-" + brick, hearth.AddCopy(x, 4, z));

    AssertBox(at, x1, z1, x2, z2);
  }

  // Fails when the boxes lean without a claim, or a plain brick leans.
  [Fact]
  public void An_unclaimed_or_plain_brick_has_the_cell() {
    BlockPos hearth = Claimed();
    BlockPos plain = Set(
      "iiex:bandedbrick-plain-red",
      hearth.AddCopy(0, 4, -3)
    );
    BlockPos face = Set(
      "iiex:bandedbrick-face-red-n",
      hearth.AddCopy(1, 4, -3)
    );

    AssertBox(plain, 0, 0, 16, 16);
    LeaningWall.Release(World.Api, hearth);
    AssertBox(face, 0, 0, 16, 16);
  }

  // Fails when the lean stays on a brick a solid block turned plain, or does not come back.
  [Fact]
  public void A_solid_block_turns_the_brick_upright_until_it_goes() {
    BlockPos hearth = Claimed();
    BlockPos at = Set("iiex:bandedbrick-face-red-n", hearth.AddCopy(0, 4, -3));
    foreach (
      BlockFacing face in new[]
      {
        BlockFacing.WEST,
        BlockFacing.EAST,
        BlockFacing.SOUTH,
      }
    )
      Set("iiex:bandedbrick-plain-red", at.AddCopy(face));
    // A course's last strapped brick keeps its strap, so a second one holds the band.
    Set("iiex:bandedbrick-face-red-n", at.AddCopy(BlockFacing.WEST, 2));
    BlockPos before = at.NorthCopy();

    Set("game:refractorybricks-good-tier2", before);
    World.GetBlock(at).OnNeighbourBlockChange(World.World, at, before);
    Assert.Equal("bandedbrick-plain-red", World.GetBlock(at).Code.Path);
    AssertBox(at, 0, 0, 16, 16);

    World.Accessor.SetBlock(0, before);
    World.GetBlock(at).OnNeighbourBlockChange(World.World, at, before);
    Assert.Equal("bandedbrick-face-red-n", World.GetBlock(at).Code.Path);
    AssertBox(at, 0, 1.6f, 16, 16);
  }

  // Fails when anything set before a lined face brick, a lying slab too, stands it upright, or a solid block does not.
  [Fact]
  public void A_lined_face_brick_leans_beside_a_slab_and_not_a_solid_block() {
    BlockPos hearth = Claimed();
    BlockPos at = Set(
      "iiex:bandedbrick-linedface-red-n",
      hearth.AddCopy(0, 4, -3)
    );
    Block slab = TestBlocks.Configure(new Block(), "test:slab-down", 30000);
    slab.SideSolid = new SmallBoolArray(1 << BlockFacing.DOWN.Index);
    World.Place(at.NorthCopy(), slab);

    AssertBox(at, 0, 1.6f, 16, 16);

    Set("game:refractorybricks-good-tier2", at.NorthCopy());
    AssertBox(at, 0, 0, 16, 16);
  }

  // The north face of a cube.
  private static MeshData NorthFace() =>
    new(4, 6) {
      VerticesCount = 4,
      xyz = [0, 0, 0, 1, 0, 0, 1, 1, 0, 0, 1, 0],
      Uv = [0, 0, 1, 0, 1, 1, 0, 1],
      Flags = new int[4],
    };

  // Fails when the cracks or the mesh they are cut by stay upright, or the shared block mesh is changed.
  [Fact]
  public void The_cracks_lie_on_the_leaning_face() {
    BlockPos hearth = Claimed();
    BlockPos at = Set("iiex:bandedbrick-face-red-n", hearth.AddCopy(0, 5, -3));
    MeshData shared = NorthFace();
    MeshData decal = NorthFace();
    MeshData block = shared;

    World.GetBlock(at).GetDecal(World.World, at, null!, ref decal, ref block);

    foreach (MeshData mesh in new[] { decal, block }) {
      Assert.Equal(3.2f / 16f, mesh.xyz[2], 5);
      Assert.Equal(6.4f / 16f, mesh.xyz[(2 * 3) + 2], 5);
    }
    Assert.Equal(0f, shared.xyz[2]);
  }
}
