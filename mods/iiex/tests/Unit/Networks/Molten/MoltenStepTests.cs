using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The face of metal a molten surface draws where it stands higher than the surface it joins: one face, from the lower
/// level up to the higher, as wide as the channel the two share, and none where the levels are equal or the neighbour
/// draws no surface.
/// </summary>
public class MoltenStepTests {
  private static readonly Cuboidf Channel = new(7f, 0f, 0f, 9f, 16f, 16f);

  private const float Start = 2f / 16f;
  private const float Rise = 12f;

  private static float LevelAt(int y, float fill) =>
    y + Start + fill * (Rise - 0.01f) / 16f;

  private static MoltenSurfaceRenderer Surface(
    ICoreClientAPI capi,
    int x,
    int y,
    int z,
    float fill,
    Cuboidf? box = null,
    float rotationY = 0f
  ) =>
    new(
      new BlockPos(x, y, z),
      capi,
      [box ?? Channel],
      rotationY,
      Start,
      Rise,
      combine: true
    ) {
      FillRatio = fill,
      MetalStack = new ItemStack(),
    };

  private static List<MoltenStep> StepsOf(MoltenSurfaceRenderer surface) {
    var steps = new List<MoltenStep>();
    surface.CollectSteps(steps);
    return steps;
  }

  // Fails when the higher surface draws no face, or one that does not run from the lower level up to its own along the
  // block edge the two share (mutant: the step dropped from CollectSteps).
  [Fact]
  public void The_higher_surface_draws_a_face_down_to_the_lower() {
    var capi = Substitute.For<ICoreClientAPI>();
    var high = Surface(capi, 3, 5, 7, 1f);
    var low = Surface(capi, 3, 5, 8, 0.5f);

    MoltenStep step = Assert.Single(StepsOf(high));

    Assert.Equal(LevelAt(5, 0.5f), step.Low, 0.0001f);
    Assert.Equal(LevelAt(5, 1f), step.High, 0.0001f);
    Assert.Equal(8f, step.Z1, 0.0001f);
    Assert.Equal(8f, step.Z2, 0.0001f);
    Assert.Equal(3f + 7f / 16f, step.X1, 0.0001f);
    Assert.Equal(3f + 9f / 16f, step.X2, 0.0001f);
    low.Dispose();
    high.Dispose();
  }

  // Fails when the lower surface draws a face of its own beside the higher one: the joint carries two (mutant: the
  // level test taken as the absolute difference).
  [Fact]
  public void Only_the_higher_of_the_two_draws_the_face() {
    var capi = Substitute.For<ICoreClientAPI>();
    var high = Surface(capi, 0, 0, 0, 1f);
    var low = Surface(capi, 0, 0, 1, 0.25f);

    Assert.Single(StepsOf(high));
    Assert.Empty(StepsOf(low));
  }

  // Fails when the face is cached from the levels it was first drawn at: it follows the fill up, and passes to the
  // other surface when that one rises past it (mutant: the first collection kept).
  [Fact]
  public void The_face_follows_the_levels_as_they_change() {
    var capi = Substitute.For<ICoreClientAPI>();
    var a = Surface(capi, 0, 0, 0, 1f);
    var b = Surface(capi, 0, 0, 1, 0.5f);
    Assert.Equal(LevelAt(0, 1f), Assert.Single(StepsOf(a)).High, 0.0001f);

    a.FillRatio = 0.75f;
    Assert.Equal(LevelAt(0, 0.75f), Assert.Single(StepsOf(a)).High, 0.0001f);

    b.FillRatio = 1f;
    Assert.Empty(StepsOf(a));
    MoltenStep now = Assert.Single(StepsOf(b));
    Assert.Equal(LevelAt(0, 0.75f), now.Low, 0.0001f);
    Assert.Equal(1f, now.Z1, 0.0001f);
  }

  // Fails when equal levels draw a face of no height (mutant: the level test taken as at least equal).
  [Fact]
  public void Equal_levels_draw_no_face() {
    var capi = Substitute.For<ICoreClientAPI>();
    var a = Surface(capi, 0, 0, 0, 0.5f);
    var b = Surface(capi, 0, 0, 1, 0.5f);

    Assert.Empty(StepsOf(a));
    Assert.Empty(StepsOf(b));
  }

