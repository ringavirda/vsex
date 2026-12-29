using System;
using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bedding floor's boxes per cell and the bed's height and face.</summary>
public class BeddingBedGeometryTests {
  private static readonly (int Cx, int Cz)[] Cells = (
    from cx in Enumerable.Range(BeddingGeometry.MinCx, 3)
    from cz in Enumerable.Range(BeddingGeometry.MinCz, 4)
    select (cx, cz)
  ).ToArray();

  private static void Box(
    Cuboidf? box,
    float x0,
    float y0,
    float z0,
    float x1,
    float y1,
    float z1
  ) {
    Assert.NotNull(box);
    Assert.Equal(
      [x0, y0, z0, x1, y1, z1],
      [box.X1, box.Y1, box.Z1, box.X2, box.Y2, box.Z2]
    );
  }

  private static BeddingBed Bed(int ore, int lime, bool cut = false) {
    var bed = new BeddingBed();
    bed.Lay("iiex:crushed-limestone", BedRole.Flux, lime);
    bed.Lay("iiex:crushed-iron", BedRole.Ore, ore);
    if (cut)
      bed.Cut();
    return bed;
  }

  // Fails when a floor box is missing from a cell or leaves the 2 vx slab.
  [Fact]
  public void Every_cell_has_a_two_vx_floor() {
    foreach (var (cx, cz) in Cells)
      Box(BeddingGeometry.FloorBox(cx, cz), 0, 0, 0, 1, 2 / 16f, 1);
  }

  // Fails when the footprint test admits a cell outside cx -1..1, cz -2..1.
  [Fact]
  public void Cells_outside_the_footprint_have_no_boxes() {
    Assert.Null(BeddingGeometry.FloorBox(2, 0));
    Assert.Null(BeddingGeometry.FloorBox(0, -3));
    Assert.Null(BeddingGeometry.FloorBox(0, 2));
    Assert.Null(BeddingGeometry.FloorBox(-2, 0));
    Assert.Empty(BeddingGeometry.WallBoxes(0, 2));
    Assert.Null(BeddingGeometry.BedSelectionBox(2, 0));
  }

  // Fails when the back wall is clipped into a row other than cz -2 or is not 4 vx thick.
  [Fact]
  public void The_back_wall_is_four_vx_on_the_back_row_only() {
    Box(BeddingGeometry.WallBoxes(0, -2)[0], 0, 2 / 16f, 0, 1, 1, 4 / 16f);
    Assert.Empty(BeddingGeometry.WallBoxes(0, -1));
    Assert.Empty(BeddingGeometry.WallBoxes(0, 0));
    Assert.Empty(BeddingGeometry.WallBoxes(0, 1));
  }

  // Fails when a side wall sits on the wrong side of its cell or runs to the back wall's rows.
  [Fact]
  public void The_side_walls_are_four_vx_on_the_outer_columns() {
    foreach (int cz in new[] { -1, 0, 1 }) {
      Box(
        BeddingGeometry.WallBoxes(-1, cz).Single(),
        0,
        2 / 16f,
        0,
        4 / 16f,
        1,
        1
      );
      Box(
        BeddingGeometry.WallBoxes(1, cz).Single(),
        12 / 16f,
        2 / 16f,
        0,
        1,
        1,
        1
      );
      Assert.Empty(BeddingGeometry.WallBoxes(0, cz));
    }
    Box(
      BeddingGeometry.WallBoxes(-1, -2)[1],
      0,
      2 / 16f,
      4 / 16f,
      4 / 16f,
      1,
      1
    );
  }

  // Fails when the corner cell loses the back wall or the side wall.
  [Fact]
  public void The_back_corners_hold_both_walls() {
    Assert.Equal(2, BeddingGeometry.WallBoxes(-1, -2).Count);
    Assert.Equal(2, BeddingGeometry.WallBoxes(1, -2).Count);
    Assert.Single(BeddingGeometry.WallBoxes(0, -2));
  }

