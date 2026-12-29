using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using IronIndustryExpanded.BlockStructures.OreProcessing.BlockEntities;
using IronIndustryExpanded.BlockStructures.OreProcessing.Blocks;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the bedding floor's entity hands the chunk tesselator: the built shell and a piece for
/// each drawn course.</summary>
public class BeddingFloorRenderTests {
  private readonly List<Shape> _shapes = [];
  private readonly List<ITexPositionSource> _sources = [];
  private readonly ITerrainMeshPool _pool = Substitute.For<ITerrainMeshPool>();
  private readonly ITesselatorAPI _tesselator =
    Substitute.For<ITesselatorAPI>();

  public BeddingFloorRenderTests() {
    _tesselator
      .When(x =>
        x.TesselateShape(
          Arg.Any<CollectibleObject>(),
          Arg.Any<Shape>(),
          out Arg.Any<MeshData>(),
          Arg.Any<Vec3f>(),
          Arg.Any<int?>(),
          Arg.Any<string[]>()
        )
      )
      .Do(ci => {
        _shapes.Add(ci.Arg<Shape>());
        ci[2] = new MeshData();
      });
    _tesselator
      .When(x =>
        x.TesselateShape(
          Arg.Any<string>(),
          Arg.Any<Shape>(),
          out Arg.Any<MeshData>(),
          Arg.Any<ITexPositionSource>(),
          Arg.Any<Vec3f>(),
          Arg.Any<int>(),
          Arg.Any<byte>(),
          Arg.Any<byte>(),
          Arg.Any<int?>(),
          Arg.Any<string[]>()
        )
      )
      .Do(ci => {
        _shapes.Add(ci.Arg<Shape>());
        _sources.Add(ci.Arg<ITexPositionSource>());
        ci[2] = new MeshData();
      });
  }

  // The twin the client draws from, a bed of ore laid on the server and synced across.
  private BlockEntityBeddingFloor Twin(BeddingFloorRig rig) =>
    (BlockEntityBeddingFloor)Stand(rig).Twin;

  private ClientTwin Stand(BeddingFloorRig rig) {
    TestWorld w = rig.World;
    rig.Block.Shape = new CompositeShape {
      Base = new AssetLocation("iiex:ore/beddingfloor"),
      SelectiveElements = ["Floor/*", "BackWall/*"],
    };
    rig.Ore.Textures = new() {
      ["all"] = new CompositeTexture(new AssetLocation("game:item/ore")),
    };
    w.ClientApi.BlockTextureAtlas.GetOrInsertTexture(
        Arg.Any<CompositeTexture>(),
        out Arg.Any<int>(),
        out Arg.Any<TextureAtlasPosition>(),
        Arg.Any<float>()
      )
      .Returns(true);

    rig.Lime.Textures = [];
    w.ClientApi.Assets.Exists(Arg.Any<AssetLocation>())
      .Returns(ci => !ci.Arg<AssetLocation>().Path.Contains("missing"));

    ClientTwin twin = ClientTwin.Stand(w, rig.Be)[0];
    var be = (BlockEntityBeddingFloor)twin.Twin;
    BeddingFloorRig.Build(be, 1);
    rig.Lay(rig.Ore, 5);
    twin.Sync();
    return twin;
  }

  // Fails when the built shell is not tesselated or not added to the chunk's mesh, or the entity returns false and
  // leaves the block's own mesh to the chunk: the construction behaviour suppresses the block's mesh and nothing animates.
  [Fact]
  public void The_built_shell_is_tesselated_with_the_elements_built_so_far() {
    BlockEntityBeddingFloor be = Twin(new BeddingFloorRig());

    bool skipsBlockMesh = be.OnTesselation(_pool, _tesselator);

    Assert.True(skipsBlockMesh);
    Assert.Equal(
      2,
      _pool.ReceivedCalls().Count(c => c.GetMethodInfo().Name == "AddMeshData")
    );
    Shape shell = Assert.Single(
      _shapes,
      s => s.Elements.Any(e => e.Name == "Floor")
    );
    Assert.Equal(
      ["BackWall", "Floor"],
      shell.Elements.Select(e => e.Name).Order()
    );
  }