  // Fails when a neighbour that draws nothing is still stepped down to: the face would hang to its empty trough
  // (mutant: the neighbour's own draw test dropped).
  [Fact]
  public void An_empty_neighbour_draws_no_face() {
    var capi = Substitute.For<ICoreClientAPI>();
    var high = Surface(capi, 0, 0, 0, 1f);
    var empty = Surface(capi, 0, 0, 1, 0f);

    Assert.Empty(StepsOf(high));
    Assert.Equal(0f, empty.FillRatio);
  }

  // Fails when a surface that draws nothing draws the face down to the surface beside it (mutant: the surface's own
  // draw test dropped).
  [Fact]
  public void A_surface_that_draws_nothing_draws_no_face() {
    var capi = Substitute.For<ICoreClientAPI>();
    var empty = Surface(capi, 0, 1, 0, 0f);
    Surface(capi, 0, 0, 1, 0.5f);

    Assert.Empty(StepsOf(empty));
  }

  // Fails when a neighbour with a fill but no metal is stepped down to, the same drawing nothing as an empty one.
  [Fact]
  public void A_neighbour_with_no_metal_draws_no_face() {
    var capi = Substitute.For<ICoreClientAPI>();
    var high = Surface(capi, 0, 0, 0, 1f);
    var bare = Surface(capi, 0, 0, 1, 0.25f);
    bare.MetalStack = null;

    Assert.Empty(StepsOf(high));
  }

  // Fails when a neighbour whose channel stands off the block edge takes a face (mutant: the edge test dropped).
  [Fact]
  public void A_neighbour_not_met_at_the_edge_draws_no_face() {
    var capi = Substitute.For<ICoreClientAPI>();
    var high = Surface(capi, 0, 0, 0, 1f);
    Assert.Empty(StepsOf(high));

    Surface(capi, 0, 0, 1, 0.25f, new Cuboidf(7f, 0f, 2f, 9f, 16f, 14f));

    Assert.Empty(StepsOf(high));
  }

  // Fails when a neighbour that meets the edge beside the channel, not along it, takes a face (mutant: the overlap
  // test dropped).
  [Fact]
  public void A_neighbour_met_beside_the_channel_draws_no_face() {
    var capi = Substitute.For<ICoreClientAPI>();
    var high = Surface(capi, 0, 0, 0, 1f);

    Surface(capi, 0, 0, 1, 0.25f, new Cuboidf(0f, 0f, 0f, 2f, 16f, 16f));

    Assert.Empty(StepsOf(high));
  }

  // Fails when a renderer that draws one box of its footprint at a fill draws the face of every box (mutant: the
  // selected box ignored).
  [Fact]
  public void A_renderer_of_several_boxes_draws_the_face_of_the_box_it_shows() {
    var capi = Substitute.For<ICoreClientAPI>();
    var many = new MoltenSurfaceRenderer(
      new BlockPos(0, 0, 0),
      capi,
      [Channel, new Cuboidf(3f, 0f, 0f, 5f, 16f, 16f)],
      0f,
      Start,
      Rise
    ) {
      FillRatio = 0.25f,
      MetalStack = new ItemStack(),
    };
    Surface(capi, 0, 0, 1, 0.05f, new Cuboidf(0f, 0f, 0f, 16f, 16f, 16f));

    Assert.Equal(7f / 16f, Assert.Single(StepsOf(many)).X1, 0.0001f);

    many.FillRatio = 0.75f;

    Assert.Equal(3f / 16f, Assert.Single(StepsOf(many)).X1, 0.0001f);
  }

  // Fails when the face runs the width of the higher channel against a narrower one (mutant: the width taken from the
  // higher surface alone).
  [Fact]
  public void The_face_stays_inside_the_narrower_channel() {
    var capi = Substitute.For<ICoreClientAPI>();
    var high = Surface(capi, 0, 0, 0, 1f);
    Surface(capi, 0, 0, 1, 0.25f, new Cuboidf(7.5f, 0f, 0f, 8.5f, 16f, 16f));

    MoltenStep step = Assert.Single(StepsOf(high));

    Assert.Equal(7.5f / 16f, step.X1, 0.0001f);
    Assert.Equal(8.5f / 16f, step.X2, 0.0001f);
  }

