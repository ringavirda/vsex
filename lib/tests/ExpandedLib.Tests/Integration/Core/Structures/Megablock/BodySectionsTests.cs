using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Structures;

[Collection(ExHarmonyCollection.Name)]
public class BodySectionsTests {
  private sealed class Asked : BlockEntity {
    internal int Times;

    public override bool OnTesselation(
      ITerrainMeshPool mesher,
      ITesselatorAPI tessThreadTesselator
    ) {
      Times++;
      return true;
    }
  }

  // A footprint of the principal's cell and the one above it.
  private sealed class Footed : Block, IMegablockFootprint {
    public Block? PlacedBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => this;

    public List<FillerCell> ReservedCellsAt(
      IWorldAccessor world,
      BlockPos pos
    ) => [new(pos.UpCopy(), false, null)];

    public bool HasRoomAt(IWorldAccessor world, BlockPos pos) => true;

    public bool PreviewsPlacedShape => false;
  }

  [Theory]
  [InlineData(false, 0)]
  [InlineData(true, 1)]
  public void A_filler_asks_its_principal_only_once_it_is_initialised(
    bool initialised,
    int asked
  ) {
    using var w = new TestWorld();
    var at = new BlockPos(0, 0, 0);
    var principal = new Asked();
    var block = TestBlocks.Configure(new Footed(), "test:principal", 301);
    block.DrawType = EnumDrawType.JSON;
    w.Place(at, block, principal);
    if (initialised)
      w.Initialize(principal);
    var filler = new BlockEntityStructureFiller { Principal = at };
    w.Place(at.UpCopy(), w.Filler, filler);
    w.Initialize(filler);

    BodySections.AddCell(filler, null!, null!);

    Assert.Equal(asked, principal.Times);
  }

  // Fails when OnLoaded leaves LoadColorMapAnyway false, so the chunk tesselator gives a filler's cell no
  // temperature or rainfall for the tint of the faces cut to it.
  [Fact]
  public void A_loaded_filler_block_takes_its_cells_climate() {
    using var w = new TestWorld();
    w.Filler.LoadColorMapAnyway = false;
    w.Filler.OnLoaded(w.Api);

    Assert.True(w.Filler.LoadColorMapAnyway);
  }

  private static readonly HashSet<Vec3i> Row =
  [
    new(0, 0, 0),
    new(1, 0, 0),
    new(2, 0, 0),
  ];

  // A face looking up at height y, from x1 to x2 across the cell's breadth, its texture 0 to 1 along x.
  private static MeshData Top(float x1, float x2, float y) {
    MeshData mesh = new MeshData(4, 6).WithXyzFaces().WithColorMaps();
    int up = VertexFlags.PackNormal(0, 1, 0);
    mesh.AddVertexWithFlags(x1, y, 0, 0, 0, -1, up);
    mesh.AddVertexWithFlags(x2, y, 0, 1, 0, -1, up);
    mesh.AddVertexWithFlags(x2, y, 1, 1, 1, -1, up);
    mesh.AddVertexWithFlags(x1, y, 1, 0, 1, -1, up);
    mesh.AddQuadIndices(0);
    mesh.AddXyzFace((byte)BlockFacing.UP.MeshDataIndex);
    mesh.AddTextureId(7);
    mesh.AddColorMapIndex(0, 0);
    return mesh;
  }

  [Fact]
  public void A_whole_face_goes_to_the_cell_behind_its_middle_in_that_cells_frame() {
    Dictionary<Vec3i, MeshData> sections = BodySections.Split(
      Top(0.7f, 1.7f, 1f),
      [.. Row, new(1, 1, 0)]
    );

    (Vec3i cell, MeshData mesh) = Assert.Single(sections);
    Assert.Equal(new Vec3i(1, 0, 0), cell);
    Assert.Equal(-0.3f, mesh.xyz[0], 4);
    Assert.Equal(1f, mesh.xyz[1], 4);
  }

  // Fails when a face over no cell goes by its middle alone (mutant: the box distance left out of Away), or a tie of
  // the boxes is not settled by the middle (mutant: the middle's distance left out of it).
  [Theory]
  [InlineData(0.9f, 3f, 0)]
  [InlineData(0.9f, 2.5f, 2)]
  public void A_face_over_no_cell_goes_to_the_nearest_to_its_box_then_to_its_middle(
    float x1,
    float x2,
    int cell
  ) {
    Dictionary<Vec3i, MeshData> sections = BodySections.Split(
      Top(x1, x2, 0.5f),
      cell == 0 ? [new(0, 0, 0), new(1, 1, 0)] : [new(0, 0, 0), new(2, 0, 0)]
    );

    Assert.Equal(new Vec3i(cell, 0, 0), Assert.Single(sections).Key);
  }

  // Fails when a section takes another face's colours or flags.
  [Fact]
  public void A_face_keeps_its_own_colour_and_flags() {
    MeshData body = Top(0.2f, 0.8f, 1f);
    int north = VertexFlags.PackNormal(0, 0, -1);
    body.AddMeshData(Top(1.2f, 1.8f, 1f));
    for (int v = 4; v < 8; v++) {
      body.Rgba[v * 4] = 40;
      body.Flags[v] = north;
    }

    MeshData far = BodySections.Split(body, Row)[new Vec3i(1, 0, 0)];

    Assert.Equal((byte)40, far.Rgba[0]);
    Assert.Equal(north, far.Flags[0]);
  }