  // Fails when the construction behaviour pools the built stages beside the entity's own shell.
  [Fact]
  public void The_built_shell_is_drawn_once() {
    var world = new TestWorld { ClientTesselates = true };
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    ExBlockDef filler = ExDefinitions
      .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
      .Single();
    world.DefineBlock(filler, DefinitionCodes.Expand(filler).First());
    foreach (ExBlockDef def in BlockBeddingFloor.Definitions("iiex")) {
      Block block = world.DefineBlock(def, DefinitionCodes.Expand(def).First());
      world.Accessor.SetBlock(block.Id, BeddingFloorRig.At);

      Assert.False(
        Assert.Single(DrawnCell.Of(world, BeddingFloorRig.At).Meshes).FromBlock
      );
    }
  }

  // Fails when a course's faces are set on ShapeElement.Faces, which the tesselator never reads, so the
  // piece has no resolved face and draws nothing.
  [Fact]
  public void Each_drawn_course_piece_carries_resolved_faces_with_the_layer_texture() {
    var rig = new BeddingFloorRig();
    BlockEntityBeddingFloor be = Twin(rig);
    int pieces = BeddingGeometry.Pieces(be.Bed, be.Seed).Count;

    be.OnTesselation(_pool, _tesselator);

    Shape bed = Assert.Single(
      _shapes,
      s => s.Elements.Any(e => e.Name.StartsWith("l"))
    );
    Assert.Equal(pieces, bed.Elements.Length);
    Assert.All(bed.Elements, e => Assert.True(e.HasFaces(), e.Name));
    Assert.All(
      bed.Elements.SelectMany(e => e.FacesResolved).Where(f => f != null),
      f => Assert.Equal(be.Bed.Layers[0].Code, f.Texture)
    );
  }

  // Fails when a layer the client cannot draw is left without a position (mutant: ResolveTextures back to TryInsert
  // for the textured alone): its pieces are drawn with faces, in the unknown texture.
  [Fact]
  public void A_layer_the_client_cannot_draw_is_drawn_in_the_unknown_texture() {
    var rig = new BeddingFloorRig();
    ClientTwin twin = Stand(rig);
    var be = (BlockEntityBeddingFloor)twin.Twin;
    var unknown = new TextureAtlasPosition();
    rig.World.ClientApi.BlockTextureAtlas.UnknownTexturePosition.Returns(
      unknown
    );
    rig.Lay(rig.Lime, 3);
    twin.Sync();

    be.OnTesselation(_pool, _tesselator);

    string lime = be.Bed.Layers[1].Code;
    Shape bed = Assert.Single(
      _shapes,
      s => s.Elements.Any(e => e.Name.StartsWith("l"))
    );
    IEnumerable<ShapeElement> limePieces = bed.Elements.Where(e =>
      e.Name.StartsWith("l1_")
    );
    Assert.NotEmpty(limePieces);
    Assert.All(
      limePieces,
      e => Assert.Equal(lime, e.FacesResolved[BlockFacing.UP.Index]?.Texture)
    );
    Assert.Same(unknown, Assert.Single(_sources)[lime]);
  }

  // Fails when the mesh is rebuilt on every tesselation or when it is not rebuilt as the bed changes (the
  // count is a rebuild per change of state, never a cache entry per state).
  [Fact]
  public void The_bed_mesh_is_rebuilt_once_per_change_of_state() {
    var rig = new BeddingFloorRig();
    ClientTwin twin = Stand(rig);
    var be = (BlockEntityBeddingFloor)twin.Twin;

    be.OnTesselation(_pool, _tesselator);
    be.OnTesselation(_pool, _tesselator);
    be.OnTesselation(_pool, _tesselator);
    int laidOnce = be.MeshBuilds;
    rig.Lay(rig.Ore, 3);
    twin.Sync();
    be.OnTesselation(_pool, _tesselator);
    be.OnTesselation(_pool, _tesselator);

    Assert.Equal(1, laidOnce);
    Assert.Equal(2, be.MeshBuilds);
    Assert.Equal(
      2,
      _shapes.Count(s => s.Elements.Any(e => e.Name.StartsWith("l")))
    );
  }

  // Fails when the position's seed is left out of the mesh's key, so a floor holding the same bed as another
  // reuses its lump pattern.
  [Fact]
  public void Two_floors_holding_the_same_bed_get_different_lump_patterns() {
    var rig = new BeddingFloorRig();
    BlockEntityBeddingFloor be = Twin(rig);
    be.OnTesselation(_pool, _tesselator);
    double[] first = BedTops();

    var patterns = new List<double[]>();
    for (int i = 1; i <= 4; i++) {
      be.Pos = new BlockPos(64 + i, 110, 64 + 3 * i);
      _shapes.Clear();
      be.OnTesselation(_pool, _tesselator);
      patterns.Add(BedTops());
    }

    Assert.Equal(5, be.MeshBuilds);
    Assert.Contains(patterns, p => !p.SequenceEqual(first));
  }

