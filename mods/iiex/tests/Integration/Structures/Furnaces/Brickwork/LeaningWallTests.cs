using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Client.Tesselation;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cells of the cold blast furnace's wall that lean, the hearth part's claim on them and the bricks
/// drawn there.</summary>
[Collection(ItemViewsCollection.Name)]
public class LeaningWallTests : IClassFixture<LeaningWallTests.Loaded> {
  public sealed class Loaded : IDisposable {
    public TestWorld World { get; }

    public Loaded() {
      World = ItemViewsCollection.LoadIiex();
      foreach (
        Block block in World.World.Blocks.Where(b =>
          b?.Code?.Path.StartsWith("bandedbrick") == true
        )
      )
        block.OnLoadedNative(World.ClientApi);
      World
        .ClientApi.TesselatorManager.GetDefaultBlockMesh(Arg.Any<Block>())
        .Returns(ci => Mesh(World, ci.Arg<Block>()));
    }

    public void Dispose() {
      LeaningWall.Clear(EnumAppSide.Client);
      World.Dispose();
      ItemViewsCollection.Reseed();
    }
  }

  private readonly TestWorld _world;

  public LeaningWallTests(Loaded loaded) => _world = loaded.World;

  private static int _site;

  // Each test its own ground: the register is static.
  private static BlockPos Site() =>
    new(40000 + Interlocked.Increment(ref _site) * 100, 10, 40000);

  private static MeshData Mesh(TestWorld world, Block block) {
    world.DrawTesselator.TesselateBlock(block, out MeshData mesh);
    return mesh;
  }

  // The perimeter of the 7x7 courses y4 and y5 and of the 5x5 courses y6 to y8.
  private static IEnumerable<(int X, int Y, int Z, BlockFacing[] Out)> Ring() {
    for (int y = 4; y <= 8; y++) {
      int r = y < 6 ? 3 : 2;
      for (int x = -r; x <= r; x++)
        for (int z = -r; z <= r; z++) {
          List<BlockFacing> outward = [];
          if (z == -r)
            outward.Add(BlockFacing.NORTH);
          if (z == r)
            outward.Add(BlockFacing.SOUTH);
          if (x == -r)
            outward.Add(BlockFacing.WEST);
          if (x == r)
            outward.Add(BlockFacing.EAST);
          if (outward.Count > 0)
            yield return (x, y, z, [.. outward]);
        }
    }
  }

  private static List<(int X, int Y, int Z)> Claimed(
    EnumAppSide side,
    BlockPos hearth
  ) {
    List<(int X, int Y, int Z)> claimed = [];
    for (int x = -5; x <= 5; x++)
      for (int y = 0; y <= 12; y++)
        for (int z = -5; z <= 5; z++)
          if (LeaningWall.At(side, hearth.AddCopy(x, y, z)) != null)
            claimed.Add((x, y, z));
    return claimed;
  }

  // Fails when the places are chosen by the stack's glyph, which leaves out the lining, or the outward sides
  // stay as drawn under a turned furnace.
  [Theory]
  [InlineData(0)]
  [InlineData(90)]
  [InlineData(180)]
  [InlineData(270)]
  public void The_wall_has_96_leaning_places(int angle) {
    BlockPos hearth = Site();

    LeaningWall.Claim(_world.Api, hearth, angle);

    var expected = Ring().ToList();
    Assert.Equal(96, expected.Count);
    Assert.Equal(
      [24, 24, 16, 16, 16],
      expected.GroupBy(c => c.Y).Select(g => g.Count())
    );
    Assert.Equal(
      expected.Select(c => (c.X, c.Y, c.Z)).Order(),
      Claimed(EnumAppSide.Server, hearth).Order()
    );
    foreach ((int x, int y, int z, BlockFacing[] outward) in expected) {
      LeaningPlace place = LeaningWall.At(
        EnumAppSide.Server,
        hearth.AddCopy(x, y, z)
      )!;
      Assert.Equal(y - 4, place.Course);
      Assert.Equal(
        outward.Select(f => f.Code).Order(),
        place.Outward.Select(f => f.Code).Order()
      );
    }
    foreach (int y in new[] { 6, 7 })
      foreach ((int x, int z) in new[] { (0, -2), (0, 2), (-2, 0), (2, 0) })
        Assert.NotNull(
          LeaningWall.At(EnumAppSide.Server, hearth.AddCopy(x, y, z))
        );
    LeaningWall.Release(_world.Api, hearth);
  }

