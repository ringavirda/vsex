using System;
using System.Linq;
using ExpandedLib.Blocks;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cast anvil's layout as composed for any turn and state: what holds whatever coordinates the
/// layout files carry.</summary>
public class CastAnvilBoxTests {
  private const float Tolerance = 1e-4f;

  private static Cuboidf[] Entity(int voxels) =>
    [
      null!,
      .. Enumerable
        .Range(0, voxels)
        .Select(i => new Cuboidf(
          i / 16f,
          0.8f,
          0f,
          i / 16f + 1 / 16f,
          0.9f,
          1 / 16f
        )),
    ];

  private static void AssertSame(Cuboidf expected, Cuboidf actual) {
    Assert.Equal(expected.X1, actual.X1, Tolerance);
    Assert.Equal(expected.Y1, actual.Y1, Tolerance);
    Assert.Equal(expected.Z1, actual.Z1, Tolerance);
    Assert.Equal(expected.X2, actual.X2, Tolerance);
    Assert.Equal(expected.Y2, actual.Y2, Tolerance);
    Assert.Equal(expected.Z2, actual.Z2, Tolerance);
  }

  private static Vec3f Centre(Cuboidf box) =>
    new((box.X1 + box.X2) / 2, (box.Y1 + box.Y2) / 2, (box.Z1 + box.Z2) / 2);

  private static Cuboidf[] Compose(
    bool faced,
    Cuboidf[] entity,
    float angle,
    bool collision = false,
    bool keyHidden = false
  ) =>
    BlockCastAnvil.Compose(
      CastAnvilCells.Principal(faced),
      entity,
      angle,
      collision,
      keyHidden
    );

