using System;
using System.Collections.Generic;
using IronIndustryExpanded.Patches.Forge;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Machines.Stock;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The hand-laid pose of a pile's pieces: fixed per place and piece, different between pieces, and small.</summary>
[Collection(HarmonyCollection.Name)]
public class HandLaidTests {
  [Fact]
  public void A_piece_lies_the_same_on_two_draws() {
    var pos = new BlockPos(120, 7, -33);

    Assert.Equal(
      HandLaid.Of(3, pos),
      HandLaid.Of(3, new BlockPos(120, 7, -33))
    );
  }

  [Fact]
  public void Two_pieces_of_a_pile_lie_differently() {
    var pos = new BlockPos(120, 7, -33);

    Assert.NotEqual(HandLaid.Of(0, pos), HandLaid.Of(1, pos));
  }

  [Fact]
  public void The_same_piece_in_two_forges_lies_differently() {
    Assert.NotEqual(
      HandLaid.Of(2, new BlockPos(120, 7, -33)),
      HandLaid.Of(2, new BlockPos(121, 7, -33))
    );
  }

  [Fact]
  public void Every_pose_stays_within_the_limits_and_is_not_square() {
    var pos = new BlockPos(5, 5, 5);
    int turned = 0;
    for (int i = 0; i < 64; i++) {
      HandLaid.Pose pose = HandLaid.Of(i, pos);
      Assert.InRange(
        pose.YawDegrees,
        -HandLaid.MaxYawDegrees,
        HandLaid.MaxYawDegrees
      );
      Assert.InRange(pose.X, -HandLaid.MaxShift, HandLaid.MaxShift);
      Assert.InRange(pose.Z, -HandLaid.MaxShift, HandLaid.MaxShift);
      if (Math.Abs(pose.YawDegrees) > 0.5f)
        turned++;
    }

    Assert.True(turned > 32, $"{turned} of 64 pieces turned");
  }

  private static MeshData Draw(ItemStack stack, MeshData single, BlockPos pos) {
    var capi = Substitute.For<ICoreClientAPI>();
    var tesselator = Substitute.For<ITesselatorAPI>();
    tesselator
      .When(t => t.TesselateItem(Arg.Any<Item>(), out MeshData _))
      .Do(ci => ci[1] = single.Clone());
    capi.Tesselator.Returns(tesselator);
    MeshData? uploaded = null;
    capi.Render.UploadMultiTextureMesh(Arg.Do<MeshData>(m => uploaded = m))
      .Returns(new MultiTextureMeshRef([], []));
    MultiTextureMeshRef vanilla = new([], []);

    ForgeStagePatch.Postfix(capi, stack, new Vec3f(), pos, ref vanilla);

    return uploaded!;
  }

  private static MeshData Draw(int count, BlockPos pos) {
    ItemStack stack = StockMeshForgeTests.Stock(WorkPiece.Fresh(Stock.Bloom));
    stack.StackSize = count;
    return Draw(stack, StockMeshForgeTests.Base(), pos);
  }

  private static MeshData Box(float length, float width, float thickness) {
    float[] xyz = new float[24];
    int n = 0;
    foreach (float x in new[] { -length / 32f, length / 32f })
      foreach (float y in new[] { 0f, thickness / 16f })
        foreach (float z in new[] { -width / 32f, width / 32f }) {
          xyz[n++] = 0.5f + x;
          xyz[n++] = y;
          xyz[n++] = 0.5f + z;
        }
    return new MeshData(8, 0) { xyz = xyz, VerticesCount = 8 };
  }

  // The piece's edge from vertex 0 to vertex 4 runs along x when square.
  private static float EdgeSlope(MeshData mesh, int piece) {
    int a = piece * 8 * 3;
    int b = a + 4 * 3;
    return mesh.xyz[b + 2] - mesh.xyz[a + 2];
  }

  // Fails when the Rotate call is dropped from the draw: every edge stays parallel.
  [Fact]
  public void A_pile_is_drawn_the_same_twice_and_pieces_are_off_parallel() {
    MeshData first = Draw(8, new BlockPos(120, 7, -33));
    MeshData second = Draw(8, new BlockPos(120, 7, -33));

    Assert.Equal(8 * 8, first.VerticesCount);
    Assert.Equal(
      first.xyz[..(first.VerticesCount * 3)],
      second.xyz[..(second.VerticesCount * 3)]
    );
    int off = 0;
    for (int i = 0; i < 8; i++)
      if (Math.Abs(EdgeSlope(first, i)) > 1e-4f)
        off++;
    Assert.True(off >= 6, $"{off} of 8 pieces off parallel");
  }

