using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Client.Tesselation;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The corner bricks of a lining course are drawn with the lining's missing corner.</summary>
[Collection(ItemViewsCollection.Name)]
public class LiningCornerTests : IClassFixture<LinedBrickTests.Loaded> {
  private const int Chunk = 34;
  private const int Middle = (Chunk * Chunk * 17) + (Chunk * 17) + 17;
  internal const int LiningTexture = 2;
  private const float Depth = 6f / 16f;
  private const string Full = "game:refractorybricks-good-tier2";

  private static TestWorld World => LinedBrickTests.Loaded.Current;

  private static int _row;

  public LiningCornerTests() {
    TileSideEnum.MoveIndex[BlockFacing.NORTH.Index] = -Chunk;
    TileSideEnum.MoveIndex[BlockFacing.SOUTH.Index] = Chunk;
    TileSideEnum.MoveIndex[BlockFacing.EAST.Index] = 1;
    TileSideEnum.MoveIndex[BlockFacing.WEST.Index] = -1;
    TileSideEnum.MoveIndex[BlockFacing.UP.Index] = Chunk * Chunk;
    TileSideEnum.MoveIndex[BlockFacing.DOWN.Index] = -Chunk * Chunk;
  }

  internal static BlockPos Site() =>
    new(9000 + System.Threading.Interlocked.Increment(ref _row) * 16, 40, 5000);

  internal static BlockPos Claimed(LiningFurnace furnace) {
    BlockPos hearth = Site();
    LiningCourse.ClaimCorners(World.Api, hearth, furnace);
    LiningCourse.ClaimCorners(World.ClientApi, hearth, furnace);
    return hearth;
  }

  private static Block Get(string code) =>
    World.World.GetBlock(new AssetLocation(code))
    ?? throw new InvalidOperationException(code);

  private static string Named((Vec3i At, BlockFacing A, BlockFacing B) c) =>
    $"{c.At.X},{c.At.Y},{c.At.Z} {c.A.Code[..1]}{c.B.Code[..1]}";

  // Fails when a turned furnace names the north or south side of a corner first (mutant: the sides of a turned
  // foot left in the order of the north frame).
  [Fact]
  public void Every_corner_names_its_west_or_east_side_first() {
    var corners = LiningFurnace
      .All.Concat(LiningFurnace.PuddlingFeet)
      .SelectMany(f => f.Corners)
      .ToList();

    Premise.NotEmpty(corners, "corners of a lining");
    Assert.All(
      corners,
      c => Assert.Equal((EnumAxis.X, EnumAxis.Z), (c.First.Axis, c.Second.Axis))
    );
  }

  // Fails when a corner is missed, taken from a cell that is lined or names another side than the bore's.
  [Fact]
  public void The_cupola_course_has_four_corners() {
    Assert.Equal(
      ["-1,3,-1 es", "-1,3,1 en", "1,3,-1 ws", "1,3,1 wn"],
      LiningFurnace
        .Cupola.Corners.Where(c => c.At.Y == 3)
        .Select(Named)
        .Order(StringComparer.Ordinal)
    );
    Assert.Equal(8, LiningFurnace.Cupola.Corners.Count);
  }

  // Fails when the blast furnace's corners are not those where two lined sides meet the bore at an edge.
  [Fact]
  public void The_blast_furnace_corners_follow_its_drawing() {
    Assert.Equal(
      ["-2,3,-2 es", "-2,3,2 en", "2,3,-2 ws", "2,3,2 wn"],
      LiningFurnace
        .Blast.Corners.Where(c => c.At.Y == 3)
        .Select(Named)
        .Order(StringComparer.Ordinal)
    );
    Assert.Equal(
      "3:4 4:4 5:4 6:8 7:8 8:4",
      string.Join(
        " ",
        LiningFurnace
          .Blast.Corners.GroupBy(c => c.At.Y)
          .OrderBy(g => g.Key)
          .Select(g => $"{g.Key}:{g.Count()}")
      )
    );
  }

  // Fails when a claim does not reach the register, or stays after it is let go.
  [Fact]
  public void A_released_hearth_has_no_corner() {
    BlockPos hearth = Claimed(LiningFurnace.Cupola);
    BlockPos corner = hearth.AddCopy(1, 3, 1);

    Assert.Equal(
      (BlockFacing.WEST, BlockFacing.NORTH),
      LiningCourse.CornerAt(EnumAppSide.Server, corner)
    );
    LiningCourse.ReleaseCorners(World.Api, hearth);
    Assert.Null(LiningCourse.CornerAt(EnumAppSide.Server, corner));
    Assert.NotNull(LiningCourse.CornerAt(EnumAppSide.Client, corner));
  }