  // Fails when the bed selection runs to the wall edge or stops short of the wall top.
  [Fact]
  public void The_bed_selection_is_the_cells_share_up_to_the_wall_top() {
    Box(
      BeddingGeometry.BedSelectionBox(-1, -2),
      4 / 16f,
      2 / 16f,
      4 / 16f,
      1,
      1,
      1
    );
    Box(BeddingGeometry.BedSelectionBox(0, 0), 0, 2 / 16f, 0, 1, 1, 1);
    Box(BeddingGeometry.BedSelectionBox(1, 1), 0, 2 / 16f, 0, 12 / 16f, 1, 1);
  }

  // Fails when a layer is thicker or thinner than count / 112.5 vx.
  [Fact]
  public void A_layer_is_count_over_112_5_thick() {
    var layers = new[]
    {
      new BedLayer("a", 225, BedRole.Ore),
      new BedLayer("b", 450, BedRole.Flux),
    };

    Assert.Equal([2.0, 4.0], BeddingGeometry.LayerThickness(layers));
  }

  // Fails when a thin layer is held at a one vx minimum over its count.
  [Fact]
  public void A_thin_layer_is_thinner_than_one_vx() {
    var layers = new[] { new BedLayer("a", 45, BedRole.Flux) };

    Assert.Equal([0.4], BeddingGeometry.LayerThickness(layers));
  }

  // Fails when a stack over 10 vx is not scaled to 10.
  [Fact]
  public void A_stack_over_ten_vx_is_scaled_to_ten() {
    var layers = Enumerable
      .Range(0, 14)
      .Select(i => new BedLayer($"c{i}", 100, BedRole.Ore))
      .ToArray();

    Assert.Equal(10.0, BeddingGeometry.BedHeight(layers), 6);
    Assert.All(
      BeddingGeometry.LayerThickness(layers),
      t => Assert.Equal(10.0 / 14, t, 6)
    );
  }

  // Fails when many thin layers draw taller than their count (the one vx minimum over the count) or the
  // collision top stays above the drawn top.
  [Fact]
  public void Eleven_thin_layers_draw_the_height_of_their_count() {
    var bed = new BeddingBed();
    for (int i = 0; i < 11; i++)
      bed.Lay($"iiex:c{i}", i % 2 == 0 ? BedRole.Ore : BedRole.Flux, 13);

    Assert.Equal(11, bed.Layers.Count);
    Assert.Equal(143 / 112.5, BeddingGeometry.BedHeight(bed.Layers), 6);
    Assert.Equal(4 / 16f, Over(bed, 0, 0)!.Y2);
  }

  private static BeddingBed Dug(int left) {
    var bed = Bed(1000, 125, cut: true);
    while (bed.Left > left)
      bed.Dig();
    return bed;
  }

  private static Cuboidf? Extent(IReadOnlyList<Cuboidf> boxes) =>
    boxes.Count == 0
      ? null
      : new Cuboidf(
        boxes.Min(b => b.X1),
        boxes.Min(b => b.Y1),
        boxes.Min(b => b.Z1),
        boxes.Max(b => b.X2),
        boxes.Max(b => b.Y2),
        boxes.Max(b => b.Z2)
      );

  private static Cuboidf? Over(BeddingBed bed, int cx, int cz) =>
    Extent(BeddingGeometry.BedCollisionBoxes(bed, cx, cz));

  private static double Volume(IEnumerable<BeddingGeometry.BedPiece> pieces) =>
    pieces.Sum(p => (p.X1 - p.X0) * (p.Y1 - p.Y0) * (p.Z1 - p.Z0));

  private static IEnumerable<BeddingGeometry.BedPiece> Body(BeddingBed bed) =>
    BeddingGeometry.Pieces(bed, 1);

  // Fails when the collision top is not the height rounded up to 2 vx above the floor.
  [Theory]
  [InlineData(10, 0, 4)]
  [InlineData(225, 0, 4)]
  [InlineData(226, 0, 6)]
  [InlineData(1125, 0, 12)]
  public void Collision_top_rounds_the_height_up_to_two_vx(
    int ore,
    int lime,
    int top
  ) {
    Cuboidf? box = Over(Bed(ore, lime), 0, 0);

    Assert.Equal(top / 16f, box!.Y2);
    Assert.Equal(2 / 16f, box.Y1);
  }