  // Fails when a lone piece skips the pose and is drawn square.
  [Fact]
  public void A_lone_piece_lies_off_parallel() {
    MeshData mesh = Draw(1, new BlockPos(120, 7, -33));

    Assert.Equal(8, mesh.VerticesCount);
    Assert.True(Math.Abs(EdgeSlope(mesh, 0)) > 1e-4f);
  }

  private static float[][] Footprint(
    ForgePile.Size size,
    int index,
    BlockPos pos
  ) {
    (float x, _, float z) = ForgePile.Offset(index, size);
    (float gx, float gz) = HandLaid.Spacing(size);
    HandLaid.Pose hand = HandLaid.Of(index, pos);
    float cx = x * (1f + gx / size.Length) + hand.X;
    float cz = z * (1f + gz / size.Width) + hand.Z;
    float yaw = hand.YawDegrees * GameMath.DEG2RAD;
    float cos = MathF.Cos(yaw),
      sin = MathF.Sin(yaw);
    var corners = new float[4][];
    int k = 0;
    foreach (
      (float sx, float sz) in new[]
      {
        (-1f, -1f),
        (1f, -1f),
        (1f, 1f),
        (-1f, 1f),
      }
    ) {
      float lx = sx * size.Length / 2f,
        lz = sz * size.Width / 2f;
      corners[k++] = [cx + lx * cos + lz * sin, cz - lx * sin + lz * cos];
    }
    return corners;
  }

  // Separation along the edge normals of both footprints; the deepest overlap, or 0 when they are apart.
  private static float Overlap(float[][] a, float[][] b) {
    float least = float.MaxValue;
    foreach (float[][] shape in new[] { a, b })
      for (int e = 0; e < 2; e++) {
        float nx = shape[e + 1][1] - shape[e][1];
        float nz = shape[e][0] - shape[e + 1][0];
        float len = MathF.Sqrt(nx * nx + nz * nz);
        nx /= len;
        nz /= len;
        (float a0, float a1) = Project(a, nx, nz);
        (float b0, float b1) = Project(b, nx, nz);
        float depth = Math.Min(a1, b1) - Math.Max(a0, b0);
        if (depth <= 0)
          return 0f;
        least = Math.Min(least, depth);
      }
    return least;
  }

  private static (float, float) Project(float[][] shape, float nx, float nz) {
    float lo = float.MaxValue,
      hi = float.MinValue;
    foreach (float[] p in shape) {
      float d = p[0] * nx + p[1] * nz;
      lo = Math.Min(lo, d);
      hi = Math.Max(hi, d);
    }
    return (lo, hi);
  }

  // Fails when the grid is not spaced by HandLaid.Spacing: edge-to-edge pieces turned and shifted overlap.
  [Theory]
  [InlineData(5f, 2f, 2f, 8)]
  [InlineData(10f, 2f, 2f, 4)]
  public void Neighbouring_pieces_never_overlap(
    float length,
    float width,
    float thickness,
    int count
  ) {
    var size = new ForgePile.Size(length, width, thickness);
    float worst = 0f;
    for (int px = 100; px < 140; px++)
      for (int pz = -60; pz < -20; pz++) {
        var pos = new BlockPos(px, 7, pz);
        for (int i = 0; i < count; i++)
          for (int j = i + 1; j < count; j++) {
            if (ForgePile.Offset(i, size).Y != ForgePile.Offset(j, size).Y)
              continue;
            worst = Math.Max(
              worst,
              Overlap(Footprint(size, i, pos), Footprint(size, j, pos))
            );
          }
      }

    Assert.Equal(0f, worst);
  }

  // Fails when the draw lays the grid without HandLaid.Spacing: the drawn rods then pass through each other.
  [Fact]
  public void Drawn_rods_never_overlap() {
    var rods = new Item {
      Code = new AssetLocation("game:rod-iron"),
      ItemId = 3,
    };
    float worst = 0f;
    for (int px = 100; px < 130; px++)
      for (int pz = -60; pz < -30; pz++) {
        var stack = new ItemStack(rods, 4);
        MeshData mesh = Draw(stack, Box(10f, 2f, 2f), new BlockPos(px, 7, pz));
        Assert.Equal(4 * 8, mesh.VerticesCount);
        for (int i = 0; i < 4; i++)
          for (int j = i + 1; j < 4; j++)
            worst = Math.Max(worst, Overlap(Drawn(mesh, i), Drawn(mesh, j)));
      }

    Assert.True(worst < 1e-3f, $"worst overlap {worst} voxel");
  }

  private static float[][] Drawn(MeshData mesh, int piece) {
    var corners = new float[4][];
    int k = 0;
    foreach (int v in new[] { 0, 4, 5, 1 }) {
      int at = (piece * 8 + v) * 3;
      corners[k++] = [mesh.xyz[at] * 16f, mesh.xyz[at + 2] * 16f];
    }
    return corners;
  }
}