  // Fails when hearths that claim one corner alike lose it, or that claim it differently keep it.
  [Theory]
  [InlineData(0, 1, 1, 4, true)]
  [InlineData(2, 0, 1, 3, false)]
  public void A_corner_two_hearths_claim_stands_when_they_agree(
    int east,
    int up,
    int x,
    int y,
    bool stands
  ) {
    BlockPos first = Claimed(LiningFurnace.Cupola);
    BlockPos second = first.AddCopy(east, up, 0);
    BlockPos corner = first.AddCopy(x, y, 1);
    LiningCourse.ClaimCorners(World.Api, second, LiningFurnace.Cupola);

    Assert.Equal(
      stands,
      LiningCourse.CornerAt(EnumAppSide.Server, corner) != null
    );

    LiningCourse.ReleaseCorners(World.Api, second);
    Assert.NotNull(LiningCourse.CornerAt(EnumAppSide.Server, corner));
  }

  // Fails when a hearth's block entity claims no corners, or keeps them after it is removed or unloaded.
  [Theory]
  [InlineData(true, true)]
  [InlineData(true, false)]
  [InlineData(false, true)]
  [InlineData(false, false)]
  public void The_hearth_entity_claims_and_releases(bool blast, bool removed) {
    BreakReturnsTests.Register();
    var (world, _, pos) = BreakReturnsTests.StandBlock(
      blast
        ? BlockColdBlastHearth.Definitions("iiex").Single()
        : BlockCupolaHearth.Definitions("iiex").Single(),
      blast ? "iiex:furnace-coldblasthearth-n" : "iiex:furnace-cupolahearth-n",
      0
    );
    BlockEntity hearth = world.GetBlockEntity(pos)!;
    BlockPos corner = blast ? pos.AddCopy(2, 3, 2) : pos.AddCopy(1, 3, 1);

    Assert.NotNull(LiningCourse.CornerAt(EnumAppSide.Server, corner));
    if (removed)
      hearth.OnBlockRemoved();
    else
      hearth.OnBlockUnloaded();
    Assert.Null(LiningCourse.CornerAt(EnumAppSide.Server, corner));
  }

