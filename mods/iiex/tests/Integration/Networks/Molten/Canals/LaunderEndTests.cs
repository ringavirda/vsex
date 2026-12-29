using System.Linq;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Ladle.BlockEntities;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The stop of fire clay at the outer end of a support's launder: its mesh and the metal surface that begins
/// at it.</summary>
[Collection("RccSettings")]
public class LaunderEndTests {
  // The stop is one box with three faces.
  private const int StopVertices = 12;

  private static TestWorld Lined(BlockFacing side) {
    TestWorld world = LadleSupportTests.Stand();
    LadleSupportTests.Define(
      world,
      BlockMoltenCanal.Definitions("iiex").First()
    );
    LadleSupportTests.Attach(world, side);
    world.ClientTesselates = true;
    return world;
  }

  private static BlockPos Outer(BlockFacing side) =>
    LadleSupportTests.Column(side).AddCopy(side);

  private static DrawnCell Drawn(TestWorld world, BlockFacing side) =>
    DrawnCell.Of(world, LadleSupportTests.Column(side));

  private static int Stops(TestWorld world, BlockFacing side) =>
    Drawn(world, side).Meshes.Count(m => m.Mesh.VerticesCount == StopVertices);

  // Fails when the stop's mesh is not added (mutant: AddMeshData of the stop dropped) or is not turned with the block
  // (mutant: ExMesh.RotateByShape dropped from StopMesh).
  [Theory]
  [InlineData("west", 0f, 0.125f, 0.4375f, 0.5625f)]
  [InlineData("north", 0.4375f, 0.5625f, 0f, 0.125f)]
  [InlineData("south", 0.4375f, 0.5625f, 0.875f, 1f)]
  public void A_support_alone_draws_the_stop_at_its_outer_end(
    string face,
    float x1,
    float x2,
    float z1,
    float z2
  ) {
    BlockFacing side = BlockFacing.FromCode(face);
    TestWorld world = Lined(side);

    Vintagestory.API.Client.MeshData mesh = Assert
      .Single(
        Drawn(world, side).Meshes,
        m => m.Mesh.VerticesCount == StopVertices
      )
      .Mesh;
    float[] Span(int axis) {
      var at = Enumerable
        .Range(0, mesh.VerticesCount)
        .Select(v => mesh.xyz[3 * v + axis]);
      return [at.Min(), at.Max()];
    }

    float[] expected = [x1, x2, 0.875f, 1f, z1, z2];
    float[] drawn = [.. Span(0), .. Span(1), .. Span(2)];
    for (int i = 0; i < expected.Length; i++)
      Assert.Equal(expected[i], drawn[i], 0.0001f);
  }

  // Fails when a joined canal leaves the stop (mutant: BlockMoltenCanal.IsValidNonNetworkConnection answers false for a
  // ladle support) or a broken one does not bring it back.
  [Fact]
  public void A_joined_canal_takes_the_stop_away_and_breaking_it_brings_it_back() {
    TestWorld world = Lined(BlockFacing.WEST);
    LadleSupportTests.CanalCell(world, Outer(BlockFacing.WEST), "straight");

    Assert.Equal(0, Stops(world, BlockFacing.WEST));

    world.Accessor.SetBlock(0, Outer(BlockFacing.WEST));
    Assert.Equal(1, Stops(world, BlockFacing.WEST));
  }

  // Fails when a plate at the joint brings the stop (mutant: JoinedCanal asks the position-aware HasConnectorAt) or
  // lets metal through (mutant: that check dropped from OfferingCanal).
  [Fact]
  public void A_plate_at_the_joint_stops_the_metal_and_draws_no_stop() {
    TestWorld world = Lined(BlockFacing.WEST);
    BlockEntityMoltenCanal canal = LadleSupportTests.CanalCell(
      world,
      Outer(BlockFacing.WEST),
      "straight"
    );
    canal.SetPlate(BlockFacing.EAST, true);
    // The client reads the plate from the canal's twin.
    ClientTwin.Stand(world, canal);
    canal.PushMetalRaw(60, LadleSupportTests.Iron, 1600f, world.World);
    BlockEntityLadleSupport support = LadleSupportTests.Support(
      world,
      BlockFacing.WEST
    );

    support.Tick();

    Assert.Equal(0, support.Launder!.CellAmount);
    Assert.Equal(60, canal.CellAmount);
    Assert.Equal(0, Stops(world, BlockFacing.WEST));
  }