  // Fails when the collision ignores the bed's height.
  [Fact]
  public void Collision_follows_the_height_of_the_bed() {
    float thin = Over(Bed(100, 0), 0, 0)!.Y2;
    float thick = Over(Bed(1000, 0), 0, 0)!.Y2;

    Assert.True(thick > thin);
  }

  // Fails when an empty bed still collides.
  [Fact]
  public void An_empty_bed_has_no_collision() {
    Assert.Empty(BeddingGeometry.BedCollisionBoxes(new BeddingBed(), 0, 0));
  }

  // Fails when the collision leaves the bed region x -12..28.
  [Fact]
  public void Collision_stays_inside_the_bed_region() {
    Box(Over(Bed(1125, 0), -1, 0), 4 / 16f, 2 / 16f, 0, 1, 12 / 16f, 1);
    Box(Over(Bed(1125, 0), 1, 0), 0, 2 / 16f, 0, 12 / 16f, 12 / 16f, 1);
  }

  // Fails when an uncut bed starts before the back wall or its collision reaches past the slope's
  // first row at the front.
  [Fact]
  public void An_uncut_bed_runs_from_the_back_wall_to_the_slope() {
    float front = (float)(
      BeddingGeometry.FrontToeZ - 0.5 * BeddingGeometry.SlopeRun - 16
    );
    Box(Over(Bed(1125, 0), 0, -2), 0, 2 / 16f, 4 / 16f, 1, 12 / 16f, 1);
    Box(Over(Bed(1125, 0), 0, 1), 0, 2 / 16f, 0, 1, 12 / 16f, front / 16f);
  }

  // Fails when the cut collision keeps running past the slope into cells the dig emptied, or stays a
  // vertical wall at the face.
  [Fact]
  public void Collision_follows_the_slope_and_leaves_dug_cells() {
    var bed = Dug(94);

    var steps = BeddingGeometry
      .BedCollisionBoxes(bed, 0, -1)
      .OrderBy(b => b.Y1)
      .ToArray();

    Assert.True(steps.Length >= 3);
    for (int i = 1; i < steps.Length; i++)
      Assert.True(steps[i].Z2 <= steps[i - 1].Z2);
    Assert.True(steps[^1].Z2 < steps[0].Z2);
    Assert.Empty(BeddingGeometry.BedCollisionBoxes(bed, 0, 1));
    Assert.NotEmpty(BeddingGeometry.BedCollisionBoxes(bed, 0, 0));
    Assert.Equal(1f, Over(bed, 0, -2)!.Z2);
  }

  // Fails when the course thickness is recomputed from what is left, not kept from the counts.
  [Fact]
  public void A_dug_bed_keeps_its_course_thickness() {
    var bed = Bed(1000, 125, cut: true);
    float before = Over(bed, 0, -2)!.Y2;

    for (int i = 0; i < 6; i++)
      bed.Dig();

    Assert.Equal(before, Over(bed, 0, -2)!.Y2);
  }

  // Fails when layers past the twelfth are dropped from the drawing instead of folded into the twelfth, or
  // fold without summing their counts.
  [Fact]
  public void Layers_past_the_twelfth_fold_into_the_last_drawn_course() {
    var bed = new BeddingBed();
    for (int i = 0; i < 11; i++)
      bed.Lay(
        i % 2 == 0 ? "iiex:crushed-limestone" : "iiex:crushed-iron",
        i % 2 == 0 ? BedRole.Flux : BedRole.Ore,
        60
      );
    bed.Lay("iiex:crushed-iron", BedRole.Ore, 200);
    bed.Lay("iiex:crushed-limestone", BedRole.Flux, 250);
    Assert.Equal(13, bed.Layers.Count);

    var pieces = BeddingGeometry.Pieces(bed, 1);

    Assert.Equal(12, pieces.Select(p => p.Layer).Distinct().Count());
    double first =
      pieces.Where(p => p.Layer == 0).Sum(p => p.Y1 - p.Y0)
      / pieces.Where(p => p.Layer == 0).Count(p => p.Y0 == 2);
    Assert.Equal(60 / 112.5, first, 6);
  }