  private double[] BedTops() =>
    _shapes
      .Last(s => s.Elements.Any(e => e.Name.StartsWith("l")))
      .Elements.Select(e => e.To[1])
      .ToArray();

  private static ShapeElement ElementOf(BeddingGeometry.BedPiece piece) {
    const string code = "game:ore-chunk";
    return BlockEntityBeddingFloor.Element(
      piece,
      [new BedLayer(code, 10, BedRole.Lump)],
      new Dictionary<string, TextureAtlasPosition> {
        [code] = new TextureAtlasPosition(),
      }
    );
  }

  // Fails when a turned piece is not rotated about the middle of its bottom face, or its faces start at the cell's
  // texels instead of the piece's own texel origin.
  [Fact]
  public void A_turned_piece_rotates_about_its_bottom_middle_and_reads_from_its_texel_origin() {
    var piece = new BeddingGeometry.BedPiece(
      0,
      0,
      0,
      4,
      9,
      3,
      5,
      6,
      7.5,
      true,
      true,
      true,
      30f,
      (3f, 5f)
    );

    ShapeElement e = ElementOf(piece);

    Assert.Equal(30, e.RotationY);
    Assert.Equal([6.5, 3, 6.75], e.RotationOrigin);
    Assert.Equal([3f, 5f, 8f, 6.5f], e.FacesResolved[BlockFacing.UP.Index].Uv);
    Assert.Equal(
      [3f, 11f, 8f, 13f],
      e.FacesResolved[BlockFacing.SOUTH.Index].Uv
    );
    Assert.Equal(
      [3f, 11f, 8f, 13f],
      e.FacesResolved[BlockFacing.NORTH.Index].Uv
    );
    Assert.Equal(
      [5f, 11f, 6.5f, 13f],
      e.FacesResolved[BlockFacing.EAST.Index].Uv
    );
    Assert.Equal(
      [5f, 11f, 6.5f, 13f],
      e.FacesResolved[BlockFacing.WEST.Index].Uv
    );
  }

  // Fails when a piece with no yaw is given a rotation, or a piece with a texel origin and no yaw loses it.
  [Fact]
  public void A_piece_at_no_yaw_is_not_rotated_but_keeps_its_texel_origin() {
    var piece = new BeddingGeometry.BedPiece(
      0,
      0,
      0,
      4,
      9,
      3,
      5,
      6,
      7.5,
      true,
      true,
      true,
      0f,
      (3f, 5f)
    );

    ShapeElement e = ElementOf(piece);

    Assert.Equal(0, e.RotationY);
    Assert.Null(e.RotationOrigin);
    Assert.Equal([3f, 5f, 8f, 6.5f], e.FacesResolved[BlockFacing.UP.Index].Uv);
  }

  // Fails when a fuel face segment draws no east and west faces, or draws its north.
  [Fact]
  public void A_fuel_face_segment_shows_its_top_south_east_and_west_only() {
    var piece = new BeddingGeometry.BedPiece(
      0,
      0,
      0,
      5,
      10,
      3,
      4,
      0,
      6,
      true,
      true,
      false,
      Ends: true
    );

    ShapeElement e = ElementOf(piece);

    Assert.NotNull(e.FacesResolved[BlockFacing.UP.Index]);
    Assert.NotNull(e.FacesResolved[BlockFacing.SOUTH.Index]);
    Assert.NotNull(e.FacesResolved[BlockFacing.EAST.Index]);
    Assert.NotNull(e.FacesResolved[BlockFacing.WEST.Index]);
    Assert.Null(e.FacesResolved[BlockFacing.NORTH.Index]);
  }

  // Fails when a texel origin past the texture leaves a face's uv beyond 0..16.
  [Fact]
  public void Faces_never_read_past_the_texture() {
    var piece = new BeddingGeometry.BedPiece(
      0,
      0,
      0,
      12,
      20,
      3,
      5,
      6,
      7.5,
      true,
      true,
      true,
      0f,
      (10f, 10f)
    );

    ShapeElement e = ElementOf(piece);

    Assert.All(
      e.FacesResolved.Where(f => f != null).SelectMany(f => f.Uv),
      v => Assert.InRange(v, 0f, 16f)
    );
  }
}