  // Fails when a place's course is counted one off.
  [Fact]
  public void The_wall_narrows_from_112_to_80_voxels() {
    BlockPos hearth = Site();
    LeaningWall.Claim(_world.Api, hearth, 0);

    float Width(int y) {
      int reach = Enumerable
        .Range(0, 6)
        .Last(r =>
          LeaningWall.At(EnumAppSide.Server, hearth.AddCopy(0, y, -r)) != null
        );
      int course =
        4
        + LeaningWall
          .At(EnumAppSide.Server, hearth.AddCopy(0, y, -reach))!
          .Course;
      return 2 * ((reach * 16) + 8 - LeaningBrickMesh.FootDepth(course));
    }

    float[] widths = [.. Enumerable.Range(4, 5).Select(Width)];
    float[] expected = [112f, 105.6f, 99.2f, 92.8f, 86.4f];
    for (int i = 0; i < expected.Length; i++)
      Assert.Equal(expected[i], widths[i], 3);
    Assert.Equal(80f, widths[4] - (2 * 16 * LeaningBrickMesh.Slope), 3);
    Assert.DoesNotContain(
      Claimed(EnumAppSide.Server, hearth),
      c => c.Y is 3 or 9
    );
    LeaningWall.Release(_world.Api, hearth);
  }

  private BlockEntityBlastFurnaceCold Hearth(BlockPos pos, ICoreAPI api) {
    var furnace = new BlockEntityBlastFurnaceCold {
      Pos = pos,
      Block = _world.World.GetBlock(
        new AssetLocation("iiex:furnace-coldblasthearth-n")
      ),
    };
    _world.Place(pos, furnace.Block, furnace);
    furnace.Initialize(api);
    return furnace;
  }

  private bool[] TakeMarks(BlockPos hearth) =>
    [
      .. Ring()
        .Select(c => _world.TakeRedrawMark(hearth.AddCopy(c.X, c.Y, c.Z))),
    ];

  // Fails when the hearth part claims nothing, keeps its claim when broken or unloaded, or leaves the
  // client's places unmarked.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void The_hearth_claims_and_lets_go(bool unloaded) {
    BlockPos pos = Site();
    TakeMarks(pos);

    BlockEntityBlastFurnaceCold furnace = Hearth(pos, _world.ClientApi);

    Assert.Equal(96, Claimed(EnumAppSide.Client, pos).Count);
    Assert.DoesNotContain(false, TakeMarks(pos));

    if (unloaded)
      furnace.OnBlockUnloaded();
    else
      furnace.OnBlockRemoved();