  // Fails when a support draws the stop toward a cell of an unloaded chunk (mutant: OuterCellUnloaded dropped from
  // EndClosed).
  [Fact]
  public void A_support_at_an_unloaded_chunks_border_draws_no_stop() {
    TestWorld world = new();
    // The west support's cell is the first of its chunk.
    var at = new BlockPos(34, 64, 64);
    LadleSupportTests.StandInto(world, at);
    LadleSupportTests.AttachTo(world, at, BlockFacing.WEST);
    BlockPos column = at.AddCopy(BlockFacing.WEST, 2).Up();
    var support = (BlockEntityLadleSupport)world.GetBlockEntity(column)!;
    Assert.True(support.EndClosed);

    world.UnloadChunkAt(column.WestCopy());

    Assert.False(support.EndClosed);
  }

  // Fails when any canal beside the face takes the stop (mutant: HasConnectorAt dropped from JoinedCanal).
  [Fact]
  public void A_canal_passing_with_its_wall_closed_leaves_the_stop() {
    TestWorld world = Lined(BlockFacing.WEST);
    BlockEntityMoltenCanal canal = LadleSupportTests.CanalCell(
      world,
      Outer(BlockFacing.WEST),
      "straight"
    );
    world.Place(
      canal.Pos,
      world
        .World.Blocks.OfType<BlockMoltenCanal>()
        .First(b =>
          b.Variant["type"] == "straight"
          && b.HasConnectorAt(world.Accessor, canal.Pos, BlockFacing.NORTH)
        ),
      canal
    );

    Assert.Equal(1, Stops(world, BlockFacing.WEST));
  }

  // Fails when the stop is drawn before the lining (mutant: IsBuilt dropped from EndClosed).
  [Theory]
  [InlineData(0, 0)]
  [InlineData(1, 0)]
  [InlineData(2, 1)]
  public void The_stop_is_drawn_from_the_linings_stage_on(int stage, int stops) {
    TestWorld world = Lined(BlockFacing.WEST);
    LadleBuild.To(LadleSupportTests.Support(world, BlockFacing.WEST), stage);

    Assert.Equal(stops, Stops(world, BlockFacing.WEST));
  }

  // Fails when the surface runs under the stop (mutant: SurfaceOver leaves X1) or keeps its start after a canal is
  // laid or broken (mutant: the rebuild dropped from RefreshSurface).
  [Fact]
  public void The_launders_surface_begins_at_the_stops_inner_face_while_it_stands() {
    TestWorld world = Lined(BlockFacing.WEST);
    BlockEntityLadleSupport server = LadleSupportTests.Support(
      world,
      BlockFacing.WEST
    );
    ClientTwin twin = ClientTwin.Stand(world, server)[0];
    float Start() =>
      (
        (float[])
          ReflectionHelpers.GetField(
            (MoltenRenderer)ReflectionHelpers.GetField(twin.Twin, "_renderer")!,
            "_rects"
          )!
      )[0];
    // The client's one-second tick.
    void Second() => twin.Frames(1f, 2);

    Assert.Equal(0.125f, Start());

    LadleSupportTests.CanalCell(world, Outer(BlockFacing.WEST), "straight");
    Second();
    Assert.Equal(0f, Start());

    world.Accessor.SetBlock(0, Outer(BlockFacing.WEST));
    Second();
    Assert.Equal(0.125f, Start());
  }
}