  // Fails when a course below the top shows its top face at a layer boundary inside a step, or the
  // highest course's last step does not show its top.
  [Fact]
  public void Only_the_last_piece_of_a_step_shows_its_top() {
    var pieces = BeddingGeometry.Pieces(Bed(450, 225), 1);

    Assert.Equal(2, pieces.Select(p => p.Layer).Distinct().Count());
    Assert.All(pieces.Where(p => p.Flank), p => Assert.True(p.Top));
    Assert.All(
      pieces.Where(p => p.Layer == 0 && !p.Top),
      p => Assert.NotEqual(0, (p.Y1 - 2) % 1)
    );
    Assert.Contains(pieces, p => p.Layer == 0 && p.Top);
  }

  // Fails when the courses stack from the wrong height, or leave a gap between them.
  [Fact]
  public void Courses_stack_from_the_floor_without_a_gap() {
    var pieces = BeddingGeometry.Pieces(Bed(450, 225), 1);

    double lowEnd = pieces.Where(p => p.Layer == 0).Max(p => p.Y1);
    Assert.Equal(2, pieces.Where(p => p.Layer == 0).Min(p => p.Y0));
    Assert.Equal(lowEnd, pieces.Where(p => p.Layer == 1).Min(p => p.Y0));
    Assert.Equal(4, lowEnd);
  }

  // Fails when the laid bed keeps an upright face at the open front: its toe is not FrontToeZ, or a
  // row's face does not step back by SlopeRun per vx of rise.
  [Fact]
  public void The_laid_bed_slopes_at_its_front_with_no_upright_face() {
    var pieces = BeddingGeometry.Pieces(Bed(1000, 125), 1);

    double[] faces = pieces
      .Where(p => p.Face && !p.Flank)
      .GroupBy(p => Math.Floor(p.Y0 - 2 + 1e-6))
      .OrderBy(g => g.Key)
      .Select(g => g.Max(p => p.Z1))
      .ToArray();

    Assert.True(faces.Length >= 8);
    Assert.True(pieces.Max(p => p.Z1) < 31);
    Assert.Equal(31 - 0.5 * 4.0 / 3, faces[0], 6);
    for (int i = 1; i < faces.Length; i++)
      Assert.Equal(4.0 / 3, faces[i - 1] - faces[i], 6);
  }

  // Fails when the toe of a laid bed is not FrontToeZ, or a dig puts it past FrontToeZ or moves it forward.
  [Fact]
  public void The_toe_starts_at_the_front_bound_and_only_draws_back() {
    Assert.Equal(31, BeddingGeometry.ToeZ(Bed(1000, 125)), 6);
    Assert.Equal(31, BeddingGeometry.ToeZ(Dug(187)), 4);
    double last = 31;
    foreach (int left in new[] { 183, 150, 94, 42, 17 }) {
      double toe = BeddingGeometry.ToeZ(Dug(left));
      Assert.True(toe < last);
      last = toe;
    }
  }

  // Fails when the slope rises less or more than 1 vx per 4/3 vx of run, so the angle leaves 36..38 degrees.
  [Fact]
  public void The_cut_face_leans_back_at_about_37_degrees_in_one_vx_steps() {
    var bed = Dug(94);

    double[] faces = Body(bed)
      .Where(p => p.Face && !p.Flank && p.Cx == 0)
      .GroupBy(p => Math.Floor(p.Y0 - 2 + 1e-6))
      .OrderBy(g => g.Key)
      .Select(g => g.Max(p => p.Z1))
      .ToArray();

    Assert.True(faces.Length >= 4);
    for (int i = 1; i < faces.Length; i++) {
      double run = faces[i - 1] - faces[i];
      double degrees = Math.Atan2(1, run) * 180 / Math.PI;
      Assert.InRange(degrees, 36, 38);
    }
  }