  // Fails when the footprint is turned the wrong way: the box lands at the north edge and never meets the south
  // neighbour (mutant: the rotation's sine negated).
  [Fact]
  public void A_turned_footprint_meets_the_neighbour_it_is_drawn_against() {
    var capi = Substitute.For<ICoreClientAPI>();
    var turned = Surface(
      capi,
      0,
      0,
      0,
      1f,
      new Cuboidf(0f, 0f, 0f, 4f, 16f, 16f),
      MathF_HalfPi
    );
    Surface(capi, 0, 0, 1, 0.25f, new Cuboidf(0f, 0f, 0f, 16f, 16f, 4f));

    MoltenStep step = Assert.Single(StepsOf(turned));

    Assert.Equal(1f, step.Z1, 0.0001f);
    Assert.Equal(0f, step.X1, 0.0001f);
    Assert.Equal(1f, step.X2, 0.0001f);

    var matrix = new Matrixf()
      .Translate(0.5f, 0f, 0.5f)
      .RotateY(MathF_HalfPi)
      .Translate(-0.5f, 0f, -0.5f);
    float[] corner = Mat4f.MulWithVec4(matrix.Values, 0f, 0f, 0f, 1f);
    Assert.Equal(1f, corner[2], 0.0001f);
  }

  // Fails when a surface ending over a lower one of the same block draws no face (mutant: the renderers of the same
  // block left out of the faces).
  [Fact]
  public void A_surface_ending_over_a_lower_one_in_its_block_draws_the_face_at_its_end() {
    var capi = Substitute.For<ICoreClientAPI>();
    var high = Surface(
      capi,
      0,
      0,
      0,
      1f,
      new Cuboidf(7f, 0f, 10f, 9f, 16f, 16f)
    );
    Surface(capi, 0, 0, 0, 0.25f, new Cuboidf(7f, 0f, 0f, 9f, 16f, 12f));

    MoltenStep step = Assert.Single(StepsOf(high));

    Assert.Equal(10f / 16f, step.Z1, 0.0001f);
    Assert.Equal(10f / 16f, step.Z2, 0.0001f);
    Assert.Equal(7f / 16f, step.X1, 0.0001f);
    Assert.Equal(9f / 16f, step.X2, 0.0001f);
    Assert.Equal(LevelAt(0, 0.25f), step.Low, 0.0001f);
    Assert.Equal(LevelAt(0, 1f), step.High, 0.0001f);
  }

  // Fails when an edge the lower surface ends flush with takes a face, the lower surface running on only to one side of
  // it (mutant: the outward test taken as reaching the edge).
  [Fact]
  public void A_surface_over_a_lower_one_draws_no_face_where_both_end_together() {
    var capi = Substitute.For<ICoreClientAPI>();
    var high = Surface(capi, 0, 0, 0, 1f, new Cuboidf(7f, 0f, 0f, 9f, 16f, 8f));
    Surface(capi, 0, 0, 0, 0.25f, new Cuboidf(7f, 0f, 0f, 9f, 16f, 16f));

    MoltenStep step = Assert.Single(StepsOf(high));

    Assert.Equal(8f / 16f, step.Z1, 0.0001f);
  }

  // Fails when a face inside a solid box is drawn (mutant: InSolid false), or one outside it by height, plan or on its
  // boundary is dropped (mutant: that test left out or taking the boundary in).
  [Fact]
  public void A_face_inside_a_solid_box_is_not_drawn() {
    var capi = Substitute.For<ICoreClientAPI>();
    var high = Surface(capi, 3, 5, 7, 1f);
    Surface(capi, 3, 5, 8, 0.25f);
    Assert.Single(StepsOf(high));
    float y = (Start + 0.5f) * 16f;

    high.SetSolids([new Cuboidf(6f, y, 10f, 10f, y + 1f, 20f)]);
    Assert.Empty(StepsOf(high));

    high.SetSolids([new Cuboidf(6f, 0f, 10f, 10f, 1f, 20f)]);
    Assert.Single(StepsOf(high));

    high.SetSolids([new Cuboidf(6f, y, 10f, 10f, y + 1f, 16f)]);
    Assert.Single(StepsOf(high));

    high.SetSolids([new Cuboidf(0f, y, 0f, 16f, y + 1f, 12f)]);
    Assert.Single(StepsOf(high));

    high.SetSolids([]);
    Assert.Single(StepsOf(high));
  }