  // The mesh of a block's own shape, one quad an enabled face, turned as the blocktype turns it.
  private static MeshData Mesh(Block block) {
    var shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          block.Shape.Base.Path + ".json"
        )
      )
    );
    var mesh = new MeshData(4, 6) {
      Flags = new int[4],
      XyzFaces = new byte[1],
      TextureIndices = new byte[1],
      TextureIds = new int[1],
    };
    float turn = -block.Shape.rotateY * GameMath.DEG2RAD;
    void Draw(JToken element) {
      float[] from = [.. element["from"]!.Values<float>()];
      float[] to = [.. element["to"]!.Values<float>()];
      float own =
        -(element["rotationY"]?.Value<float>() ?? 0) * GameMath.DEG2RAD;
      float[] origin =
      [
        .. element["rotationOrigin"]?.Values<float>() ?? [0, 0, 0],
      ];
      foreach (JProperty face in ((JObject)element["faces"]!).Properties()) {
        if (face.Value["enabled"]?.Value<bool>() == false)
          continue;
        (int axis, bool high) = face.Name switch {
          "west" => (0, false),
          "east" => (0, true),
          "down" => (1, false),
          "up" => (1, true),
          "north" => (2, false),
          _ => (2, true),
        };
        int u = axis == 0 ? 2 : 0;
        int v = axis == 1 ? 2 : 1;
        int at = mesh.VerticesCount;
        foreach ((int a, int b) in new[] { (0, 0), (1, 0), (1, 1), (0, 1) }) {
          float[] p = new float[3];
          p[axis] = high ? to[axis] : from[axis];
          p[u] = a == 0 ? from[u] : to[u];
          p[v] = b == 0 ? from[v] : to[v];
          Turn(p, origin[0], origin[2], own);
          Turn(p, 8, 8, turn);
          mesh.AddVertexWithFlags(p[0] / 16, p[1] / 16, p[2] / 16, a, b, -1, 0);
        }
        foreach (int corner in (int[])[0, 1, 2, 0, 2, 3])
          mesh.AddIndex(at + corner);
        mesh.AddXyzFace(0);
        mesh.AddTextureId(
          (string)face.Value["texture"]! == "#lining"
          || block.Code.Path.Contains("-tier")
            ? LiningTexture
            : 1
        );
      }
    }
    foreach (JToken element in shape["elements"]!)
      Draw(element);
    return mesh;
  }

  private static void Turn(float[] p, float x, float z, float angle) {
    if (angle == 0)
      return;
    float dx = p[0] - x;
    float dz = p[2] - z;
    p[0] = x + (dx * GameMath.Cos(angle)) - (dz * GameMath.Sin(angle));
    p[2] = z + (dx * GameMath.Sin(angle)) + (dz * GameMath.Cos(angle));
  }

  internal sealed record Quad(float[][] Corners, int Texture) {
    public float Low(int axis) => Corners.Min(c => c[axis]);

    public float High(int axis) => Corners.Max(c => c[axis]);

    public bool Square =>
      Corners
        .Zip(Corners.Skip(1))
        .All(e =>
          e.First.Zip(e.Second).Count(x => Math.Abs(x.First - x.Second) > 1e-4f)
          <= 1
        );

    public override string ToString() =>
      Texture
      + ":"
      + string.Join(
        " ",
        Corners.Select(c => string.Join(",", c.Select(x => x.ToString("F3"))))
      );
  }

  internal static List<Quad> Quads(MeshData mesh) =>
    [
      .. Enumerable
        .Range(0, mesh.VerticesCount / 4)
        .Select(f => new Quad(
          [
            .. Enumerable
              .Range(f * 4, 4)
              .Select(i => mesh.xyz[(i * 3)..((i * 3) + 3)]),
          ],
          mesh.TextureIds[mesh.TextureIndices[f]]
        )),
    ];

  // What the tesselator is handed for the brick, with the blocks named beside it; the second mesh is the source.
  private static (MeshData Drawn, MeshData Source) Draw(
    string code,
    BlockPos at,
    params (BlockFacing Face, string Code)[] beside
  ) => DrawAmong(code, at, [.. beside.Select(b => (b.Face.Normali, b.Code))]);

  // As Draw, with the blocks given by their offset from the brick, one cell at most on each axis.
  internal static (MeshData Drawn, MeshData Source) DrawAmong(
    string code,
    BlockPos at,
    IEnumerable<(Vec3i Offset, string Code)> blocks
  ) {
    Block block = Get(code);
    Block[] around = new Block[Chunk * Chunk * Chunk];
    Array.Fill(around, World.World.GetBlock(0));
    foreach ((Vec3i to, string next) in blocks)
      if (next != "game:air")
        around[Middle + (((to.Y * Chunk) + to.Z) * Chunk) + to.X] = Get(next);
    ICoreClientAPI capi = World.ClientApi;
    capi.TesselatorManager.GetDefaultBlockMesh(Arg.Any<Block>())
      .Returns(call => Mesh(call.Arg<Block>()));
    MeshData source = Mesh(block);
    MeshData drawn = source;
    int[] light = new int[24];
    object was = ReflectionHelpers.GetField(block, "api")!;
    ReflectionHelpers.SetField(block, "api", capi);
    try {
      block.OnJsonTesselation(ref drawn, ref light, at, around, Middle);
    } finally {
      ReflectionHelpers.SetField(block, "api", was);
    }
    return (drawn, source);
  }

  private static (BlockFacing, string)[] Lined(BlockFacing x, BlockFacing z) =>
    [(x, Full), (z, "iiex:bandedbrick-lined-red-n")];

  // The corner is covered once on the top and on the bottom, by lining, and nothing else stands in it.
  private static void AssertClosed(
    MeshData source,
    MeshData drawn,
    BlockFacing x,
    BlockFacing z
  ) {
    List<Quad> quads = Quads(drawn);
    foreach (int y in new[] { 0, 1 })
      for (float a = 0.5f / 16; a < 1; a += 1f / 16)
        for (float b = 0.5f / 16; b < 1; b += 1f / 16) {
          bool corner =
            (x.Normali.X < 0 ? a < Depth : a > 1 - Depth)
            && (z.Normali.Z < 0 ? b < Depth : b > 1 - Depth);
          var over = quads
            .Where(q =>
              q.Square
              && Math.Abs(q.Low(1) - y) < 1e-4f
              && Math.Abs(q.High(1) - y) < 1e-4f
              && a > q.Low(0)
              && a < q.High(0)
              && b > q.Low(2)
              && b < q.High(2)
            )
            .ToList();
          if (corner)
            Assert.Equal(LiningTexture, Assert.Single(over).Texture);
          else {
            Assert.DoesNotContain(over, q => q.Texture == LiningTexture);
            bool covered = Quads(source)
              .Any(q =>
                q.Square
                && Math.Abs(q.Low(1) - y) < 1e-4f
                && Math.Abs(q.High(1) - y) < 1e-4f
                && a > q.Low(0)
                && a < q.High(0)
                && b > q.Low(2)
                && b < q.High(2)
              );
            Assert.Equal(covered, over.Count > 0);
          }
        }
    foreach (BlockFacing side in new[] { x, z }) {
      int axis = side.Axis == EnumAxis.X ? 0 : 2;
      int along = 2 - axis;
      float plane = side.Normali.X + side.Normali.Z > 0 ? 1 : 0;
      BlockFacing other = side == x ? z : x;
      float middle =
        other.Normali.X + other.Normali.Z > 0 ? 1 - (Depth / 2) : Depth / 2;
      Quad face = Assert.Single(
        quads,
        q =>
          Math.Abs(q.Low(axis) - plane) < 1e-4f
          && Math.Abs(q.High(axis) - plane) < 1e-4f
          && middle > q.Low(along)
          && middle < q.High(along)
      );
      Assert.Equal(LiningTexture, face.Texture);
    }
  }

  // Fails when a corner is left open, keeps the brick's face in it or lays the lining over it.
  [Theory]
  [InlineData("iiex:bandedbrick-corner-red-n", 1, 1)]
  [InlineData("iiex:bandedbrick-corner-red-w", 1, -1)]
  [InlineData("iiex:bandedbrick-corner-red-s", -1, -1)]
  [InlineData("iiex:bandedbrick-corner-red-e", -1, 1)]
  [InlineData("iiex:bandedbrick-plain-red", 1, 1)]
  [InlineData("iiex:hoopedbrick-corner-red-n", 1, -1)]
  [InlineData("iiex:hoopedbrick-corner-red-s", -1, 1)]
  [InlineData("iiex:hoopedbrick-corner-red-w", -1, -1)]
  [InlineData("iiex:hoopedbrick-corner-red-e", 1, 1)]
  public void A_corner_between_linings_is_closed(string brick, int dx, int dz) {
    BlockPos hearth = Claimed(LiningFurnace.Cupola);
    BlockFacing x = dx > 0 ? BlockFacing.WEST : BlockFacing.EAST;
    BlockFacing z = dz > 0 ? BlockFacing.NORTH : BlockFacing.SOUTH;

    var (drawn, source) = Draw(brick, hearth.AddCopy(dx, 3, dz), Lined(x, z));

    AssertClosed(source, drawn, x, z);
    Assert.Equal(Quads(Mesh(Get(brick))), Quads(source), new SameQuad());
  }

  // Fails when a brick on a leaning corner of the blast furnace loses its lean or its lining.
  [Fact]
  public void A_leaning_corner_is_closed_and_leans() {
    BlockPos hearth = Claimed(LiningFurnace.Blast);
    LeaningWall.Claim(World.ClientApi, hearth, 0);

    var (drawn, source) = Draw(
      "iiex:bandedbrick-face-red-w",
      hearth.AddCopy(-2, 6, -1),
      Lined(BlockFacing.EAST, BlockFacing.SOUTH)
    );

    LeaningWall.Release(World.ClientApi, hearth);
    AssertClosed(source, drawn, BlockFacing.EAST, BlockFacing.SOUTH);
    Assert.Contains(Quads(drawn), q => q.Low(0) < -1e-4f);
  }

  private sealed class SameQuad : IEqualityComparer<Quad> {
    public bool Equals(Quad? a, Quad? b) => a?.ToString() == b?.ToString();

    public int GetHashCode(Quad q) => q.ToString().GetHashCode();
  }

  // Fails when a face wholly inside the corner stays.
  [Fact]
  public void Nothing_of_the_brick_stays_in_the_corner() {
    BlockPos hearth = Claimed(LiningFurnace.Cupola);
    bool Within(Quad q) =>
      q.Texture != LiningTexture
      && q.High(0) < Depth + 1e-4f
      && q.High(2) < Depth + 1e-4f
      && (q.High(0) - q.Low(0)) + (q.High(2) - q.Low(2)) > 1e-4f;

    var (drawn, source) = Draw(
      "iiex:bandedbrick-end-red-n",
      hearth.AddCopy(1, 3, 1),
      Lined(BlockFacing.WEST, BlockFacing.NORTH)
    );

    Assert.Contains(Quads(source), Within);
    Assert.DoesNotContain(Quads(drawn), Within);
  }

  // Fails when the ring's facets are cut or lost.
  [Fact]
  public void A_hooped_corner_keeps_its_outside() {
    BlockPos hearth = Claimed(LiningFurnace.Cupola);

    var (drawn, source) = Draw(
      "iiex:hoopedbrick-corner-red-n",
      hearth.AddCopy(-1, 3, 1),
      Lined(BlockFacing.EAST, BlockFacing.NORTH)
    );
    var (closed, _) = Draw(
      "iiex:hoopedbrick-corner-red-n",
      hearth.AddCopy(1, 3, -1),
      Lined(BlockFacing.WEST, BlockFacing.SOUTH)
    );

    Assert.NotSame(source, drawn);
    var facets = Quads(source).Where(q => !q.Square).ToList();
    Assert.NotEmpty(facets);
    var kept = Quads(closed).Select(q => q.ToString()).ToHashSet();
    Assert.All(facets, f => Assert.Contains(f.ToString(), kept));
  }

  // Fails when the side left out of the pair is not asked.
  [Theory]
  [InlineData(true, null)]
  [InlineData(false, null)]
  [InlineData(true, "game:claybricks-good-fire")]
  [InlineData(false, "iiex:bandedbrick-face-red-n")]
  public void One_neighbour_unlined_leaves_the_brick(bool first, string? other) {
    BlockPos hearth = Claimed(LiningFurnace.Cupola);
    var beside = new List<(BlockFacing, string)>
    {
      (first ? BlockFacing.NORTH : BlockFacing.WEST, Full),
    };
    if (other != null)
      beside.Add((first ? BlockFacing.WEST : BlockFacing.NORTH, other));

    var (drawn, source) = Draw(
      "iiex:bandedbrick-corner-red-n",
      hearth.AddCopy(1, 3, 1),
      [.. beside]
    );

    Assert.Same(source, drawn);
  }

  // Fails when a refractory or lined brick, or a brick off a corner, is closed.
  [Theory]
  [InlineData("iiex:bandedbrick-corner-tier1-n", 1, 1)]
  [InlineData("iiex:hoopedbrick-corner-tier1-n", 1, 1)]
  [InlineData("iiex:bandedbrick-lined-red-n", 1, 1)]
  [InlineData("iiex:hoopedbrick-linedface-red-n", 1, 1)]
  [InlineData("iiex:bandedbrick-corner-red-n", 2, 1)]
  public void Refractory_lined_and_other_bricks_are_left(
    string brick,
    int dx,
    int dz
  ) {
    BlockPos hearth = Claimed(LiningFurnace.Cupola);

    var (drawn, source) = Draw(
      brick,
      hearth.AddCopy(dx, 3, dz),
      Lined(BlockFacing.WEST, BlockFacing.NORTH)
    );

    Assert.Same(source, drawn);
  }

  // Fails when the cracks of an upright lined face brick are cut by its own shape.
  [Fact]
  public void An_upright_lined_face_cracks_on_the_lined_brick() {
    Block face = Get("iiex:bandedbrick-linedface-red-n");
    BlockPos at = Site();
    World.Accessor.SetBlock(face.BlockId, at);
    World.Accessor.SetBlock(Get(Full).BlockId, at.NorthCopy());
    ICoreClientAPI capi = World.ClientApi;
    MeshData lined = new(4, 6);
    MeshData cracked = new(4, 6);
    capi.TesselatorManager.GetDefaultBlockMesh(Arg.Any<Block>())
      .Returns(call =>
        call.Arg<Block>().Code.Path == "bandedbrick-lined-red-n" ? lined : null!
      );
    var shapes = new List<Shape>();
    capi.Tesselator.When(t =>
        t.TesselateShape(
          Arg.Any<string>(),
          Arg.Any<Shape>(),
          out Arg.Any<MeshData>(),
          Arg.Any<ITexPositionSource>(),
          Arg.Any<Vec3f>()
        )
      )
      .Do(call => {
        shapes.Add(call.ArgAt<Shape>(1));
        call[2] = cracked;
      });
    MeshData decal = new(4, 6);
    MeshData block = new(4, 6);
    object was = ReflectionHelpers.GetField(face, "api")!;
    ReflectionHelpers.SetField(face, "api", capi);
    try {
      face.GetDecal(World.World, at, null!, ref decal, ref block);
    } finally {
      ReflectionHelpers.SetField(face, "api", was);
    }

    Assert.Same(lined, block);
    Assert.Same(cracked, decal);
    Assert.DoesNotContain(
      Assert.Single(shapes).Elements,
      e => e.Name.StartsWith("Band", StringComparison.Ordinal)
    );
  }
}