    Assert.Empty(Claimed(EnumAppSide.Client, pos));
    Assert.DoesNotContain(false, TakeMarks(pos));
  }

  // Fails when the register takes the last claim of a shared place instead of leaving it upright.
  [Fact]
  public void Places_two_hearths_share_stay_upright() {
    BlockPos first = Site();
    BlockPos second = first.AddCopy(6, 0, 0);
    LeaningWall.Claim(_world.Api, first, 0);
    LeaningWall.Claim(_world.Api, second, 0);
    BlockPos shared = first.AddCopy(3, 4, 0);

    Assert.Null(LeaningWall.At(EnumAppSide.Server, shared));
    Assert.NotNull(LeaningWall.At(EnumAppSide.Server, first.AddCopy(-3, 4, 0)));

    LeaningWall.Release(_world.Api, second);

    Assert.NotNull(LeaningWall.At(EnumAppSide.Server, shared));
    LeaningWall.Release(_world.Api, first);
  }

  // Fails when the two sides of one game share a claim.
  [Fact]
  public void Letting_go_on_the_server_leaves_the_client() {
    BlockPos hearth = Site();
    LeaningWall.Claim(_world.Api, hearth, 0);
    LeaningWall.Claim(_world.ClientApi, hearth, 0);

    LeaningWall.Release(_world.Api, hearth);

    Assert.Empty(Claimed(EnumAppSide.Server, hearth));
    Assert.Equal(96, Claimed(EnumAppSide.Client, hearth).Count);
    LeaningWall.Release(_world.ClientApi, hearth);
  }

  // Fails when a disposed mod system leaves its side's claims.
  [Fact]
  public void Disposing_the_mod_system_clears_its_side() {
    BlockPos hearth = Site();
    LeaningWall.Claim(_world.Api, hearth, 0);
    LeaningWall.Claim(_world.ClientApi, hearth, 0);
    var system = new IronIndustryExpandedModSystem();
    ReflectionHelpers.SetField(system, "_side", EnumAppSide.Server);

    system.Dispose();

    Assert.Empty(Claimed(EnumAppSide.Server, hearth));
    Assert.Equal(96, Claimed(EnumAppSide.Client, hearth).Count);
    LeaningWall.Release(_world.ClientApi, hearth);
  }

  // Fails when a write empties the published places before it fills them.
  [Fact]
  public async Task A_reader_never_sees_a_half_written_register() {
    BlockPos steady = Site();
    BlockPos coming = Site();
    BlockPos read = steady.AddCopy(0, 4, -3);
    LeaningWall.Claim(_world.Api, steady, 0);
    using var done = new CancellationTokenSource();
    int reads = 0;
    Task reader = Task.Run(() => {
      while (!done.IsCancellationRequested) {
        LeaningPlace? place = LeaningWall.At(EnumAppSide.Server, read);
        Assert.NotNull(place);
        Assert.Equal(0, place.Course);
        Assert.Equal(BlockFacing.NORTH, Assert.Single(place.Outward));
        Interlocked.Increment(ref reads);
      }
    });
    SpinWait.SpinUntil(() => Volatile.Read(ref reads) > 0, 5000);

    for (int i = 0; i < 200 && !reader.IsCompleted; i++) {
      LeaningWall.Claim(_world.Api, coming, 0);
      LeaningWall.Release(_world.Api, coming);
    }
    done.Cancel();

    await reader;
    Assert.True(reads > 0);
    LeaningWall.Release(_world.Api, steady);
  }

  private Block Brick(string kind, string side) =>
    _world.World.GetBlock(
      new AssetLocation($"iiex:bandedbrick-{kind}-red-{side}")
    );

  private MeshData Drawn(
    Block block,
    BlockPos pos,
    MeshData upright,
    Block? before = null
  ) {
    MeshData mesh = upright;
    int[] light = new int[24];
    Block air = _world.World.GetBlock(0);
    // The game fills the neighbour offsets when a chunk tesselator starts; no test starts one.
    int[] offsets = TileSideEnum.MoveIndex;
    int[] saved = [.. offsets];
    try {
      const int middle = 13;
      foreach (BlockFacing f in BlockFacing.ALLFACES)
        offsets[f.Index] =
          f.Normali.X + (((f.Normali.Y * 3) + f.Normali.Z) * 3);
      Block[] around = [.. Enumerable.Repeat(air, 27)];
      if (before != null)
        around[
          middle
            + offsets[
              BlockFacing.FromFirstLetter(block.Code.Path.Split('-')[3]).Index
            ]
        ] = before;
      block.OnJsonTesselation(ref mesh, ref light, pos, around, middle);
    } finally {
      saved.CopyTo(offsets, 0);
    }
    return mesh;
  }

  // Fails when a brick leans on a side it has no band on, on a side that does not face out, or with its
  // bands taken as drawn on the north whatever its turn.
  [Theory]
  [InlineData("face", "n", 0, -3, new[] { "north" })]
  [InlineData("face", "w", -3, 0, new[] { "west" })]
  [InlineData("corner", "n", 3, -3, new[] { "north", "east" })]
  [InlineData("corner", "w", -3, -3, new[] { "north", "west" })]
  [InlineData("corner", "n", -3, -3, new[] { "north" })]
  [InlineData("face", "s", 0, -3, new string[0])]
  public void A_brick_leans_on_its_outward_banded_sides(
    string kind,
    string side,
    int x,
    int z,
    string[] leaning
  ) {
    BlockPos hearth = Site();
    LeaningWall.Claim(_world.ClientApi, hearth, 0);
    Block block = Brick(kind, side);
    MeshData upright = Mesh(_world, block);

    MeshData drawn = Drawn(block, hearth.AddCopy(x, 4, z), upright);

    if (leaning.Length == 0)
      Assert.Same(upright, drawn);
    else {
      MeshData expected = LeaningBrickMesh.Lean(
        upright,
        [.. leaning.Select(BlockFacing.FromCode)],
        0f
      );
      Assert.NotEqual(upright.xyz, expected.xyz);
      Assert.Equal(
        expected.xyz.Take(expected.VerticesCount * 3),
        drawn.xyz.Take(drawn.VerticesCount * 3)
      );
    }
    LeaningWall.Release(_world.ClientApi, hearth);
  }

  // Fails when a brick away from any hearth is drawn from a copy.
  [Theory]
  [InlineData("face")]
  [InlineData("corner")]
  [InlineData("end")]
  [InlineData("linedface")]
  public void Without_a_hearth_the_mesh_is_the_very_same(string kind) {
    Block block = Brick(kind, "n");
    MeshData upright = Mesh(_world, block);

    Assert.Same(upright, Drawn(block, Site(), upright));
  }

  private static IEnumerable<(float X, float Y, float Z)> Vertices(
    MeshData mesh
  ) =>
    Enumerable
      .Range(0, mesh.VerticesCount)
      .Select(v =>
        (mesh.xyz[v * 3], mesh.xyz[(v * 3) + 1], mesh.xyz[(v * 3) + 2])
      );

  // Fails when the lined face stays upright, or the lean reaches behind the block's middle.
  [Theory]
  [InlineData(6)]
  [InlineData(7)]
  public void A_lined_face_leans_with_the_face_beside_it(int y) {
    BlockPos hearth = Site();
    LeaningWall.Claim(_world.ClientApi, hearth, 0);
    BlockPos at = hearth.AddCopy(0, y, -2);
    float foot = LeaningBrickMesh.FootDepth(y) / 16f;
    MeshData upright = Mesh(_world, Brick("linedface", "n"));

    // The vertices on the sloping face or proud of it.
    List<(double, double, double)> Outer(MeshData mesh) =>
      [
        .. Vertices(mesh)
          .Where(v => v.Z <= foot + (LeaningBrickMesh.Slope * v.Y) + 1e-4f)
          .Select(v =>
            (Math.Round(v.X, 3), Math.Round(v.Y, 3), Math.Round(v.Z, 3))
          )
          .Distinct()
          .Order(),
      ];

    MeshData lined = Drawn(Brick("linedface", "n"), at, upright);
    MeshData face = Drawn(
      Brick("face", "n"),
      at,
      Mesh(_world, Brick("face", "n"))
    );

    Assert.NotEmpty(Outer(face));
    Assert.Equal(Outer(face), Outer(lined));
    int lining = 0;
    for (int first = 0; first < upright.VerticesCount; first += 4) {
      var quad = Vertices(upright).Skip(first).Take(4).ToList();
      if (quad.Any(v => v.Z < (10f / 16f) - 1e-4f))
        continue;
      lining++;
      Assert.Equal(quad, Vertices(lined).Skip(first).Take(4));
    }
    Assert.Equal(5, lining);
    LeaningWall.Release(_world.ClientApi, hearth);
  }

  // Fails when a lined face with a block against it keeps its band, leans, or does not take the band back.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  public void A_covered_lined_face_is_drawn_lined_and_upright(string side) {
    BlockPos hearth = Site();
    LeaningWall.Claim(_world.ClientApi, hearth, 0);
    BlockPos at = hearth.AddCopy(side == "n" ? 0 : 2, 6, side == "n" ? -2 : 0);
    Block block = Brick("linedface", side);
    MeshData upright = Mesh(_world, block);
    Block solid = _world.World.GetBlock(
      new AssetLocation("game:refractorybricks-good-tier2")
    );
    // Past the face the lined brick ends at: only the band reaches there.
    bool Banded(MeshData mesh) =>
      Vertices(mesh)
        .Any(v =>
          v.X < -1e-4f || v.X > 1.0001f || v.Z < -1e-4f || v.Z > 1.0001f
        );

    MeshData covered = Drawn(block, at, upright, solid);

    Assert.True(Banded(upright));
    Assert.False(Banded(covered));
    Assert.Equal(Mesh(_world, Brick("lined", side)).xyz, covered.xyz);
    Assert.True(Banded(Drawn(block, at, upright)));
    LeaningWall.Release(_world.ClientApi, hearth);
  }
}