  // Fails when a face along z inside a solid box is drawn, or one on the box's x boundary is dropped (mutant: the x
  // test of InSolid taking the boundary in).
  [Fact]
  public void A_face_across_x_is_dropped_inside_a_solid_box_and_kept_on_its_boundary() {
    var capi = Substitute.For<ICoreClientAPI>();
    var along = new Cuboidf(0f, 0f, 7f, 16f, 16f, 9f);
    var high = Surface(capi, 3, 5, 7, 1f, along);
    Surface(capi, 4, 5, 7, 0.25f, along);
    Assert.Single(StepsOf(high));
    float y = (Start + 0.5f) * 16f;

    high.SetSolids([new Cuboidf(12f, y, 6f, 20f, y + 1f, 10f)]);
    Assert.Empty(StepsOf(high));

    high.SetSolids([new Cuboidf(10f, y, 6f, 16f, y + 1f, 10f)]);
    Assert.Single(StepsOf(high));
  }

  private const float MathF_HalfPi = 1.5707964f;

  // Fails when a surface that has gone keeps a face on its neighbour: a canal cell broken or its tap exchanged leaves
  // the higher one drawing down to nothing (mutant: Dispose not leaving the joins).
  [Fact]
  public void A_disposed_neighbour_takes_no_face() {
    var capi = Substitute.For<ICoreClientAPI>();
    var high = Surface(capi, 0, 0, 0, 1f);
    var low = Surface(capi, 0, 0, 1, 0.25f);
    Assert.Single(StepsOf(high));

    low.Dispose();

    Assert.Empty(StepsOf(high));
  }

  // Fails when the face joins across a vertical step in the other direction only: a surface in the block below or above
  // meets at the edge as one beside it (mutant: the heights one block off dropped).
  [Fact]
  public void A_neighbour_one_block_down_is_joined_by_its_level() {
    var capi = Substitute.For<ICoreClientAPI>();
    var high = Surface(capi, 0, 1, 0, 0.5f);
    Surface(capi, 0, 0, 1, 1f);

    MoltenStep step = Assert.Single(StepsOf(high));

    Assert.Equal(LevelAt(0, 1f), step.Low, 0.0001f);
    Assert.Equal(LevelAt(1, 0.5f), step.High, 0.0001f);
  }

  // Fails when the draw uploads a mesh for each face drawn or each level it is drawn at, or draws no face for a step
  // (mutant: the upload made on every frame).
  [Fact]
  public void The_face_is_one_upload_and_one_draw_a_step_at_any_level() {
    var capi = Substitute.For<ICoreClientAPI>();
    var high = Surface(capi, 0, 0, 0, 1f);
    Surface(capi, 0, 0, 1, 0.25f);
    Surface(capi, 0, 0, -1, 0.5f);
    var shader = Substitute.For<IStandardShaderProgram>();

    void Frame() =>
      ReflectionHelpers.Invoke(
        high,
        "DrawBeyond",
        capi.Render,
        shader,
        new Vec3d(0, 0, 0)
      );

    int uploads() =>
      capi
        .Render.ReceivedCalls()
        .Count(c => c.GetMethodInfo().Name == "UploadMesh");
    int draws() =>
      capi
        .Render.ReceivedCalls()
        .Count(c => c.GetMethodInfo().Name == "RenderMesh");

    int before = uploads();
    Frame();
    Frame();
    high.FillRatio = 0.75f;
    Frame();

    Assert.Equal(before + 1, uploads());
    Assert.Equal(6, draws());
  }
}