  // Fails when the profile left does not hold Left / BurdenAtCut of the laid bed's bounded volume.
  [Theory]
  [InlineData(187)]
  [InlineData(150)]
  [InlineData(94)]
  [InlineData(42)]
  [InlineData(17)]
  public void The_bed_left_holds_the_volume_that_is_left(int left) {
    var bed = Dug(left);
    double height = BeddingGeometry.BedHeight(bed.Layers);
    double laid = BeddingGeometry.FrontToeZ + 28;
    double whole =
      40 * (laid * height - BeddingGeometry.SlopeRun * height * height / 2);

    double kept = Volume(Body(bed)) / whole;

    Assert.Equal((double)bed.Left / bed.BurdenAtCut, kept, 0.02);
  }

  // Fails when the last of the bed is not a wedge on the back wall: a block as tall as the bed, or a
  // wedge standing off the wall.
  [Fact]
  public void The_last_of_the_bed_is_a_wedge_on_the_back_wall() {
    var bed = Dug(11);

    var pieces = Body(bed).ToArray();

    Assert.NotEmpty(pieces);
    Assert.All(pieces, p => Assert.Equal(-2, p.Cz));
    Assert.Contains(pieces, p => p.Z0 == -28);
    Assert.True(pieces.Max(p => p.Y1) < 2 + 8);
    var rows = pieces
      .Where(p => !p.Flank)
      .GroupBy(p => Math.Floor(p.Y0 - 2 + 1e-6))
      .OrderBy(g => g.Key)
      .Select(g => g.Max(p => p.Z1))
      .ToArray();
    Assert.True(rows.Length >= 3);
    Assert.Equal(rows.OrderByDescending(z => z), rows);
  }

  // Fails when a bed with something left draws nothing.
  [Fact]
  public void A_last_scrap_is_still_drawn() {
    var bed = Dug(11);

    Assert.NotEmpty(Body(bed));
  }

  // Fails when anything is drawn past the slope's toe at any dig, so a heap or a lump tile lies at its foot.
  [Theory]
  [InlineData(187)]
  [InlineData(183)]
  [InlineData(150)]
  [InlineData(94)]
  [InlineData(42)]
  public void Nothing_is_drawn_past_the_slopes_toe(int left) {
    var bed = Dug(left);

    var pieces = BeddingGeometry.Pieces(bed, 1);

    Assert.All(pieces, p => Assert.True(p.Z1 <= BeddingGeometry.ToeZ(bed)));
  }

  // Fails when the top course's surface leaves 1 vx up or down from its line, or is flat.
  [Fact]
  public void The_top_is_a_gentle_surface_within_one_vx() {
    var bed = Bed(1000, 125);
    double height = BeddingGeometry.BedHeight(bed.Layers);

    var tops = BeddingGeometry
      .Pieces(bed, 1)
      .Where(p => p.Flank)
      .GroupBy(p => (p.X0, p.Z0))
      .Select(g => g.Max(p => p.Y1) - 2)
      .ToArray();

    Assert.All(
      tops,
      t => Assert.InRange(t, height - 1 - 1e-6, height + 1 + 1e-6)
    );
    Assert.True(tops.Distinct().Count() > 1);
  }

  // Fails when the lumps change between draws of one position or ignore the position.
  [Fact]
  public void The_top_is_steady_for_a_position_and_differs_between_positions() {
    var bed = Bed(1000, 125);

    var a = BeddingGeometry.Pieces(bed, 1);
    var b = BeddingGeometry.Pieces(bed, 1);
    var c = BeddingGeometry.Pieces(bed, 2);

    Assert.Equal(a, b);
    Assert.NotEqual(a, c);
  }

  // Fails when an empty bed draws something.
  [Fact]
  public void An_empty_bed_draws_nothing() {
    Assert.Empty(BeddingGeometry.Pieces(new BeddingBed(), 1));
  }
}