  // A liquid face at height y, its custom values counted up from first.
  private static MeshData Water(float x1, float x2, float y, int first) {
    MeshData mesh = Top(x1, x2, y).WithRenderpasses();
    mesh.AddRenderPass((short)EnumChunkRenderPass.Liquid);
    mesh.CustomInts = new CustomMeshDataPartInt(4) { Count = 4 };
    mesh.CustomFloats = new CustomMeshDataPartFloat(8) { Count = 8 };
    mesh.CustomShorts = new CustomMeshDataPartShort(4) { Count = 4 };
    for (int i = 0; i < 8; i++)
      mesh.CustomFloats.Values[i] = first + i;
    for (int v = 0; v < 4; v++) {
      mesh.CustomInts.Values[v] = first + v;
      mesh.CustomShorts.Values[v] = (short)(first + v);
    }
    return mesh;
  }

  // Fails when a section drops a custom part, or takes another face's values of it.
  [Fact]
  public void A_liquid_face_keeps_its_own_waves_and_flow() {
    MeshData body = Water(0.2f, 0.8f, 1f, 10);
    body.AddMeshData(Water(1.2f, 1.8f, 1f, 50));

    MeshData far = BodySections.Split(body, Row)[new Vec3i(1, 0, 0)];

    Assert.Equal(
      [50, 51, 52, 53],
      far.CustomInts.Values.Take(far.CustomInts.Count)
    );
    Assert.Equal(
      [50f, 51, 52, 53, 54, 55, 56, 57],
      far.CustomFloats.Values.Take(far.CustomFloats.Count)
    );
    Assert.Equal(
      [(short)50, 51, 52, 53],
      far.CustomShorts.Values.Take(far.CustomShorts.Count)
    );
  }

  // Fails when a body whose custom values alone changed is taken for the one given before.
  [Theory]
  [InlineData("nothing", 0)]
  [InlineData("ints", 1)]
  [InlineData("floats", 1)]
  [InlineData("shorts", 1)]
  public void A_change_of_waves_or_flow_alone_redraws_the_other_chunks(
    string changed,
    int asked
  ) {
    using var w = new TestWorld();
    // The cell above lies in the next chunk.
    var at = new BlockPos(0, 31, 0);
    var block = TestBlocks.Configure(new Footed(), "test:principal", 301);
    block.DrawType = EnumDrawType.JSON;
    w.Place(at, block);
    void Draw(MeshData mesh) {
      var pass = BodySections.Principal.Begin(w.ClientApi.World, at, block)!;
      float[]? transform = null;
      pass.Cut(ref mesh, ref transform);
      pass.End();
    }
    Draw(Water(0.2f, 0.8f, 0.5f, 10));
    int before = w.QueuedMainThreadTasks;
    MeshData next = Water(0.2f, 0.8f, 0.5f, 10);
    if (changed == "ints")
      next.CustomInts.Values[0]++;
    if (changed == "floats")
      next.CustomFloats.Values[0]++;
    if (changed == "shorts")
      next.CustomShorts.Values[0]++;

    Draw(next);

    Assert.Equal(asked, w.QueuedMainThreadTasks - before);
  }

  [Fact]
  public void A_face_over_no_cell_goes_to_the_nearest() {
    Dictionary<Vec3i, MeshData> sections = BodySections.Split(
      Top(3.2f, 3.8f, 1f),
      Row
    );

    Assert.Equal(new Vec3i(2, 0, 0), sections.Keys.Single());
  }

  // Fails when a section leaves behind what the principal's block gave its mesh.
  [Fact]
  public void A_section_carries_the_principals_pass_frost_and_flags() {
    var block = new Block {
      RenderPass = EnumChunkRenderPass.BlendNoCull,
      Frostable = true,
      VertexFlags = new VertexFlags(32),
    };

    MeshData section = BodySections.Split(Top(0.2f, 0.8f, 1f), Row, block)[
      new Vec3i(0, 0, 0)
    ];

    Assert.Equal(
      (short)EnumChunkRenderPass.BlendNoCull,
      section.RenderPassesAndExtraBits[0]
    );
    Assert.True(section.FrostableBits[0]);
    Assert.Equal(32, section.Flags[0] & 32);
  }

  // Fails when a mesh added with a matrix is cut where it was built and not where it is turned.
  [Theory]
  [InlineData(0f, true)]
  [InlineData(1f, false)]
  public void A_mesh_is_cut_where_its_matrix_puts_it(float along, bool drawn) {
    using var w = new TestWorld();
    var at = new BlockPos(0, 0, 0);
    var block = TestBlocks.Configure(new Footed(), "test:principal", 301);
    block.DrawType = EnumDrawType.JSON;
    w.Place(at, block);
    var filler = new BlockEntityStructureFiller { Principal = at };
    w.Place(at.UpCopy(), w.Filler, filler);
    w.Initialize(filler);
    float[] up = Mat4f.Create();
    Mat4f.Translate(up, up, 0, along, 0);
    MeshData mesh = Top(0.2f, 0.8f, 0.5f);
    float[]? transform = up;

    var pass = BodySections.Principal.Begin(w.World, at, block)!;

    Assert.Equal(drawn, pass.Cut(ref mesh, ref transform));
  }

  [Fact]
  public void Nothing_is_cut_where_the_principal_cannot_be() {
    using var w = new TestWorld();
    var at = new BlockPos(0, 0, 0);
    var block = TestBlocks.Configure(new Footed(), "test:principal", 301);
    block.DrawType = EnumDrawType.JSON;
    w.Place(at, block);
    var principal = new Asked();
    w.Place(at, block, principal);
    w.Initialize(principal);
    var filler = new BlockEntityStructureFiller { Principal = at };
    w.Place(at.UpCopy(), w.Filler, filler);
    w.Initialize(filler);

    BodySections.Off = true;
    try {
      BodySections.AddCell(filler, null!, null!);

      Assert.Null(BodySections.Principal.Begin(w.World, at, block));
      Assert.Equal(0, principal.Times);
    } finally {
      BodySections.Off = false;
    }
  }
}