  // Fails when Compose puts the cell's boxes before the voxel boxes, drops the body from index 0, or reorders the
  // cell's selection boxes.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Unturned_the_boxes_are_the_body_the_voxels_then_the_rest_of_the_cell(
    bool faced
  ) {
    Cuboidf[] entity = Entity(3);
    Cuboidf[] cell = CastAnvilCells.Principal(faced).Selection!;

    Cuboidf[] boxes = Compose(faced, entity, 0);

    Assert.Equal(1 + 3 + cell.Length - 1, boxes.Length);
    AssertSame(cell[0], boxes[0]);
    for (int i = 1; i <= 3; i++)
      Assert.Same(entity[i], boxes[i]);
    for (int i = 1; i < cell.Length; i++)
      AssertSame(cell[i], boxes[3 + i]);
  }

  // Fails when collision keeps a box the player walks into, or drops one the cell lists as collision.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Collision_keeps_exactly_the_cells_collision_boxes(bool faced) {
    Cuboidf[] entity = Entity(2);
    CellBoxes cell = CastAnvilCells.Principal(faced);

    Cuboidf[] boxes = Compose(faced, entity, 0, collision: true);

    Assert.Equal(1 + 2 + cell.Collision!.Length - 1, boxes.Length);
    AssertSame(cell.Collision[0], boxes[0]);
    for (int i = 1; i < cell.Collision.Length; i++)
      AssertSame(cell.Collision[i], boxes[2 + i]);
    Assert.True(
      cell.Selection!.Length > cell.Collision.Length,
      "the cell has a selection-only box, or this test proves nothing"
    );
  }

  // Fails when a hidden key stays in the selection, takes another box with it, or leaves the collision changed.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_hidden_key_leaves_only_its_own_box(bool faced) {
    Cuboidf[] shown = Compose(faced, Entity(0), 0);
    Cuboidf[] hidden = Compose(faced, Entity(0), 0, keyHidden: true);

    Assert.Equal(shown.Length - 1, hidden.Length);
    Assert.Single(
      shown,
      b => b is CuboidfWithId { Id: BlockCastAnvil.KeyControl }
    );
    Assert.DoesNotContain(
      hidden,
      b => b is CuboidfWithId { Id: BlockCastAnvil.KeyControl }
    );
    Assert.Single(
      hidden,
      b => b is CuboidfWithId { Id: BlockCastAnvil.HornControl }
    );
    Assert.Equal(
      Compose(faced, Entity(0), 0, collision: true).Length,
      Compose(faced, Entity(0), 0, collision: true, keyHidden: true).Length
    );
  }

  // Fails when the bare layout's base, table or horn differs from the faced layout's, which a face changes in no way.
  [Fact]
  public void The_faced_and_bare_layouts_share_the_base_the_table_and_the_horn() {
    CellBoxes faced = CastAnvilCells.Principal(true);
    CellBoxes bare = CastAnvilCells.Principal(false);

    for (int i = 1; i <= 2; i++) {
      AssertSame(faced.Collision![i], bare.Collision![i]);
      AssertSame(faced.Selection![i], bare.Selection![i]);
    }
    AssertSame(
      faced.Controls!.Single(c => c.Id == BlockCastAnvil.HornControl).Box,
      bare.Controls!.Single(c => c.Id == BlockCastAnvil.HornControl).Box
    );
  }

  // Fails when the body stops being shorter by one voxel with no plate, or the face height stops being the top of
  // the faced body.
  [Fact]
  public void The_work_grid_stands_on_the_faced_body_and_the_bare_body_is_a_voxel_lower() {
    Cuboidf faced = CastAnvilCells.Principal(true).Collision![0];
    Cuboidf bare = CastAnvilCells.Principal(false).Collision![0];

    Assert.Equal(BlockCastAnvil.FaceHeight / 16f, faced.Y2, Tolerance);
    Assert.Equal(faced.Y2 - 1 / 16f, bare.Y2, Tolerance);
  }

  // Fails when the cell's boxes stop spanning the drawn shape's box: x -4..27, y 0..11, z 2.5..13.5 bare and x -6..27,
  // y 0..13 faced, in voxels (move the horn's far x).
  [Theory]
  [InlineData(false, -4f, 11f)]
  [InlineData(true, -6f, 13f)]
  public void The_boxes_span_the_drawn_shape(bool faced, float x1, float y2) {
    var all = Compose(faced, Entity(0), 0, keyHidden: !faced).ToList();

    Assert.Equal(x1 / 16f, all.Min(b => b.X1), Tolerance);
    Assert.Equal(27f / 16f, all.Max(b => b.X2), Tolerance);
    Assert.Equal(0f, all.Min(b => b.Y1), Tolerance);
    Assert.Equal(y2 / 16f, all.Max(b => b.Y2), Tolerance);
    Assert.Equal(2.5f / 16f, all.Min(b => b.Z1), Tolerance);
    Assert.Equal(13.5f / 16f, all.Max(b => b.Z2), Tolerance);
  }

  // Fails when the horn is split into two boxes again, or the key is, or either loses its control id.
  [Fact]
  public void The_key_and_the_horn_are_one_box_each_carrying_their_ids() {
    Cuboidf[] boxes = Compose(true, Entity(0), 0);

    string?[] ids = [.. boxes.Select(b => (b as CuboidfWithId)?.Id)];
    Assert.Single(ids, id => id == BlockCastAnvil.KeyControl);
    Assert.Single(ids, id => id == BlockCastAnvil.HornControl);
  }

  // Fails when a box the cell does not list as collision is turned against the mesh (the angle negated) or not about
  // the cell's centre.
  [Theory]
  [InlineData(0.3927f)]
  [InlineData(1.5708f)]
  [InlineData(-2.0f)]
  [InlineData(3.1416f)]
  public void The_selection_only_boxes_turn_with_the_mesh(float angle) {
    CellBoxes cell = CastAnvilCells.Principal(true);
    Cuboidf[] boxes = Compose(true, Entity(0), angle);

    for (int i = 0; i < cell.Selection!.Length; i++) {
      if (cell.Collision!.Any(c => c.Equals(cell.Selection[i])))
        continue;
      Vec3f unturned = Centre(cell.Selection[i]);
      var mesh = new MeshData(1, 1);
      mesh.AddVertex(unturned.X, unturned.Y, unturned.Z, 0, 0);
      mesh.Rotate(0, angle, 0);

      Vec3f turned = Centre(boxes[i]);
      Assert.Equal(mesh.xyz[0], turned.X, Tolerance);
      Assert.Equal(mesh.xyz[1], turned.Y, Tolerance);
      Assert.Equal(mesh.xyz[2], turned.Z, Tolerance);
    }
  }

  // Fails when the body, the base or the table turn by the raw angle instead of the nearest quarter turn.
  [Theory]
  [InlineData(0.3927f, 0f)]
  [InlineData(1.1781f, 1.5708f)]
  [InlineData(-1.1781f, -1.5708f)]
  [InlineData(2.7489f, 3.1416f)]
  public void The_body_base_and_table_turn_to_the_nearest_quarter(
    float angle,
    float quarter
  ) {
    Cuboidf[] entity = Entity(0);
    Cuboidf[] boxes = Compose(true, entity, angle);
    Cuboidf[] expected = Compose(true, entity, quarter);

    for (int i = 0; i < 3; i++)
      AssertSame(expected[i], boxes[i]);
  }

  // Fails when a half turn is rounded toward zero, which would leave a 45 degree anvil's body unturned.
  [Fact]
  public void Half_a_quarter_rounds_away_from_zero() {
    Cuboidf[] entity = Entity(0);
    Cuboidf[] at45 = Compose(true, entity, MathF.PI / 4);
    Cuboidf[] at90 = Compose(true, entity, MathF.PI / 2);

    AssertSame(at90[0], at45[0]);
  }
}
